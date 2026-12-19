#!/bin/sh
# Build Sports Hub and install it into a LOCAL Jellyfin dev container, then restart that container.
# Never touches a remote server. Override the defaults with environment variables:
#   JF_CONFIG_DIR  host folder mounted at /config in the dev container
#   JF_CONTAINER   dev container name
set -eu
cd "$(dirname "$0")/.."

JF_CONFIG_DIR="${JF_CONFIG_DIR:-../jellyfin-livetv-plugin/local/jf124-test/local12/config}"
JF_CONTAINER="${JF_CONTAINER:-jellyfin-dev-124}"

TARGET_ABI="${TARGET_ABI:-12.2.0.0}" scripts/package_release.sh
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
DIR="SportsHub_${VERSION}"

mkdir -p "$JF_CONFIG_DIR/plugins"
rm -rf "$JF_CONFIG_DIR/plugins/SportsHub_"*
cp -R "dist/$DIR" "$JF_CONFIG_DIR/plugins/$DIR"
docker restart "$JF_CONTAINER" >/dev/null
echo "Installed $DIR into $JF_CONFIG_DIR/plugins and restarted $JF_CONTAINER"
