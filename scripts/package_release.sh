#!/bin/sh
# Build Sports Hub in Release and package it for a manual install; never connects to a server.
# Output: dist/SportsHub_<version>/ and dist/SportsHub_<version>.zip (the layout Jellyfin's plugin catalog expects).
set -eu
cd "$(dirname "$0")/.."

VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
TARGET_ABI="${TARGET_ABI:-12.2.0.0}"
NAME=SportsHub
DIR="${NAME}_${VERSION}"
OUT=src/Jellyfin.Plugin.SportsHub/bin/Release/net10.0

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

dotnet build src/Jellyfin.Plugin.SportsHub -c Release

rm -rf "dist/$DIR" "dist/$DIR.zip"
mkdir -p "dist/$DIR"
cp "$OUT/Jellyfin.Plugin.SportsHub.dll" "$OUT/SportsHub.Core.dll" "dist/$DIR/"

# Manifest schema: MediaBrowser.Common/Plugins/PluginManifest.cs. "assemblies" whitelists the DLLs to load,
# and the server loads the plugin only when its version is >= targetAbi.
cat > "dist/$DIR/meta.json" <<JSON
{
  "category": "Live TV",
  "changelog": "Release build $(git rev-parse --short HEAD).",
  "description": "Live sports home, league channels and a Live Sports library for Jellyfin Live TV.",
  "guid": "ff4e0c5e-4e90-4d39-9731-580b3caf880b",
  "name": "Sports Hub",
  "overview": "Live sports by league",
  "owner": "25Braeden",
  "targetAbi": "${TARGET_ABI}",
  "timestamp": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "version": "${VERSION}",
  "status": "Active",
  "autoUpdate": false,
  "assemblies": ["Jellyfin.Plugin.SportsHub.dll", "SportsHub.Core.dll"]
}
JSON

( cd dist && rm -f "$DIR.zip" && zip -qrX "$DIR.zip" "$DIR" )
( cd dist && shasum -a 256 "$DIR.zip" )
echo "Packaged dist/$DIR.zip"
