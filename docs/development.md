# Local development

Sports Hub is developed against a throwaway Jellyfin 12.4 in Docker, never against a real server.

## One-time setup

```sh
scripts/make_test_streams.sh                     # fake streams of different quality (needs ffmpeg)
scripts/make_test_guide.py                       # fake sports channels + guide from today's ESPN schedule
docker compose -f dev/docker-compose.yml up -d   # Jellyfin at http://localhost:8099
```

## Each change

```sh
dotnet test SportsHub.sln
scripts/deploy_local.sh     # build, install into dev/state/config/plugins, restart the container
scripts/dev_check.py        # set the server up if needed and check the league channels end to end
scripts/play_check.py       # play every live game there, through dead and silent channels too
```

`scripts/dev_check.py` finishes the startup wizard (admin password `dev`, or `SPORTSHUB_DEV_PASSWORD`),
adds the fake tuner and guide, refreshes the guide, presses Sports Hub's setup, refreshes again and
checks that games were matched, the league channels exist with games in their guide, a stream link
sends video from inside the server, and is refused from outside it.

The fake guide (`scripts/make_test_guide.py`) writes each game the ways real IPTV guides do: a generic
"Live: NBA" title with a description, a team channel with the matchup in the title, a local station
that names only the venue, a Spanish feed, a catch-up replay hours later and a pregame show. Run it
again on a new day: the guide only covers the day it was made for.

`live_sports_access_test.py` in the LiveTvAccess repository tries to play and see games as someone who may not (not signed
in, no sports channels, no Live TV), and searches every reply and the log for provider addresses. Run it with both plugins
and with Sports Hub alone.

## Notes

- Jellyfin keeps one list per library folder for all users, deletes items the latest list left out, and caches an item's
  stream for five minutes without saying who asked (`src/Jellyfin.LiveTv/Channels/ChannelManager.cs`). So
  `LiveSportsChannel` always lists every access group's games, and `LiveSportsFilter` shows and plays each user's own.
- Plugins load only when the server version is >= `targetAbi` in `meta.json`, and every DLL listed in
  `assemblies` must be in the plugin folder (12.2 source: `Emby.Server.Implementations/Plugins/PluginManager.cs`).
- `dev/state`, `dev/tuners` and `dev/test-media` are gitignored. Never commit real playlists, guides or
  `.env` files: they can contain provider credentials.
