#!/usr/bin/env python3
"""Play live games on the local dev server (after scripts/dev_check.py) and check which channel really plays.

Restarts the dev container first, so no channel is known to be broken yet. For each live game it plays
"Best available" the way an app does (PlaybackInfo, then HLS) and measures the picture that comes out; games whose
best channel is dead or silent must still play. Then it plays one game from a source chosen by id.
"""
import json
import subprocess
import sys
import time
import urllib.request

import dev_check as dev

PROFILE = {"MaxStreamingBitrate": 100000000, "DirectPlayProfiles": [], "CodecProfiles": [], "SubtitleProfiles": [], "ContainerProfiles": [],
           "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac", "Protocol": "hls", "Context": "Streaming"}]}


def fetch(url, timeout=90):
    with urllib.request.urlopen(url, timeout=timeout) as r:
        return r.read()


def play(admin, uid, item, source=None):
    """Returns the picture height of the first HLS segment and how long it took."""
    started = time.time()
    body = {"DeviceProfile": PROFILE, "UserId": uid}
    if source:
        body["MediaSourceId"] = source
    info = dev.need(admin.post(f"/Items/{item}/PlaybackInfo?userId={uid}", body), "playback info")
    if "fakestreams" in json.dumps(info):
        sys.exit("FAIL playback info names the provider")
    url = dev.BASE + info["MediaSources"][0]["TranscodingUrl"]
    master = fetch(url).decode()
    variant = next(l for l in master.splitlines() if l and not l.startswith("#"))
    base = url.split("?")[0].rsplit("/", 1)[0] + "/"
    playlist = fetch(base + variant).decode()
    segment = next(l for l in playlist.splitlines() if l and not l.startswith("#"))
    data = fetch((base + variant).split("?")[0].rsplit("/", 1)[0] + "/" + segment)
    took = time.time() - started
    height = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=height", "-of", "csv=p=0", "-"],
                            input=data, capture_output=True).stdout.decode().split()
    admin.call("DELETE", f"/Videos/ActiveEncodings?deviceId=sportshub-dev-check&playSessionId={info['PlaySessionId']}")
    return (height or ["?"])[0].strip(","), took


def main():
    subprocess.run(["docker", "restart", dev.CONTAINER], check=True, capture_output=True)
    dev.wait_for_server()
    auth = dev.need(dev.Api().post("/Users/AuthenticateByName", {"Username": "admin", "Pw": dev.PASSWORD}), "sign in")
    admin, uid = dev.Api(auth["AccessToken"]), auth["User"]["Id"]
    library = next(c for c in dev.need(admin.get(f"/Channels?userId={uid}"), "channels")["Items"] if c["Name"] == "Live Sports")
    folders = dev.need(admin.get(f"/Channels/{library['Id']}/Items?userId={uid}"), "folders")["Items"]
    live = next(f for f in folders if f["Name"] == "On now")
    games = dev.need(admin.get(f"/Channels/{library['Id']}/Items?userId={uid}&folderId={live['Id']}"), "games")["Items"]
    bad = 0
    for game in games:
        item = dev.need(admin.get(f"/Items/{game['Id']}?userId={uid}"), "details")
        sources = item.get("MediaSources") or []
        height, took = play(admin, uid, game["Id"])
        print(f"{game['Name']}: best available -> {height}p in {took:.1f} s; choices: {' | '.join(s['Name'] for s in sources)}")
        bad += not height.isdigit()
        if game is games[0] and len(sources) > 2:
            chosen = next((s for s in sources if "Sports USA" in s["Name"]), sources[-1])
            height, took = play(admin, uid, game["Id"], chosen["Id"])
            print(f"  chosen {chosen['Name']} -> {height}p in {took:.1f} s")
            bad += not height.isdigit()
    print("FAIL" if bad else "PASS")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
