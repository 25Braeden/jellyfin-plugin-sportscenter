# Local development

Sports Hub is developed against a throwaway Jellyfin 12.4 in Docker, never against a real server.

## One-time setup

```sh
mkdir -p dev/test-media && cp /path/to/any-video.ts dev/test-media/live.ts   # any MPEG-TS clip
scripts/make_test_guide.py                       # fake sports channels + guide from today's ESPN schedule
docker compose -f dev/docker-compose.yml up -d   # Jellyfin at http://localhost:8099
```

## Each change

```sh
dotnet test SportsHub.sln
scripts/deploy_local.sh     # build, install into dev/state/config/plugins, restart the container
scripts/dev_check.py        # set the server up if needed and check the league channels end to end
```

`scripts/dev_check.py` finishes the startup wizard (admin password `dev`, or `SPORTSHUB_DEV_PASSWORD`),
adds the fake tuner and guide, refreshes the guide, presses Sports Hub's setup, refreshes again and
checks that games were matched, the league channels exist with games in their guide, a stream link
redirects to the right fake channel from inside the server, and is refused from outside it.

The fake guide (`scripts/make_test_guide.py`) writes each game the ways real IPTV guides do: a generic
"Live: NBA" title with a description, a team channel with the matchup in the title, a local station
that names only the venue, a Spanish feed, a catch-up replay hours later and a pregame show. Run it
again on a new day: the guide only covers the day it was made for.

## Notes

- Plugins load only when the server version is >= `targetAbi` in `meta.json`, and every DLL listed in
  `assemblies` must be in the plugin folder (12.2 source: `Emby.Server.Implementations/Plugins/PluginManager.cs`).
- `dev/state`, `dev/tuners` and `dev/test-media` are gitignored. Never commit real playlists, guides or
  `.env` files: they can contain provider credentials.
