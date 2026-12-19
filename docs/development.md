# Local development

The plugin is developed against a throwaway Jellyfin 12.4 server in Docker, never against a real server.

- Container: `jellyfin-dev-124` (Jellyfin 12.4) at http://127.0.0.1:8098, with `fakestreams-124`
  serving test video for two fake M3U tuners and an XMLTV guide.
- `scripts/deploy_local.sh` builds, packages and copies the plugin into the container's
  `config/plugins/` folder, then restarts it. Set `JF_CONFIG_DIR` and `JF_CONTAINER` if your
  dev server lives elsewhere.
- Plugins load only when the server version is >= `targetAbi` in `meta.json` (12.2 source:
  `Emby.Server.Implementations/Plugins/PluginManager.cs`), and every DLL listed in `assemblies`
  must be in the plugin folder.

Never commit playlists, guides or `.env` files: they can contain provider credentials.
