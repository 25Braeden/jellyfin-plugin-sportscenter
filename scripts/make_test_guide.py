#!/usr/bin/env python3
"""Write fake sports channels and an XMLTV guide built from today's real ESPN schedule.

Output (for the dev stack in dev/docker-compose.yml):
  dev/tuners/sports.m3u   channels named like an IPTV provider's (national, regional, Spanish, catch-up)
  dev/tuners/sports.xml   listings for every game, written the different ways real guides write them,
                          plus studio shows and replays that Sports Hub must ignore

Streams come from scripts/make_test_streams.sh: team channels are the best, except that every third game's refuses to
play and the one after never answers; national networks are poor, local stations and the rest fair.
Only reads ESPN's public scoreboard; no credentials involved.
"""
import datetime as dt
import json
import pathlib
import sys
import urllib.request
from xml.sax.saxutils import escape

ROOT = pathlib.Path(__file__).resolve().parent.parent
OUT = ROOT / "dev" / "tuners"
LEAGUES = {
    "NBA": ("basketball/nba", "Basketball", ""),
    "NFL": ("football/nfl", "Football", ""),
    "College Football": ("football/college-football", "Football", "&groups=80&limit=400"),
    "College Basketball": ("basketball/mens-college-basketball", "Basketball", "&groups=50&limit=400"),
}


def fetch(path, day):
    url = f"https://site.api.espn.com/apis/site/v2/sports/{path}/scoreboard?dates={day}"
    with urllib.request.urlopen(url, timeout=20) as r:
        return json.load(r).get("events", [])


def t(x):
    return x.strftime("%Y%m%d%H%M%S +0000")


def main():
    eastern_today = (dt.datetime.now(dt.timezone.utc) - dt.timedelta(hours=5)).strftime("%Y%m%d")
    day = sys.argv[1] if len(sys.argv) > 1 else eastern_today
    channels = {}  # id -> name
    streams = {}  # id -> file
    programmes = []

    def channel(cid, name, stream="fair"):
        channels[cid] = name
        streams[cid] = stream
        return cid

    for league, (path, sport, extra) in LEAGUES.items():
        events = fetch(path, day + extra)
        cats = ["Sports", sport, league]
        # Keep the dev guide small: the first 12 games per league.
        for n, ev in enumerate(events[:12]):
            start = dt.datetime.fromisoformat(ev["date"].replace("Z", "+00:00"))
            end = start + dt.timedelta(hours=3)
            comp = ev["competitions"][0]
            home = next(c for c in comp["competitors"] if c["homeAway"] == "home")["team"]
            away = next(c for c in comp["competitors"] if c["homeAway"] == "away")["team"]
            venue = (comp.get("venue") or {}).get("fullName", "the stadium")
            nets = [n for b in comp.get("broadcasts", []) for n in b.get("names", [])] or ["ESPN"]
            net = nets[0]
            slug = ev["id"]

            # The national network, written as a generic title plus a description naming the teams.
            programmes.append((channel(f"us.{net}", f"Sports USA: {net}", "poor"), start, end, f"Live: {league}",
                               f"The {home['name']} host the {away['name']} at {venue}.", cats))
            # A team channel with the matchup in the title.
            programmes.append((channel(f"team.{home['abbreviation']}", f"{league.upper()} TEAMS: {home['displayName'].upper()}", ("good", "dead", "silent")[n % 3]),
                               start, end + dt.timedelta(minutes=15),
                               f"{league}: {away['displayName']} @ {home['displayName']}",
                               f"{away['displayName']} at {home['displayName']}. Venue: {venue}.", cats))
            # A local station that only names the venue, starting 10 minutes late.
            programmes.append((channel(f"local.{slug}", f"USA Locals: Station {slug[-3:]}"), start + dt.timedelta(minutes=10),
                               end, league, f"From {venue}.", cats))
            # A Spanish feed (should rank last) and a catch-up replay hours later (should be ignored).
            programmes.append((channel(f"es.{net}", f"ES: {net} Deportes"), start, end, f"Live: {league}",
                               f"{away['name']} en {home['name']}.", cats))
            programmes.append((channel(f"catchup.{net}", f"Sports USA: {net} (Catch-up)"), start + dt.timedelta(hours=6),
                               end + dt.timedelta(hours=6), league, f"The {home['name']} host the {away['name']}.", cats))
            # Studio shows around the game (should be ignored).
            programmes.append((channel(f"us.{net}", f"Sports USA: {net}", "poor"), start - dt.timedelta(minutes=30), start,
                               f"Live: {league} Pregame", "", cats))

    # Drop overlapping programmes on the same channel (several games share a network), keeping the first.
    programmes.sort(key=lambda p: (p[0], p[1]))
    kept, last_end = [], {}
    for p in programmes:
        if p[1] >= last_end.get(p[0], p[1]):
            kept.append(p)
            last_end[p[0]] = p[2]

    OUT.mkdir(parents=True, exist_ok=True)
    with open(OUT / "sports.m3u", "w") as m3u:
        m3u.write("#EXTM3U\n")
        for n, (cid, name) in enumerate(sorted(channels.items()), start=100):
            m3u.write(f'#EXTINF:-1 tvg-id="{cid}" tvg-name="{escape(name)}" tvg-chno="{n}" group-title="Sports",{name}\n')
            m3u.write(f"http://fakestreams/{streams[cid]}.ts?ch={cid}\n")
    with open(OUT / "sports.xml", "w") as xml:
        xml.write('<?xml version="1.0" encoding="UTF-8"?>\n<tv>\n')
        for cid, name in sorted(channels.items()):
            xml.write(f'  <channel id="{escape(cid)}"><display-name>{escape(name)}</display-name></channel>\n')
        for cid, start, end, title, desc, cats in kept:
            xml.write(f'  <programme start="{t(start)}" stop="{t(end)}" channel="{escape(cid)}">'
                      f"<title>{escape(title)}</title><desc>{escape(desc)}</desc>"
                      + "".join(f"<category>{escape(c)}</category>" for c in cats)
                      + "</programme>\n")
        xml.write("</tv>\n")
    print(f"Wrote {len(channels)} channels and {len(kept)} programmes for {day} to {OUT}")


if __name__ == "__main__":
    main()
