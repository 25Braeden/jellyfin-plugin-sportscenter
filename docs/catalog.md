# Publishing a release

Jellyfin users install Sports Hub from the plugin repository at
`https://raw.githubusercontent.com/25Braeden/jellyfin-plugin-sportscenter/main/manifest.json`.
That file lists every released version with its ZIP on GitHub Releases and the ZIP's MD5 checksum.

Catalog text (description, overview, owner, image URL) lives in `catalog/plugin.json`. Keep
`Plugin.Description` in `src/Jellyfin.Plugin.SportsHub/Plugin.cs` identical: an installed plugin shows its
compiled description. `scripts/update_catalog.py` refuses to run if they differ.

For a new release:

1. Bump the three version fields in `Directory.Build.props` (for example `0.1.1.0`) and commit.
2. Run the tests and build the release ZIP from that commit:

   ```sh
   dotnet test SportsHub.sln
   CHANGELOG="What changed, in one sentence." scripts/package_release.sh
   ```

   This writes `dist/SportsHub_<version>_jellyfin-12.2.zip`, with the DLLs, `meta.json` and
   `sportshub.png` at its root (Jellyfin unpacks it straight into the plugin folder).
3. Add the version to the catalog:

   ```sh
   scripts/update_catalog.py dist/SportsHub_<version>_jellyfin-12.2.zip --tag v<version>
   ```

   It checks the ZIP layout and metadata, keeps older versions, and computes the MD5 Jellyfin expects.
4. Create the GitHub release `v<version>` and upload that exact ZIP. Never rebuild or replace a published
   ZIP: its checksum is in `manifest.json`.
5. Commit and push `manifest.json`. Check that the manifest, image and ZIP URLs open, and that the
   downloaded ZIP's MD5 matches.

`meta.json` sets `autoUpdate` to false, so servers update only when an admin chooses to. Sports Hub keeps its
settings in Jellyfin's plugin configuration, separate from the plugin folder, so updating keeps them. Never put
playlists, guides or provider credentials in a release, manifest, screenshot or commit.
