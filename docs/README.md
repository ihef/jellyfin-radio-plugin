# Docs

Testers only need the [main README](../README.md). These pages are for anyone who wants to know how the plugin was designed and tested.

## Specs and designs

| File | What it is |
| --- | --- |
| [mvp-requirements.md](mvp-requirements.md) | Version 1 requirements, with requirement IDs and the decisions taken along the way (D1 onwards). |
| [architecture.md](architecture.md) | Architecture: components, stores, resolver, sync worker, API and risks. |
| [images/architecture-overview.svg](images/architecture-overview.svg) | The overview diagram from the architecture spec. |
| [feasibility.md](feasibility.md) | Why the plugin is a channel with static audio media sources, and the gaps found in Jellyfin. |
| [wireframes/android-wireframes.html](wireframes/android-wireframes.html) | Android wireframes: 13 screens with notes, in one self-contained HTML file. Open it in a browser. |
| [wireframes/screens/](wireframes/screens/) | The same 13 screens as separate HTML files, 390 px wide. |
| [client-compatibility.md](client-compatibility.md) | Which Jellyfin apps play stations, and what the plugin does for each. |
| [starter-stations.md](starter-stations.md) | The 26 starter stations and how they were picked. |
| [dlna-issues.md](dlna-issues.md) | Issues found with the Jellyfin DLNA plugin and Sonos, and where a fix would go. |

## Development notes

Investigations and the test notes written for each test build. They record what was tried and found at the time, so build numbers and details in them are often out of date.

| File | What it is |
| --- | --- |
| [dev-notes/sonos-test.md](dev-notes/sonos-test.md) | The first Sonos prototype (0.3.0.0) and what its tests found. |
| [dev-notes/stage1-test.md](dev-notes/stage1-test.md) | Stage 1 (0.4.4.0): the station list. |
| [dev-notes/search-test.md](dev-notes/search-test.md) | The Radio Browser search (0.5.0.0). |
| [dev-notes/cast-resume-test.md](dev-notes/cast-resume-test.md) | Why play after pause failed when casting to Sonos, and the fix in 0.5.1.0. |
| [dev-notes/stage2-test.md](dev-notes/stage2-test.md) | Stage 2 (0.6.2.0): folders, All stations and the Latest row. |
| [dev-notes/stage3-test.md](dev-notes/stage3-test.md) | Stage 3 (0.7.0.0 to 0.8.3.0): starter stations, station files, HLS and the daily check. |
| [dev-notes/hls-investigation.md](dev-notes/hls-investigation.md) | What supporting HLS stations takes on Jellyfin 12.4. |
| [dev-notes/now-playing-investigation.md](dev-notes/now-playing-investigation.md) | What it takes to show the artist and song in the Jellyfin apps and on Sonos. |
| [dev-notes/song-data-sources.md](dev-notes/song-data-sources.md) | Where song data comes from: ICY titles, station APIs and tags in the stream. |
| [dev-notes/now-playing-test.md](dev-notes/now-playing-test.md) | The song display in the Jellyfin apps (0.8.4.1). |
