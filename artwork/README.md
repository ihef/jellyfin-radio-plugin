# Internet Radio plugin images

Original artwork drawn for the Internet Radio plugin on 2026-12-11.

| File | Size | Used for | Spec |
| --- | --- | --- | --- |
| channel.png | 1280x720 (16:9) | Channel Primary image, My Media tile on Home (GetChannelImage) | IM-3 |
| station.png | 512x512 | Default image for a station with no logo | IM-2 |
| folder.png | 512x512 | Every group folder and the All stations folder | IM-4 |

The .svg files are the editable sources. The -640x360 and -256x256 PNGs are smaller previews; the plugin only needs the three main PNGs (Images/ in the project, embedded resources).

Jellyfin 10.11's web client picks a square card for images with an aspect ratio between 0.8 and 1.33, so the square station and folder images get square cards; 16:9 gets a wide card.

The words "Internet Radio" are outlines of the Inter font (SIL Open Font License 1.1), so the SVG needs no font installed.

To regenerate: `pip install cairosvg fonttools`, then `python3 make_images.py <output folder>` (needs Inter ExtraBold at /usr/share/fonts/opentype/inter/).
