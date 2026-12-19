#!/bin/sh
# Build Sports Hub in Release and package it; never connects to a server.
# Output:
#   dist/SportsHub_<version>/                       plugin folder (scripts/deploy_local.sh copies this)
#   dist/SportsHub_<version>_jellyfin-<abi>.zip     flat ZIP for the plugin catalog and GitHub releases
# Catalog text (name, description, overview, owner) comes from catalog/plugin.json.
# Set CHANGELOG="..." to describe the release in meta.json.
set -eu
cd "$(dirname "$0")/.."

VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
TARGET_ABI="${TARGET_ABI:-12.2.0.0}"
ABI_SHORT=$(echo "$TARGET_ABI" | cut -d. -f1-2)
NAME=SportsHub
DIR="${NAME}_${VERSION}"
ZIP="${DIR}_jellyfin-${ABI_SHORT}.zip"
OUT=src/Jellyfin.Plugin.SportsHub/bin/Release/net10.0
CHANGELOG="${CHANGELOG:-Release build $(git rev-parse --short HEAD).}"

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

dotnet build src/Jellyfin.Plugin.SportsHub -c Release

rm -rf "dist/$DIR" "dist/$ZIP"
mkdir -p "dist/$DIR"
cp "$OUT/Jellyfin.Plugin.SportsHub.dll" "$OUT/SportsHub.Core.dll" assets/sportshub.png "dist/$DIR/"

# Manifest schema: MediaBrowser.Common/Plugins/PluginManifest.cs. "assemblies" whitelists the DLLs to load,
# the server loads the plugin only when its version is >= targetAbi, and "imagePath" (relative to the
# plugin folder) is the picture on the Dashboard's plugin page.
VERSION="$VERSION" TARGET_ABI="$TARGET_ABI" CHANGELOG="$CHANGELOG" \
TIMESTAMP="$(date -u +%Y-%m-%dT%H:%M:%SZ)" python3 - "dist/$DIR/meta.json" <<'PY'
import json, os, sys
catalog = json.load(open("catalog/plugin.json"))
meta = {k: catalog[k] for k in ("category", "guid", "name", "description", "overview", "owner")}
meta.update({
    "changelog": os.environ["CHANGELOG"],
    "targetAbi": os.environ["TARGET_ABI"],
    "timestamp": os.environ["TIMESTAMP"],
    "version": os.environ["VERSION"],
    "imagePath": "sportshub.png",
    "status": "Active",
    "autoUpdate": False,
    "assemblies": ["Jellyfin.Plugin.SportsHub.dll", "SportsHub.Core.dll"],
})
with open(sys.argv[1], "w") as f:
    json.dump(meta, f, indent=2)
    f.write("\n")
PY

# Jellyfin unpacks a catalog ZIP straight into the plugin folder, so the files sit at the ZIP's root.
( cd "dist/$DIR" && zip -qX "../$ZIP" Jellyfin.Plugin.SportsHub.dll SportsHub.Core.dll sportshub.png meta.json )
( cd dist && { sha256sum "$ZIP" 2>/dev/null || shasum -a 256 "$ZIP"; } )
echo "Packaged dist/$DIR/ and dist/$ZIP"
