# Sports Hub for Jellyfin

<img src="assets/sportshub.png" alt="Sports Hub logo: a TV with a basketball and a live signal" width="420">

A Jellyfin server plugin that makes live sports in Live TV easy to find, in a modern
streaming-app style. Built for IPTV setups where games are spread across hundreds of channels.

> **Status: v0.3.0.0, early.** Tested end to end on a local Jellyfin 12.4 server with a generated guide.
> It has not been run on many real IPTV guides yet, so try it on a test server first and read
> [Known limitations](#known-limitations).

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

## Which channel plays

When several channels show a game, Sports Hub ranks them: a channel of one of the teams first, then the game's own
network, English and live channels. It also briefly tests the top channels of live games (a few seconds each, one at
a time, only while nobody is watching or recording) and remembers resolution, frame rate, bitrate and start time for two
weeks, so a good picture beats a good name. You can turn the tests off, or prefer and avoid channels by name, in
Dashboard > Plugins > Sports Hub.

League channels and "Best available" in Live Sports skip a channel that refuses or sends nothing within 5 seconds and
try the next, up to four. To choose yourself, use **Choose source** or **Sources** on a game in the web design, or the
version list on a game's page in other apps that have one.

## Requirements

- Jellyfin 12.2 or newer (tested on 12.4)
- Live TV set up with a guide (XMLTV or Schedules Direct)

## Install

### Plugin catalog (recommended)

1. In **Dashboard > Plugins > Repositories**, add a repository named **Sports Hub** with this URL:

   ```
   https://raw.githubusercontent.com/25Braeden/jellyfin-plugin-sportscenter/main/manifest.json
   ```

2. Open **Catalog**, find **Sports Hub** under Live TV, install it and restart Jellyfin.

The catalog entry has the plugin description, artwork and a checksum that Jellyfin verifies on download.

### Manual install

Download `SportsHub_<version>_jellyfin-12.2.zip` from the
[releases page](https://github.com/25Braeden/jellyfin-plugin-sportscenter/releases) and extract it into its own
folder, `config/plugins/SportsHub_<version>/` (the DLLs, `meta.json` and `sportshub.png` go directly inside).
Restart Jellyfin.

### Set it up

1. Open **Dashboard > Plugins > Sports Hub** and press **Add league channels to Live TV**. This adds the league channel
   tuner and guide to Live TV and starts a guide refresh.
2. If you use a plugin that limits which tuners each user can see (such as
   [LiveTvAccess](https://github.com/25Braeden/jellyfin-livetv-plugin)), give users the new Sports Hub tuner too.
3. The sports home page is at `/SportsHub/Web` on your server. The **Live Sports** library appears in every Jellyfin app.
   In the web app and the official phone apps, **Live Sports** opens the sports home (featured game, league rows,
   starting soon) and the home screen gets an "On now in sports" row. Other apps show folders of game tiles with
   logos and scores. To turn the web design off, use Dashboard > Plugins > Sports Hub. Nothing is written to
   Jellyfin's web files: the plugin adds its script to the start page as it is sent.

## Who can watch

A game in the **Live Sports** library plays only for a signed-in user who may see a channel that airs it. Jellyfin's own
settings decide that: Live TV access, blocked and allowed tags and parental ratings (LiveTvAccess works through these tags).
Each user sees only their own games. The provider's stream address stays on the server: apps, and Jellyfin's log of a
game, never get it.

## Known limitations

- Pieces of a game that is already being converted for someone can be fetched without signing in by anyone who knows
  their random file name, as with everything else Jellyfin converts. Some players need this.
- Users with different access rules have their own copy of each game, so an API key that names no user lists it more than once.
- Jellyfin keeps a downloaded XMLTV guide for about an hour, so the guide for the league channels can lag a
  little behind the plugin's own plan. What actually plays on a league channel always follows the live plan.
- A game that is on keeps the league channel it already has until it ends, so viewers are not moved
  mid-game. This memory is lost when Jellyfin restarts.
- A league channel with no game left plays a "no game on this channel right now" picture (made with
  Jellyfin's own ffmpeg). Someone watching it has to tune in again once a game starts (the picture says so).
- A channel is checked when it starts. If it dies mid-game, start it again or choose another source.
- The channel tests measure the picture, not whether a channel stays stable for a whole game.
- Only NBA, NFL and college football and basketball are covered, using ESPN's public schedule.

## Development

Requires the .NET 10 SDK and Docker.

```sh
dotnet build SportsHub.sln
dotnet test SportsHub.sln
scripts/package_release.sh   # dist/SportsHub_<version>/ and dist/SportsHub_<version>_jellyfin-12.2.zip
scripts/deploy_local.sh      # install into a local Jellyfin dev container and restart it
```

`scripts/deploy_local.sh` never touches a remote server. See `docs/development.md` for the local
test server and `docs/catalog.md` for publishing a release.

## License

GPL-3.0, the same license as Jellyfin. See `LICENSE`.

ESPN and the leagues named here are trademarks of their owners. This project is not affiliated
with or endorsed by them.
