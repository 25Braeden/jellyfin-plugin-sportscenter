#!/usr/bin/env python3
"""Set up the local dev Jellyfin (dev/docker-compose.yml) and check the league channels end to end.

Steps (each skipped when already done):
  1. Finish the startup wizard with a local admin (password from SPORTSHUB_DEV_PASSWORD, default "dev").
  2. Add the fake sports tuner (/tuners/sports.m3u) and its XMLTV guide (/tuners/sports.xml).
  3. Refresh the guide, then press Sports Hub's "Add league channels" (POST /SportsHub/Setup), refresh again.
  4. Check: Sports Hub matched games, the league channels exist in Live TV with games in their guide,
     and a league channel's stream link sends a fake stream when fetched from inside the container.

Local dev server only; never point this at a real server.
"""
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request

BASE = os.environ.get("SPORTSHUB_DEV_URL", "http://localhost:8099")
PASSWORD = os.environ.get("SPORTSHUB_DEV_PASSWORD", "dev")
CONTAINER = os.environ.get("JF_CONTAINER", "sportshub-dev")
CLIENT = 'MediaBrowser Client="sportshub-dev", Device="script", DeviceId="sportshub-dev-check", Version="0.1"'


class Api:
    def __init__(self, token=None):
        self.token = token

    def call(self, method, path, body=None):
        headers = {"Content-Type": "application/json",
                   "Authorization": CLIENT + (f', Token="{self.token}"' if self.token else "")}
        data = None if body is None else json.dumps(body).encode()
        req = urllib.request.Request(BASE + path, data=data, method=method, headers=headers)
        try:
            with urllib.request.urlopen(req, timeout=120) as r:
                raw = r.read()
                return r.status, (json.loads(raw) if raw and r.headers.get_content_type() == "application/json" else raw)
        except urllib.error.HTTPError as e:
            return e.code, e.read()

    def get(self, path):
        return self.call("GET", path)

    def post(self, path, body=None):
        return self.call("POST", path, body if body is not None else {})


def need(result, what):
    status, body = result
    if status >= 300:
        sys.exit(f"FAIL {what}: HTTP {status} {body[:300] if isinstance(body, bytes) else body}")
    return body


def wait_for_server():
    for _ in range(60):
        try:
            with urllib.request.urlopen(BASE + "/System/Info/Public", timeout=5) as r:
                return json.load(r)
        except Exception:
            time.sleep(2)
    sys.exit(f"FAIL Jellyfin did not answer at {BASE}")


def run_task(admin, key):
    tasks = need(admin.get("/ScheduledTasks"), "list tasks")
    task = next(t for t in tasks if t.get("Key") == key)
    need(admin.post(f"/ScheduledTasks/Running/{task['Id']}"), f"start {key}")
    time.sleep(3)
    for _ in range(300):
        t = need(admin.get(f"/ScheduledTasks/{task['Id']}"), "task state")
        if t["State"] == "Idle":
            return t.get("LastExecutionResult", {}).get("Status")
        time.sleep(2)
    sys.exit(f"FAIL {key} did not finish")


