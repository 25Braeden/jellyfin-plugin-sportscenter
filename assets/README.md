# Sports Hub artwork

`sportshub.png` (1672 x 941) is the plugin's catalog and Dashboard image: a TV outline with a basketball and a
live signal, in orange and pink on navy. It is a sibling of the LiveTvAccess artwork and does not use the
official Jellyfin mark or any league or team logo.

It is rendered from `sportshub.svg`, which is the file to edit:

```sh
rsvg-convert -w 1672 -h 941 assets/sportshub.svg -o assets/sportshub.png
```

`scripts/package_release.sh` copies the PNG into every release (`imagePath` in `meta.json`), and the catalog
links to it on GitHub (`imageUrl` in `catalog/plugin.json`).
