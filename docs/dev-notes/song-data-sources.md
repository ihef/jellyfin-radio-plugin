# Internet radio for Jellyfin: getting song data from stations

Dec 13, 2026 · @Ira

## Short answer

Song data can be had for most music stations the plugin plays, but no single method covers them all. The plugin needs four ways in, tried in this order for each station:

1. **A station API** (a now-playing web address run by the broadcaster). Best data: separate artist and title, often album and cover art, and it works the same whether the station plays direct, through the server or as HLS. Known and reusable for FIP, France Inter, France Info, SWR3, SomaFM, KEXP, BBC stations and every station hosted by Triton (`*.streamtheworld.com`).
2. **ICY titles read by the server** from the stream itself (`StreamTitle='Artist - Title'`). Covers most Icecast and Shoutcast MP3 and AAC streams: all of SomaFM, Radio Paradise's AAC and MP3 streams, and many small stations. One text line, usually "Artist - Title", split by the plugin.
3. **Tags inside the media**: timed ID3 in HLS segments, or Ogg comment headers in Ogg FLAC, Vorbis and Opus streams.
4. **Nothing**: speech stations (BBC World Service, Deutschlandfunk, WBUR at most hours) and stations that send only a show name (NTS). For these the plugin shows the station name as now.

The key design point: **the server, not the app, should fetch the song**. The Jellyfin apps play a direct stream with a plain request that drops ICY titles, and through-server conversion by ffmpeg also drops them. So the plugin opens its own short connection (or calls the API) every 15 to 30 seconds per station that someone is listening to, caches the answer, and hands it to the apps.

Ira ran the home check twice on Dec 13. ICY gave a song on 18 of the 27 starter stations and a show or station name on 4 more; the three Radio France stations offer no ICY and need their API. Stations disagree on the order of artist and title, so the plugin needs a title pattern per station (details in the starter table).

## Ways stations send song data

### ICY titles in the stream (Icecast and Shoutcast)

- **How to ask:** send the request header `Icy-MetaData: 1`. A server that supports it answers with `icy-metaint: N`.
- **What arrives:** after every N bytes of audio comes one length byte L, then L×16 bytes of text such as `StreamTitle='Artist - Title';StreamUrl='';`, padded with zero bytes. L is 0 when the title hasn't changed.
- **Reading it:** the value ends at `';`, not at the first apostrophe, because titles contain apostrophes. Text is usually UTF-8, sometimes Latin-1; decode as UTF-8 and fall back to Latin-1 when that fails.
- **Splitting:** split on the first " - ". Some stations put the title first, send only the show name, or send ads and station IDs between songs; the plugin should treat anything without " - " as "no song".
- **iHeartRadio streams** send an extended form: `Artist - text="Title" song_spot="M" length="00:04:15" ...`. cliamp shows how to pull artist and title out of it.
- **Shoutcast v1 servers** answer with the status line `ICY 200 OK` instead of `HTTP/1.1 200 OK`. .NET's HttpClient rejects that, so the plugin needs a small socket reader for these (Radio Guide handles it the same way in Python).
- **Cost:** one extra connection per station while anyone listens. Radio Guide connects, reads to the first title block, disconnects, and caches the result for 20 seconds; that is cheap and is the pattern to copy.

### Station now-playing APIs

Many broadcasters publish the current track as JSON, usually with artist, title, album, start time and cover art. The ones that matter for the starter list:

| Broadcaster | Address (from the reviewed code) | Notes |
| --- | --- | --- |
| Radio France (FIP, France Inter, France Info) | `api.radiofrance.fr/livemeta/live/{id}/{name}` (FIP 7/fip\_extended, Inter 1/inter\_player, Info 2/info\_player) | No ICY titles on their Icecast streams, so this is the only source. Poll every 15 s. |
| SWR (SWR3) | `www.swr.de/~webradio/administration/playerbar-swr3/swr3-playerbar-100~playerbarContainer.json` | Artist, title, cover, current show and presenter. |
| SomaFM | `somafm.com/songs/{channel}.json` | Recent songs with artist, title, album; also ICY. |
| KEXP | `api.kexp.org/v2/plays/?limit=5` | Plays with artist, song, album, cover; air breaks show as non-track plays. |
| BBC | `rms.api.bbc.co.uk/v2/services/{service}/segments/latest` | Needs the header `Origin: https://www.bbc.co.uk` or it refuses. World Service is speech, so no songs. |
| Triton-hosted stations | `np.tritondigital.com/public/nowplaying?mountName=...&numberToFetch=1&eventType=track` | Mount name comes from the `*.streamtheworld.com` stream address. |
| NTS | `www.nts.live/api/v2/live` | Show name and description only, not songs. |
| AzuraCast, laut.fm, RadioKing | Standard per-platform addresses | Recognisable from the stream host; useful for stations users add. |