def main():
    info = wait_for_server()
    print(f"Jellyfin {info.get('Version')} at {BASE}")
    anon = Api()
    if not info.get("StartupWizardCompleted"):
        cfg = need(anon.get("/Startup/Configuration"), "startup configuration")
        cfg.update({"UICulture": "en-US", "MetadataCountryCode": "US", "PreferredMetadataLanguage": "en"})
        need(anon.post("/Startup/Configuration", cfg), "save startup configuration")
        need(anon.get("/Startup/User"), "first user")
        need(anon.post("/Startup/User", {"Name": "admin", "Password": PASSWORD}), "create admin")
        need(anon.post("/Startup/RemoteAccess", {"EnableRemoteAccess": False}), "remote access")
        need(anon.post("/Startup/Complete"), "complete wizard")
        print("Startup wizard done")

    auth = need(anon.post("/Users/AuthenticateByName", {"Username": "admin", "Pw": PASSWORD}), "sign in")
    admin = Api(auth["AccessToken"])

    cfg = need(admin.get("/System/Configuration/livetv"), "Live TV config")
    if not any(h.get("Url") == "/tuners/sports.m3u" for h in cfg.get("TunerHosts", [])):
        need(admin.post("/LiveTv/TunerHosts", {"Type": "m3u", "Url": "/tuners/sports.m3u", "FriendlyName": "Fake sports provider",
                                                "TunerCount": 0, "AllowStreamSharing": True}), "add fake tuner")
        print("Added fake sports tuner")
    if not any(p.get("Path") == "/tuners/sports.xml" for p in cfg.get("ListingProviders", [])):
        tuner_id = next(h["Id"] for h in need(admin.get("/System/Configuration/livetv"), "config")["TunerHosts"]
                        if h.get("Url") == "/tuners/sports.m3u")
        need(admin.post("/LiveTv/ListingProviders?validateListings=false&validateLogin=false",
                        {"Type": "xmltv", "Path": "/tuners/sports.xml", "EnableAllTuners": False, "EnabledTuners": [tuner_id]}),
             "add fake guide")
        print("Added fake sports guide")

    plugins = need(admin.get("/Plugins"), "plugins")
    sh = next((p for p in plugins if p["Name"] == "Sports Hub"), None)
    if not sh or sh.get("Status") != "Active":
        sys.exit(f"FAIL Sports Hub plugin not active: {sh}")
    print(f"Sports Hub {sh['Version']} is active")

    print("Refreshing guide (fake provider)…", run_task(admin, "RefreshGuide"))
    status = need(admin.get("/SportsHub/Status"), "Sports Hub status")
    print(f"Matched {status['MatchedGameCount']} of {status['ScheduleGameCount']} scheduled games "
          f"from {status['GuideProgramCount']} league listings")
    if status["MatchedGameCount"] == 0:
        sys.exit("FAIL no games matched")
    bad = [g for g in status["Games"] if "Deportes" in g["Channel"] or "Catch-up" in g["Channel"]]
    if bad:
        sys.exit(f"FAIL a Spanish or catch-up channel was picked first: {bad[:3]}")

    if not (status["TunerAdded"] and status["GuideAdded"]):
        print("Setup:", need(admin.post("/SportsHub/Setup"), "Sports Hub setup"))
    print("Refreshing guide (with league channels)…", run_task(admin, "RefreshGuide"))

    channels = need(admin.get("/LiveTv/Channels?Limit=500"), "channels")["Items"]
    league = [c for c in channels if c["Name"].split(" ")[-1].isdigit() and any(
        c["Name"].startswith(l + " ") for l in ("NBA", "NFL", "College Football", "College Basketball"))]
    print(f"League channels in Live TV: {', '.join(c['Name'] + ' (' + c.get('ChannelNumber', '?') + ')' for c in league)}")
    if not league:
        sys.exit("FAIL league channels missing from Live TV")

    status = need(admin.get("/SportsHub/Status"), "status")
    on = [c for c in status["Channels"] if c.get("Now")]
    for c in status["Channels"]:
        print(f"  {c['Name']}: {c.get('Now') or '-'} ({c.get('Source') or ''}), {c['Games']} games")
    if not on:
        sys.exit("FAIL no league channel has a game")

    programs = need(admin.get(f"/LiveTv/Programs?ChannelIds={league[0]['Id']}&Limit=20"), "league channel guide")["Items"]
    print(f"{league[0]['Name']} guide: " + "; ".join(p["Name"] for p in programs[:5]))

    # Fetch a stream link the way Jellyfin's tuner does: from inside the container.
    playlist = subprocess.run(["docker", "exec", CONTAINER, "curl", "-s", status["PlaylistUrl"]],
                              capture_output=True, text=True, check=True).stdout
    first = on[0]
    slug_name = first["Name"].rsplit(" ", 1)
    url = next(line for line in playlist.splitlines()
               if line.startswith("http") and f"/{slug_name[0].lower().replace(' ', '-')}/{slug_name[1]}/stream" in line)
    head = subprocess.run(["docker", "exec", CONTAINER, "curl", "-s", "-o", "/dev/null", "--max-time", "25", "-w",
                           "%{http_code} %{size_download} %{num_redirects}", url],
                          capture_output=True, text=True).stdout
    print(f"{first['Name']} stream link from inside the server: HTTP {head.split(' ')[0]}, {head.split(' ')[1]} bytes")
    if not head.startswith("200 ") or int(head.split(" ")[1]) < 100000:
        sys.exit("FAIL stream link did not send the game's stream")
    outside = urllib.request.Request(url.replace("http://127.0.0.1:8096", BASE).replace("http://localhost:8096", BASE), method="HEAD")
    try:
        urllib.request.urlopen(outside, timeout=10)
        sys.exit("FAIL stream link answered a request from outside the server")
    except urllib.error.HTTPError as e:
        print(f"Same link from outside the server: HTTP {e.code} (refused, as it should be)")

    # A league channel with no game plays a "no game on" picture instead of failing.
    empty = next((c for c in status["Channels"] if not c.get("Now")), None)
    if empty:
        e_slug, e_num = empty["Name"].rsplit(" ", 1)
        e_url = next(line for line in playlist.splitlines()
                     if line.startswith("http") and f"/{e_slug.lower().replace(' ', '-')}/{e_num}/stream" in line)
        got = subprocess.run(["docker", "exec", CONTAINER, "curl", "-s", "-o", "/tmp/slate.ts", "--max-time", "6",
                              "-w", "%{http_code} %{content_type} %{size_download}", e_url],
                             capture_output=True, text=True).stdout
        print(f"{empty['Name']} (no game) from inside the server: {got}")
        code, ctype, size = (got.split(" ") + ["", "", "0"])[:3]
        if code != "200" or "mp2t" not in ctype or int(size or 0) < 10000:
            sys.exit("FAIL empty league channel did not play the no-game picture")
    else:
        print("Every league channel has a game, so the no-game picture was not checked")

    # The Live Sports library (a Jellyfin channel) for apps that can't show the web page.
    uid = auth["User"]["Id"]
    chans = need(admin.get(f"/Channels?userId={uid}"), "channels list")["Items"]
    ls = next((c for c in chans if c["Name"] == "Live Sports"), None)
    if not ls:
        sys.exit(f"FAIL Live Sports library missing; channels: {[c['Name'] for c in chans]}")
    folders = need(admin.get(f"/Channels/{ls['Id']}/Items?userId={uid}"), "Live Sports folders")["Items"]
    print("Live Sports folders: " + ", ".join(f["Name"] for f in folders))
    live_folder = next(f for f in folders if f["Name"] == "On now")
    games = need(admin.get(f"/Channels/{ls['Id']}/Items?userId={uid}&folderId={live_folder['Id']}"), "On now")["Items"]
    print(f"On now: {len(games)} games, e.g. " + "; ".join(g["Name"] for g in games[:3]))
    if games:
        info = need(admin.post(f"/Items/{games[0]['Id']}/PlaybackInfo?userId={uid}", {}), "playback info")
        srcs = info.get("MediaSources", [])
        print(f"Playing '{games[0]['Name']}': {len(srcs)} source(s), " + (srcs[0].get("Name", "?") if srcs else "none"))
        if not srcs:
            sys.exit("FAIL a Live Sports game has no playable source")
        if any(s.get("Path") or s.get("RequiredHttpHeaders") for s in srcs):
            sys.exit("FAIL a Live Sports game's source names a stream address")
        names = [g["Name"] for g in games]
        if len(names) != len(set(names)):
            sys.exit("FAIL a game is listed more than once")
        try:
            urllib.request.urlopen(f"{BASE}/Videos/{games[0]['Id']}/stream?static=true", timeout=20)
            sys.exit("FAIL a Live Sports game plays without signing in")
        except urllib.error.HTTPError as e:
            print(f"Playing it without signing in: HTTP {e.code} (refused, as it should be)")
    print("PASS")


if __name__ == "__main__":
    main()
