#!/usr/bin/env python3
"""Write manifest.json (the Jellyfin plugin repository) from a verified release ZIP.

Usage: scripts/update_catalog.py dist/SportsHub_<version>_jellyfin-12.2.zip --tag v<version>
Earlier versions already in manifest.json are kept, newest first.
"""

import argparse
import hashlib
import json
import pathlib
import re
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
REPO = "25Braeden/jellyfin-plugin-sportscenter"
FILES = ["Jellyfin.Plugin.SportsHub.dll", "SportsHub.Core.dll", "meta.json", "sportshub.png"]


def plugin_description():
    source = (ROOT / "src/Jellyfin.Plugin.SportsHub/Plugin.cs").read_text()
    match = re.search(r'Description =>\s*"((?:[^"\\]|\\.)*)";', source)
    assert match, "Plugin.Description not found"
    return json.loads(f'"{match.group(1)}"')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("zip", type=pathlib.Path)
    parser.add_argument("--tag", required=True)
    args = parser.parse_args()

    catalog = json.loads((ROOT / "catalog/plugin.json").read_text())
    # The installed plugin shows its compiled description, so keep the two identical.
    assert plugin_description() == catalog["description"], "Plugin.cs Description differs from catalog/plugin.json"

    data = args.zip.read_bytes()
    with zipfile.ZipFile(args.zip) as archive:
        assert sorted(archive.namelist()) == sorted(FILES), "ZIP must hold exactly the plugin files at its root"
        meta = json.loads(archive.read("meta.json"))
    for key in ("guid", "name", "description", "overview", "owner", "category"):
        assert meta[key] == catalog[key], f"Release/catalog mismatch: {key}"
    assert args.tag == f"v{meta['version']}", f"Tag {args.tag} does not match version {meta['version']}"

    version = {
        "version": meta["version"],
        "changelog": meta["changelog"],
        "targetAbi": meta["targetAbi"],
        "sourceUrl": f"https://github.com/{REPO}/releases/download/{args.tag}/{args.zip.name}",
        # Jellyfin's catalog checksum is the MD5 of the ZIP, not a SHA-256.
        "checksum": hashlib.md5(data).hexdigest(),
        "timestamp": meta["timestamp"],
    }

    path = ROOT / "manifest.json"
    older = []
    if path.exists():
        older = [v for v in json.loads(path.read_text())[0]["versions"] if v["version"] != version["version"]]
    path.write_text(json.dumps([{**catalog, "versions": [version, *older]}], indent=2) + "\n")
    print(f"Wrote manifest.json: {version['version']} / ABI {version['targetAbi']} / md5 {version['checksum']}")


if __name__ == "__main__":
    main()