Other stations on the starter list have track lists on their web sites (KCRW, The Current, WQXR, WWOZ, WFMU, Jazz24, Radio Paradise). Their APIs were not in the reviewed code, so each needs a quick look before the plugin relies on it.

### Tags inside the media

- **HLS timed ID3:** many HLS radio streams (Radio France, BBC, iHeart, SomaFM's HLS) carry ID3 frames `TIT2` (title) and `TPE1` (artist) at the start of segments, or as `EXT-X-DATERANGE` and fMP4 `emsg` boxes. hls.js exposes them to web pages; ffmpeg reads them from packed-audio segments.
- **Ogg comment headers:** Ogg FLAC, Vorbis and Opus streams (Radio Paradise's FLAC streams) start a new chained stream for each song with `ARTIST=` and `TITLE=` comments. icecast-metadata-js shows how to read them.

### Server status pages

Icecast's `/status-json.xsl` and Shoutcast's `/stats` or `/7.html` list the current title for each mount. They are a fallback when the stream itself sends no titles, but many hosts turn them off or put a proxy in front.

## By stream type: direct, through server, HLS, playlists

The source of song data depends on how the station's audio is sent, not on how Jellyfin plays it. What changes with the play mode is only who can see the in-stream titles. In every mode, a station API works the same way, so the plugin should prefer it wherever one is known.

| How the plugin plays it | Who has the stream | Where song data can come from |
| --- | --- | --- |
| **Direct MP3 or AAC** (app or Sonos fetches the station itself) | The app or speaker | Station API, or the plugin's own short ICY connection. The app's request doesn't ask for ICY, and a browser can't read it anyway. |
| **Through the server** (ffmpeg converts, for example to FLAC for Sonos) | Jellyfin's ffmpeg | Station API, or the plugin's own ICY connection. ffmpeg reads the first title only and drops later changes (ffmpeg ticket 4566), and Jellyfin's stream relay sends a plain request, so neither passes titles on. |
| **HLS** (always through the server since D19) | Jellyfin's ffmpeg | Station API first. Otherwise the plugin fetches the newest segment itself every 30 s or so and reads its ID3 tags (`TIT2`, `TPE1`). |
| **HLS FLAC** (D22, converted by the server) | Jellyfin's ffmpeg | Same as HLS: API, or ID3 if the station puts it in the segments. |
| **Ogg FLAC, Vorbis or Opus** (for example Radio Paradise FLAC) | App, or ffmpeg | Station API, or the plugin reads the Ogg comment header each time a new song's stream starts. |
| **Playlist address** (.pls, .m3u, .asx, .xspf) | Whatever the playlist points at | The plugin already resolves the playlist to the real stream address; the song reader uses that address and then follows the row above. |
| **Shoutcast v1** ("ICY 200 OK") | Usually played through the server | ICY via a small socket reader, or the Shoutcast `/7.html` page. |

Two things follow from this table:

- **One server-side reader serves every play mode.** It runs only for stations that someone is playing, polls on a timer, and caches the answer for 15 to 30 seconds so that ten listeners cost one request.
- **Per-station settings are small.** The reader needs to know which method to use (API, ICY, HLS ID3, Ogg tags, none), plus an API address where there is one. The station check on save (D17) can fill this in by asking for ICY once and noting whether `icy-metaint` comes back and whether the title looks like "Artist - Title". A built-in list maps known hosts (radiofrance.fr, somafm.com, streamtheworld.com, kexp, swr.de) to their APIs.

## Starter stations, the source for each

"Confirmed in code" means one of the reviewed projects uses that source for this station today. "Expected" means it rests on how the host usually behaves and needs the home check. Speech stations are listed so the plugin knows to show nothing rather than keep trying.

| Station | Best source | What Ira's home check showed (Dec 13, second run) |
| --- | --- | --- |
| FIP | Radio France API (7/fip\_extended) | No ICY offered. API is the only source. |
| France Inter | Radio France API (1/inter\_player) | No ICY offered. Mostly talk. |
| France Info | Radio France API (2/info\_player) | No ICY offered. News, programme name only. |
| SWR3 | ICY, or SWR playerbar JSON for covers | `Artist - Title` ("Dua Lipa feat. Pierre de Maere - These walls"). |
| SomaFM Groove Salad, Drone Zone, Secret Agent, Underground 80s | ICY | `Artist - Title` on all four. StreamUrl holds the channel logo, not a cover. |
| Radio Paradise | ICY | `Artist - Title`, and StreamUrl holds the album cover address. |
| WERS (through server) | ICY | `Artist - Title`. Normal HTTP server, not Shoutcast v1. |
| Ambient Sleeping Pill | ICY | `Artist - Title`. |
| 101 Smooth Jazz | ICY | `Artist - Title` (with a trailing space to trim). |
| Heart 80s | ICY | `Artist - Title`, plus Global's own coded track field. |
| Jazz24 | ICY | `Artist - Title`, and StreamUrl carries separate `artist=`, `title=`, `album=` fields. Use those. |
| KEXP | KEXP plays API, or ICY | ICY works after a preroll ad: `Artist - Title`, with the show name in StreamUrl. The title may be cut short ("Wrapt in a Beau"), so the API is better. |
| KCRW | ICY, own pattern | `Title-Artist-Album` with bare hyphens ("Deeper Love (Feat. Paul Weller)-Stone Foundation-Is Love Enough"). |
| The Current | ICY, own pattern | Preroll ad, then `Title-Artist` with a bare hyphen ("Splitter-Calexico"). |
| WFMU | ICY, own pattern | `"Title" by Artist on Show on WFMU`. |
| Classic Vinyl HD | ICY, own pattern | `Title by Artist - Classic Vinyl on walmradio.com`. |
| WQXR | ICY, classical | `Composer - Work` ("Alexander Glazunov - Finnish Sketches, Op. 89"). |
| YourClassical Relax | ICY, classical | `"Work" - Composer -` ("Nocturne" - Ignaz Paderewski -), performer left empty. |
| WWOZ | WWOZ playlist, to look into | ICY offered, but no title arrived in 20 seconds. |
| NTS 1 | ICY or NTS API | `NTS 1 - show name`. Show name only. |
| Deutschlandfunk | ICY | Programme name ("Konzert"). |
| Dance Wave! | None | ICY sends only "Dance Wave!". |
| BBC World Service | None | ICY sends only "BBC World Service Online". |
| WBUR | None | Only preroll ad blocks in 20 seconds; news and talk. |

Totals from the second run: a song on 18 of the 27 stations by ICY (two of them classical, as composer and work), a show or station name only on 4, nothing usable on WWOZ and WBUR, and no ICY on the 3 Radio France stations, which need their API.

**What the check changes in the plan:**

- ICY covers far more starter stations than expected. A station API is needed only for the Radio France stations, and is a nice extra for covers or full titles elsewhere (KEXP, SWR3).
- **The order of artist and title can't be guessed.** Most stations send `Artist - Title`, but KCRW sends `Title-Artist-Album`, The Current `Title-Artist`, WFMU and Classic Vinyl `Title by Artist ...`, and the two classical stations put composer and work in different orders. The plugin needs a handful of named patterns, a pattern chosen per station (with `Artist - Title` as the default), and a "show the text as is" choice for anything else. The starter list can ship with the right pattern for each station.
- **Ads come as ICY blocks** with an empty title and `adw_ad='true'` (KEXP, KCRW, The Current, WBUR), mostly as a preroll when a connection opens. The reader must skip them and keep the last song. Because the plugin's reader opens its own connection, it will often hear a preroll first and should wait for the next block.
- Some streams add useful extras after the title: a cover address (Radio Paradise), separate artist and title fields (Jazz24), or the show name (KEXP).

Of the test stations: FIP needs the Radio France API; SomaFM Secret Agent and Groove Salad work with ICY; KEXP works with ICY after a short ad, and its API gives full titles; WBUR and Vermont Public are mostly talk.

## Open-source projects reviewed and what to reuse

The plugin takes no runtime libraries, so "reuse" means writing the same logic in C#. For MIT projects that can follow their code closely with a credit; for icecast-metadata-js (LGPL) it means reimplementing from the format, not copying.

### Read in full or in the relevant parts

| Project | Licence | What it shows | Take for the plugin |
| --- | --- | --- | --- |
| rrradio | MIT | The broadest set of station APIs (over 20 fetchers), plus a catalogue that records the method per station (about 1,800 by API, 42 by ICY only). One-shot ICY read with a fallback that searches for `StreamTitle='` when the browser hides `icy-metaint`. | The per-host API list and its JSON field names (Radio France, SWR, SomaFM, KEXP, BBC, Triton, AzuraCast, laut.fm, RadioKing). The idea of storing a metadata method per station. |
| cliamp | MIT | A resolver that picks a fetcher from the stream address (FIP, NTS), and an ICY reader with iHeart title cleanup. | The address-matching resolver, the FIP channel numbers, and the iHeart parsing. |
| Radio Guide | MIT | Server-side reading: handles "ICY 200 OK", reads one title block and disconnects, caches per station for 20 s, reads BBC segments, and reads HLS ID3 in the browser through hls.js. | The overall shape: short server connection plus cache. This is the closest match to what the plugin should do. |
| icecast-metadata-js | LGPL-3.0+ | Careful ICY parsing (including streams that hide the header), Ogg Vorbis, Opus and FLAC comment parsing, and readers for Icecast and Shoutcast status pages. | The rules for Ogg comment headers and status pages, rewritten from the format. |
| live-on-kexp | GPL-3.0 | KEXP plays API, polled for the latest play; separates air breaks from tracks. | Only the facts (API address, field names, air breaks), not code. |
| spinitron.rs | none stated | Reads public Spinitron schedule and playlist pages, and the KEXP API, to build playlists after a show ends. | Little for live use: it works after the fact, not in real time. Confirms KEXP's API shape. |
| WHRB radio-api | MIT | A small server that wraps Spinitron's API (which needs a per-station key) into a now-playing JSON. | Shows that Spinitron stations need a key; leave Spinitron out of v1. |

### Named in Ira's list but not opened here

- **hls.js and Android Media3:** players that expose HLS timed ID3 to apps. Useful as a reference for which ID3 forms appear (`TIT2`, `TPE1`, `PRIV`), but the plugin reads segments on the server, so neither is reused.
- **FFmpeg:** its HTTP code reads ICY, its Ogg and HLS demuxers read tags. It is what Jellyfin already uses, and the reason titles are lost: it reports only the first title. Not a source for live titles.
- **music-metadata-icy, Icecast-Server, API-Relay, the Spinitron v2 demo, Web4Radio:** further examples of the same three methods. The first two confirm the ICY format; the last three are API wrappers.

One note from Ira's list worth carrying forward: it gives a Triton mount for WERS (`WERSFMAAC`). The starter WERS address is Emerson's own server, not Triton, so WERS may have two possible sources; the home check will tell which carries titles.

## What the plugin needs to build

### Getting the song (this document's scope)

1. **A song-data method on each station**, stored with the station: Auto, Station API, ICY, HLS tags, Ogg tags, or None. Auto is the default and is filled in by the check on save.
2. **A title pattern on each station** for ICY text: `Artist - Title` (default), `Title - Artist`, `Title-Artist-Album`, `"Title" by Artist on ...`, `Title by Artist - ...`, `Composer - Work`, show name only, or "show as is". The starter list ships with the right one for each station; the station form lets Ira change it.
3. **A known-hosts list** built into the plugin, matching the stream address to an API: radiofrance.fr (with the channel id per stream), somafm.com, kexp, swr.de, bbcmedia.co.uk, streamtheworld.com (Triton), and AzuraCast, laut.fm and RadioKing hosts. Each entry is a small C# reader for that JSON.
4. **Readers for in-stream data:**
   - ICY: one connection with `Icy-MetaData: 1`, read until a block holds a title, skipping ad blocks (`adw_ad='true'`), then close. A raw-socket path for "ICY 200 OK" servers. UTF-8 with Latin-1 fallback and the `';` ending rule. Use extra fields where present (Jazz24's `artist=` and `title=`, Radio Paradise's cover address).
   - HLS: fetch the media playlist, take the newest segment, read ID3 `TIT2` and `TPE1` (and `EXT-X-DATERANGE` or `emsg` where used).
   - Ogg: read the Vorbis comment header at the start of each chained stream.
5. **A tracker on the server** that runs a reader only for stations someone is playing right now, polls every 15 to 30 seconds (Radio France asks for about 15 s), caches per station, and stops when playback stops. Ten listeners on one station cost one request.
6. **Clean-up rules:** trim spaces, ignore blank titles, ad blocks and the station's own name (Dance Wave!, BBC World Service Online), and keep the last good song across ad breaks.
7. **The check on save** (D17) gains one step: read ICY once and record whether titles come back. For HLS stations, read one segment's tags. The pattern stays a choice, since the order can't be detected reliably.

### Showing it (next stage, from the earlier investigation)

- **Casting to Sonos and other DLNA players:** the web and Android apps then show the server session's now-playing item. The plugin can change that item's name and artist in place, and the apps update with no client change. Not yet tested.
- **Playing in the web app or the Android app:** both use the same web player, which never asks the server again during playback. The plugin would add a small script to Jellyfin's web page that asks the plugin for the current song every 15 to 30 seconds and updates the now-playing bar and the phone's media notification. On Android the notification comes from the web page, so the same script covers it.
- The test plugin on the branch was started for exactly this and is paused; it can resume once Ira agrees the approach above.

## Checks to run at home, and open questions

### The home check

The repo branch has a small script, `tools/now-playing-probe.py`, that needs only Python 3. It goes through the 27 starter stations, asks each for ICY titles, and prints the first title it gets back (or says none are offered). On the Ubuntu box, from the repo folder:

```
python3 tools/now-playing-probe.py
```

It takes about a minute. The output fills in the "to check" rows of the starter table: a line like `ICY title: StreamTitle='Artist - Title';` means ICY works for that station. A station API is not checked by the script; those can be opened in a browser (for example the Radio France, SWR3 and KEXP addresses above).

### Open questions

1. **Terms of use for station APIs.** Radio France's open API has asked for a key in the past; the address the reviewed projects use works without one today, but that could change. KEXP, SomaFM and SWR publish theirs openly. Worth a look before the plugin depends on them.
2. **Polling rate.** 15 seconds for Radio France and 20 to 30 seconds elsewhere seems polite. A setting may be wanted.
3. **Classical stations** (WQXR, YourClassical) put composer and work in the title. Showing that as "artist" and "song" reads oddly; it may be better shown as one line.
4. **Cover art.** Several APIs return a picture of the album. Showing it would need the apps to accept a changing image; that belongs with the display work, not here.
5. **Stations Ira adds later.** Auto mode covers most of them through ICY. Stations behind Spinitron need a per-station key and are left out of v1.
6. **Delay.** Players buffer a few seconds, and APIs can run ahead of or behind the audio by up to half a minute, so a song change may show a little early or late.

## Sources

Code read for this document (no station was reachable from the machine it was written on):

- rrradio, `src/builtins.ts`, `src/icyMetadata.ts`, `src/triton.ts`, `src/fetchers.json`, `public/stations.json`, `public/station-capabilities.json`: https://github.com/MarkusSteinbrecher/rrradio
- cliamp, `external/radiometa/radiometa.go`, `player/icy.go`: https://github.com/bjarneo/cliamp
- Radio Guide, `scripts/serve.py`, `web/app.js`: https://github.com/alanheinen/radio-guide
- icecast-metadata-js, parsers and stats package: https://github.com/eshaz/icecast-metadata-js
- live-on-kexp, `kexp/api_client.py`: https://github.com/allaway/live-on-kexp
- spinitron.rs, `src/source/`: https://github.com/dustMason/spinitron.rs
- WHRB radio-api, README: https://github.com/WHRB/radio-api
- Jellyfin server and web client 12.4, Jellyfin Android 2.7.3 and the DLNA plugin, for how titles reach the apps (see `docs/now-playing-investigation.md`)
- Ira's research list, `radio_metadata_projects.md`
