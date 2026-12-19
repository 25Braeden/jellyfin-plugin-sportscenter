# Sports Hub for Jellyfin

A Jellyfin server plugin that makes live sports in Live TV easy to find, in a modern
streaming-app style. Built for IPTV setups where games are spread across hundreds of channels.

> Status: early development (0.1). Not ready for general use yet.

## What it does

| Piece | Where it shows | What you get |
|---|---|---|
| **Sports home** | Jellyfin web and desktop apps | A featured live game banner, league filter chips, "On now" rows per league and a "Starting soon" row. |
| **League channels** | Every Jellyfin app (Roku, Android TV, iOS, web…) | Channels such as `NBA 1`, `NFL 1`, `College Football 1` in the normal guide. Each one always plays a live game of that league and moves to the next game on its own. |
| **Live Sports library** | Every Jellyfin app | A browsable library of live and upcoming games with generated game cards (team colors, logos, score). |

Supported leagues: NBA, NFL, College Football, College Basketball.

## How it finds games

Sports Hub reads the guide Jellyfin already has. A program counts as a game of a league when its
guide categories name the league (`NBA`, `NFL`, `College Football`, `College Basketball`), which
most XMLTV sources provide or can be made to provide. Team names, logos and live scores come from
ESPN's public scoreboard feed, matched to the guide by time and team names.

Sports Hub respects Jellyfin's per-user Live TV permissions, and channel access rules from plugins
such as LiveTvAccess: a user only sees games on channels they can watch.

## Requirements

- Jellyfin 12.2 or newer (tested on 12.4)
- Live TV set up with a guide (XMLTV or Schedules Direct)

## Install

Until it is in a plugin repository, install it by hand:

1. Download `SportsHub_<version>.zip` from Releases and unzip it into your Jellyfin
   `config/plugins/` folder, so you get `config/plugins/SportsHub_<version>/`.
2. Restart Jellyfin, then open **Dashboard > Plugins > Sports Hub**.

## Known limitations

- Jellyfin keeps a downloaded XMLTV guide for about an hour, so the guide for the league channels can lag a
  little behind the plugin's own plan. What actually plays on a league channel always follows the live plan.
- A game that is on keeps the league channel it already has until it ends, so viewers are not moved
  mid-game. This memory is lost when Jellyfin restarts.
- A league channel with no game left plays a "no game on this channel right now" picture (made with
  Jellyfin's own ffmpeg). Someone watching it has to tune in again once a game starts (the picture says so).
- Only NBA, NFL and college football and basketball are covered, using ESPN's public schedule.

## Development

Requires the .NET 10 SDK and Docker.

```sh
dotnet build SportsHub.sln
dotnet test SportsHub.sln
scripts/package_release.sh   # dist/SportsHub_<version>.zip
scripts/deploy_local.sh      # install into a local Jellyfin dev container and restart it
```

`scripts/deploy_local.sh` never touches a remote server. See `docs/development.md` for the local
test server.

## License

GPL-3.0, the same license as Jellyfin. See `LICENSE`.

ESPN and the leagues named here are trademarks of their owners. This project is not affiliated
with or endorsed by them.
