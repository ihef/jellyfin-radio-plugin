# Starter stations: how the list was picked

The starter file is `Jellyfin.Plugin.InternetRadio/Defaults/starter-stations.json` (format: MVP spec, "Station file"). 26 stations in 7 folders. Picked 2026-12-12; the project owner approved the 26 and added SomaFM Underground 80s. The project owner took out Ambient Sleeping Pill on Dec 14 (0.8.4.3), which had no logo.

Station names, streams and logos belong to the stations. The starter file only links to each station's own stream and logo addresses (or Wikimedia Commons for some logos); the plugin doesn't copy or redistribute them.

## Sources
- Radio Browser most-clicked list (clicks in the last day), read 2026-12-12 about 19:20 UTC. Its most-voted list was not used for ranking, because a few stations have inflated vote counts.
- Lists of popular internet radio stations: Digital Trends "best internet radio stations" and iTechGuides 2026. KEXP, KCRW, WFMU, NTS, WWOZ, WQXR, The Current, Radio Paradise, SomaFM and BBC World Service recur on them.
- The project owner asked for FIP, SomaFM Groove Salad, WBUR and WERS, and later SomaFM Underground 80s. FIP stays on its AAC stream, played direct.

## Folders
| Folder | Stations |
|---|---|
| Eclectic & Indie | FIP, Radio Paradise, KEXP, KCRW, The Current, WERS, WFMU, NTS 1 |
| Chill & Ambient | SomaFM Groove Salad, SomaFM Drone Zone, SomaFM Secret Agent |
| Jazz & Classical | Jazz24, WWOZ, 101 Smooth Jazz, WQXR, YourClassical Relax |
| Classic Rock & 80s | Classic Vinyl HD, Heart 80s, SomaFM Underground 80s |
| Hits | Dance Wave! |
| News & Talk | WBUR, BBC World Service |
| Europe | France Inter, France Info, Deutschlandfunk, SWR3 |

From the Radio Browser top 30 by clicks: Classic Vinyl HD, 101 Smooth Jazz, France Info, Radio Paradise, SWR3, Dance Wave!, France Inter, Heart 80s, Deutschlandfunk, BBC World Service.

## Stream checks (2026-12-12)
- Played in a test browser: Radio Paradise, KCRW, WFMU, WQXR, NTS 1, WWOZ, Jazz24, The Current, BBC World Service, Heart 80s, Ambient Sleeping Pill, YourClassical Relax, 101 Smooth Jazz, SomaFM Drone Zone, SomaFM Underground 80s, WBUR.
- Already played on the project owner's server: FIP, KEXP, SomaFM Groove Salad, SomaFM Secret Agent.
- Not reachable from the test browser, but passing Radio Browser's own check on 2026-12-11: WERS, Classic Vinyl HD, Dance Wave! (non-standard ports), France Inter, France Info, Deutschlandfunk, SWR3.
- Every address still goes through the stream check before a release ships the file (SL-12).

## Address choices
- https addresses where the station offers one, so the web client can play them direct.
- WERS has only an http stream on port 8000, so it is set to play through the server.
- WBUR's https stream is MP3 at 48 kbps. Its 64 kbps AAC stream is http only.
- WWOZ uses the stream its own listen link redirects to.

## Logos (checked 2026-12-12)
Each logo is an address on the station's own site (Wikipedia's for four stations since 0.8.4.3, see below), square, PNG or JPG, and 120 px or larger where one exists. No SVGs, since Jellyfin's handling of them is uncertain. Folder names "Classic Rock & 80s" (was "Hits & Oldies") and "Hits" (Dance Wave! on its own) are the project owner's.
- Opened and looked right in a test browser: Radio Paradise (1000 px), KEXP (152), The Current (800), WERS (270), NTS (180), SomaFM Groove Salad, Drone Zone, Secret Agent and Underground 80s (400), Jazz24 (180), WWOZ (180), WQXR (300), YourClassical (480, the network's logo; Relax has none of its own), Heart (196), Dance Wave! (270), WBUR (1920).
- Taken from Radio Browser but not opened, because the test browser couldn't reach the site: Classic Vinyl HD (port 8443), France Info, Deutschlandfunk, SWR3.
- Small: WFMU's only raster logo is a 94 px GIF.
- Jellyfin 12.4 caches a remote logo the first time it shows it.

## New logos in 0.8.4.3 (project owner, Dec 14)
The project owner saw the radio picture in place of a logo for FIP, KCRW, 101 Smooth Jazz, BBC World Service and France Inter. The FIP address on fip.fr no longer loads, and kcrw.com puts automated requests through a bot check, so Jellyfin can't fetch its icon. 0.8.4.3 gives the five stations these logos, each opened in a test browser on Dec 14:

| Station | Logo | Size |
|---|---|---|
| FIP | Wikimedia Commons, FIP_logo_2021.svg as a 500 px PNG (white on pink) | 500 |
| KCRW 89.9 Los Angeles | English Wikipedia, KCRW_2025_BLACK_LOGO_FILLED.png as a 500 px PNG (black on light grey, opaque) | 500 |
| 101 Smooth Jazz | 101smoothjazz.com's own page logo, a WebP; the file name comes from the site's page builder and may change if the site is rebuilt | 346 |
| BBC World Service | Wikimedia Commons, BBC_World_Service_2022_(Boxed).svg as a 500 px PNG (white on red) | 500 |
| France Inter | Wikimedia Commons, France_Inter_logo_2021.svg as a 500 px PNG (white on red) | 500 |

Each is opaque, so it shows on Jellyfin's dark theme. The Wikimedia addresses are the standard 500 px thumbnails Wikimedia makes from the SVG.

Stations already saved keep their logos. The project owner chose to load the starter list with Replace my stations to see what a new user sees, so there is no update for saved stations. Checked on the 12.4 test server: the station file tests pass with 26 starter stations in 7 folders.

## Left out
- Christmas FM, Christmas Hits NL: seasonal.
- RTL, Power POP, KRAL FM: HLS only. HLS comes in stage 3.
- RMC, Europe 1, Nostalgie, NRJ Hits: their stream addresses carry tracking parameters.
- MANGORADIO: vote count looks inflated.
- Radio Armisa, Hindi Gold, Bollywood Gaane Purane, CNR-1, DamarTurk, BIG 92.7: regional stations in languages other than English, French and German.
- WALM 2: religious programming.
- 80s80s: its address resolves to a per-session link.
- BBC Radio 6 Music: UK-only HLS.
- Fox News Radio: political talk; left out to keep the defaults neutral.
