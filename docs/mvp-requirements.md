<!--
  Internet radio for Jellyfin: MVP requirements, revision 126 (2026-12-12),
  kept up to date as decisions are made.
-->

# Internet radio for Jellyfin: MVP requirements

Version 1 of the plugin is a Jellyfin 12 channel plugin, working name **Internet Radio**, that plays a station list you keep in its settings page, on the web client, the Android app and Sonos over DLNA.

Choices marked **(proposal)** are my defaults for smaller details and can change; the five main decisions, settled, are in the last section.

## Purpose and goals

Today, internet radio in Jellyfin goes through paths built for video. Audio .strm files never get their URL swapped in, so casting them to Sonos fails, and the Live TV M3U tuner declares every station as a TV channel with video, which PlayTo can't open. The plugin sidesteps both by describing each station's stream itself.

1. **G1:** Play internet radio stations in Jellyfin without .strm files or the Live TV tuner.
2. **G2:** Cast stations from Jellyfin to a Sonos S1 zone through the DLNA plugin, with MP3 and AAC streams playing directly.
3. **G3:** Let an administrator keep the station list in the Jellyfin dashboard: add, edit, remove, paste URLs, import M3U and PLS, and load a station file with its folders, including a starter list that ships with the plugin.
4. **G4:** Run on stock Jellyfin 12.1 or later with no core or web client changes.
5. **G5:** Give a clean base for Phase 2 (stream relay, re-encoding, now-playing titles) and for an optional Radio Browser catalogue.

Success for version 1 means one MP3 and one AAC station from your list play on the web client, the Android app and a Sonos S1 zone, started from Jellyfin, for at least 30 minutes each without stopping.

## MVP scope

Version 1 covers a hand-kept station list, with a Radio Browser search for adding stations, HLS stations that the server converts (stage 3, D19), and correct playback; catalogue browsing and stream re-encoding come later. The current artist and song show in the Jellyfin apps from test build 0.8.4.1 (D24).

| Area | In version 1 | Later |
| --- | --- | --- |
| Stations | Admin-kept list: add, edit, remove, paste URLs, search Radio Browser to fill in a new station (D18); in stage 3, a starter station list and loading a station file with its folders (D21), plus M3U and PLS import and export | Radio Browser catalogue folders (version 1.1) |
| Browsing | A Radio channel with admin-made folders and an All stations folder | Per-user lists, recently played, Music library placement |
| Streams | Direct MP3, AAC and Ogg stations; PLS, M3U, ASX, XSPF and redirect resolving; HLS stations, always converted by the server (stage 3, D19) | Plugin relay endpoint that re-encodes to MP3 for Sonos (Phase 2) |
| Metadata | Station name, logo, folder, genre tags, description, codec and bitrate; the current artist and song in the Jellyfin apps, also while they control a Sonos (0.8.4.1, D24) | Artist and song in the Sonos app itself, which needs a DLNA plugin change (D16) |
| Health | Refresh task that re-checks stations and can hide dead ones | Click and vote stats, automatic URL repair |
| Clients | Whatever already plays channel audio: web, Android, DLNA to Sonos S1; also the Roku and Android TV apps through the plugin's fixes (NF-C4, D26) | A dedicated radio screen in jellyfin-web (option 4) |
| Core | No core or web client changes | Upstream fixes from option 5, such as the audio .strm URL swap |

Also out of version 1: Live TV integration, recording or time-shifting, and favourites or playlists of stations beyond what clients already allow for channel items.

## Users and target environment

An administrator keeps one shared station list, and every user on the server can browse and play it.

- **Administrator:** adds and organizes stations in the dashboard, runs or schedules the refresh task.
- **Listener:** any Jellyfin user who opens the Radio channel and plays a station on a client or casts it to a speaker.
- **Server:** Jellyfin 12.1 or later, developed and tested against 12.4, on Linux (Ubuntu and the official Docker image). Windows and macOS servers aren't tested in version 1.
- **Build:** C#, .NET 10 SDK, target net10.0; NuGet packages Jellyfin.Controller and Jellyfin.Model pinned to 12.1.0 with runtime assets excluded; started from jellyfin-plugin-template.
- **Install:** from the plugin repository on GitHub (D27): add the repository's manifest address under Dashboard > Plugins > Repositories, install Internet Radio from the catalogue and restart. A release zip can also be unpacked by hand into its own folder under the server's plugins directory.
- **Clients:** Jellyfin web client, Jellyfin Android app, and the Jellyfin DLNA plugin casting (PlayTo) to a Sonos S1 zone. Since 0.8.4.5 the Roku app (3.2.5) and the Android TV app also play stations (NF-C4).
- **Network:** the server needs outbound HTTP and HTTPS to the stations; clients reach streams through the server.

## Functional requirements

The plugin has six parts: the settings page, the channel, station media sources, play-time resolving, the refresh task and images. Each requirement has an ID for tests and issues.

### Station list (settings page)

1. **SL-1:** The plugin adds an Internet Radio page to the admin dashboard, through `IHasWebPages`.
2. **SL-2:** An administrator can add a station with: name (required), stream URL (required), folder, genre tags, logo URL, homepage URL, description, enabled flag, a Play through server option, and a stream format that the page guesses from the address when left on Auto (stream format: proposal, used until the checks in RS-3 find the format). The administrator can also search Radio Browser by name, country or tag and press Add on a result, which fills in this form (name, stream address, logo, homepage and tags) to finish and save (D18). The catalogue's codec fills in the stream format when the address doesn't show it. Results the plugin can't play, codecs other than MP3, AAC, Ogg Vorbis and Opus, say why and can't be added (test build 0.5.0.0). From test build 0.8.0.0 an HLS result can be added as an HLS station and is marked as converted by the server for every player (RS-2); it can't be added only when the catalogue names a codec other than AAC or MP3. From 0.8.1.0 an HLS result is refused only when its codec names audio the plugin can't play (FLAC, Opus, Vorbis, AC-3, ALAC, DTS); any other codec, such as the MP4 that Radio Browser gives SomaFM's AAC HLS streams, is left to the check on save. From 0.8.3.0 FLAC HLS results can be added too (D22); Opus, Vorbis, AC-3, ALAC and DTS are still refused.
3. **SL-3:** An administrator can edit and remove a station, and reorder stations within a folder. The settings page's Show folder list shows one folder's stations, and the arrows then move a station among them. Folders are added, renamed, reordered and removed on the same page; removing a folder leaves its stations with no folder. The settings page says folders, as the apps do (D20); the stored settings and the code still call them groups.
4. **SL-4:** An administrator can paste one or more stream URLs, one per line; each becomes a station named from its stream headers or its host, for editing afterwards.
5. **SL-5:** An administrator can import an M3U, M3U8 or PLS file by choosing it on their computer; loading a file from a web address isn't in stage 3 (test build 0.7.0.0). Each entry becomes a station, using `#EXTINF` titles and `tvg-logo` and `group-title` attributes where present; a `group-title` names a folder. In stage 3 these files go through the same box, preview and Add or Replace choice as station files (SL-13 to SL-15, D21). An M3U8 that is the playlist of one HLS stream is refused with a message saying to add it as a station instead.
6. **SL-6:** On any import or load that adds stations, a station whose stream address is already in the list is skipped and counted as a duplicate. Addresses are compared after normalising: scheme and host in lower case, the default port and a trailing slash dropped; the query stays. A second entry with the same address in the same file counts as a duplicate too.
7. **SL-7:** An administrator can export the list as a station file (SL-11), which loads back with nothing lost, or as an M3U file for other apps (D21).
8. **SL-8:** A Test button beside the stream address checks the address and user agent in the form without saving, and shows the result: the format, sample rate, bitrate and channels it found and, when the address is a playlist or an HLS stream with several variants, the host it would play from; or the reason it failed (test build 0.8.0.0).
9. **SL-9:** Saving the page validates each URL (scheme rule in NF-S1) and refuses invalid entries with a message beside the field.
10. **SL-10:** Saving the page updates the channel, so a changed list shows in clients without waiting for the scheduled refresh (proposal: by changing `DataVersion` and starting a channel refresh).
11. **SL-11:** The plugin reads and writes its own station file: JSON in UTF-8 holding the folders in their order, each station with its folder and settings, and the All stations setting (Station file, under Data model). No standard format holds all of these (D21); M3U and PLS stay for lists from other apps (SL-5).
12. **SL-12:** A starter station file ships inside the plugin (Starter stations, under Data model). A Load starter stations button on the settings page loads it with its folders, in the same two steps as any file (SL-14, SL-15). While the station list is empty, the Stations area shows this button with one line on what it adds (proposal).
13. **SL-13:** An administrator can load a station file of their own by choosing it on their computer. The page reads it in the browser (at most 1 MB, NF-S5) and sends it to the server, which tells a station file from M3U or PLS by its content. The page also offers the starter file as a download, as an example to copy and edit (proposal).
14. **SL-14:** Every load is two steps. The server reads the file and returns a preview: stations to add or change, duplicates, new folders, entries it skipped with the reason and place in the file, and whether the All stations setting would change. Nothing is saved until the administrator confirms. An entry is skipped when it has no name, an address that isn't absolute http or https (NF-S1), or a stream format the plugin doesn't know. In test build 0.7.0.0 an entry for an HLS stream or a playlist address (.pls, .m3u, .asx or .xspf) was skipped too; from 0.8.0.0 these load like any station, and their check resolves them (RS-1, RS-2).
15. **SL-15:** The administrator picks how a load meets the existing list: Add to my stations (the default) or Replace my stations (D21). Add puts new stations after the existing ones, skips addresses already in the list (SL-6), reuses a folder with the same name (ignoring case), adds the other folders after the existing ones in the file's order, and keeps the All stations setting, except on an empty list, where it takes the file's. Replace makes the list match the file: folders, their order and the All stations setting come from the file. A station whose address is already in the list keeps its ID, so its favourites and play count survive (CH-8), and takes the file's values; stations not in the file are removed. The page asks first, naming how many stations Replace will remove. Replace keeps a folder's ID when its name matches, ignoring case (test build 0.7.0.0).
16. **SL-16:** A load saves at once, then runs the stream check (D17) on every added or changed station in the background, six at a time, as the refresh task does (RF-6). The list shows Checking until each check ends. A station whose format the file doesn't give and the address doesn't show stays out of the channel until its check finds the format. A check result isn't a change to the list, so it doesn't raise the list's revision, and a page left open during the checks can still save (test build 0.7.0.0).

### Radio channel and folders

1. **CH-1:** The plugin registers one channel named Internet Radio that implements `IChannel`, `IRequiresMediaInfoCallback` and `IHasCacheKey`.
2. **CH-2:** `GetChannelFeatures` declares media type Audio, content type Song, and sort by name.
3. **CH-3:** The channel root lists an All stations folder first, then each admin-made folder that has at least one shown station, in the order set by the administrator; a folder with no stations doesn't show. The ShowAllStationsFolder setting hides All stations: each station then sits in its folder, and stations with no folder sit at the root after the folders. The project owner's try of 0.6.1.0 showed the setting works.
4. **CH-4:** Stations with no folder appear only in All stations. A station in a folder appears in All stations and in that folder; the folder's entry is a second Jellyfin item, so a favourite or played mark set on one doesn't show on the other.
5. **CH-5:** Inside a folder, stations are listed in the administrator's order: All stations follows the whole list, and each admin-made folder follows the same order among its stations.
6. **CH-6:** Disabled stations, stations hidden by RF-4, and HLS stations whose check refused them (RS-2) don't appear.
7. **CH-7:** Each station is a channel item of type Media, media type Audio, with `IsLiveStream` set, no running time, and name, overview, genres, tags, and image URL filled from the list. The homepage shows as a Homepage link on the station's page, because Jellyfin 12 no longer stores an item's homepage.
8. **CH-8:** Each station keeps a stable item ID derived from its station ID, so a renamed station keeps its play history and favourite status.
9. **CH-9:** The channel is enabled for every user (`IsEnabledFor` returns true), with no parental rating restriction (proposal).
10. **CH-10:** The channel also implements `ISupportsLatestMedia`, so Home shows a Recently Added in Internet Radio row with the most recently added stations. The Jellyfin client writes that title from its own words and the channel's name, so the plugin sets only the Internet Radio part. The admin-made folders' entries are dated 1 January 2000, so every station's own item comes before them.

### Station media sources

1. **MS-1:** Each station item carries one static media source, so DLNA PlayTo and other clients that read saved sources can play it.
2. **MS-2:** The media source path is the resolved stream URL from RS-1, not the playlist URL the administrator entered.
3. **MS-3:** Protocol is Http, `IsRemote` is true, and `IsInfiniteStream` is true.
4. **MS-4:** Container is the stream's real format (mp3, aac or ogg), taken from the content type or a probe, never "strm".
5. **MS-5:** `MediaStreams` holds exactly one audio stream with codec, bitrate, channels and sample rate where known, and no video stream. Saving a station checks its stream to learn these (D17, from 0.4.4.0); Sonos needs the sample rate and bitrate to take an AAC or MP3 station as it is, and without them Jellyfin converts it to FLAC.
6. **MS-6:** `RunTimeTicks` and `Size` are empty; `Bitrate` is set where known.
7. **MS-7:** `SupportsDirectPlay`, `SupportsDirectStream` and `SupportsTranscoding` are true; `RequiresOpening` is false, so no live stream object is needed. A station set to Play through server has SupportsDirectPlay off, so every player gets it through the server. The web and Android apps then get it as a plain HTTP stream, never HLS, because Jellyfin 12.4 can't serve HLS for a live audio stream (found in the project owner's test of 0.4.0.0, fixed in 0.4.2.0). An HLS station (stage 3, D19) has SupportsDirectPlay and SupportsDirectStream both off, so every player, Sonos included, gets it converted by the server. The station form ticks and greys out Play through server for an HLS station and saves it ticked (D23, test build 0.8.3.0).
8. **MS-8:** `SupportsProbing` is false for stations whose codec is already known, so playback doesn't wait on a probe of an endless stream (proposal; verify in prototype).
9. **MS-9:** A station that needs a custom User-Agent or other headers can carry them in `RequiredHttpHeaders` (proposal: an optional advanced field per station).
10. **MS-10:** The media source's `Id` is left empty, so the server gives the source the item's own ID. Jellyfin 12 drops a saved source whose ID looks like a GUID but isn't the item's, and the station then won't play (seen with prototype 0.1.0.0 on 12.4).
11. **MS-11:** On a DLNA speaker such as a Sonos, pressing play after pause starts the station again from now, for a station played direct or through the server and from any folder (0.5.1.0, in stage 2 from 0.6.1.0; worked on the project owner's Sonos S1 with both builds, Dec 12). Without this, Sonos lost the paused stream and the player closed (DLNA issue list, item 4).

### Now playing (D16, D24, D28, test build 0.8.4.1)

1. **NP-1:** While a station plays, the server reads its current song: from the Radio France now-playing address for Radio France stations, from SomaFM's song list for SomaFM stations, and from the stream's ICY titles for the rest.
2. **NP-2:** An ICY title is split into artist and title at " - ". Adverts and titles that only repeat the station's name are left out, so the app keeps the last song or the station name.
3. **NP-3:** The server opens at most one extra connection per station, however many people listen, and closes it when nobody has asked for the song for 90 seconds.
4. **NP-4:** The web and Android apps' own player shows the song as the title, "Artist · Station" as the artist line and the station as the album, and changes it within about 15 seconds of a new song.
5. **NP-5:** When an app controls a DLNA speaker such as a Sonos, the app's player shows the song the same way. The Sonos app itself still shows the stream address (D16).
6. **NP-6:** A setting, Show the song in the Jellyfin apps (on by default), turns NP-1 to NP-5 and NP-8 off; the apps then show the station's name as before, after the web page is reloaded.
7. **NP-7:** A station that sends no song shows its name as before.
8. **NP-8:** While an app that runs the Jellyfin web client (the web, Android and iPad apps) controls another device, its player checks the server's record of that device every 10 seconds and when the app comes back to the front. If the player shows another item, song or pause state, it takes the server's; if no update came over the app's live connection since the last check, or the app just came back to the front, it also reopens that connection (0.8.4.7, D28).

### Play-time resolving

1. **RS-1:** The resolver turns an entered URL into a playable stream URL: it follows HTTP redirects, and reads PLS, M3U, ASX and XSPF playlists to their first stream entry, up to 3 playlists deep. A playlist that leads to a web page, to no stream, or through more than 3 playlists fails the check with a message saying which (test build 0.8.0.0).
2. **RS-2:** An M3U8 that is an HLS playlist (has `#EXTINF` segments, `#EXT-X-TARGETDURATION` or `#EXT-X-STREAM-INF`) is an HLS station, stream format HLS, from stage 3 (D19). The server always converts it: the web and Android apps get AAC and Sonos gets FLAC, one conversion per listener (about 7% of one CPU core each for AAC on the test server). Jellyfin 12.4 played HLS this way with MPEG-TS, fMP4 and packed audio segments (HLS investigation, Dec 12). For a playlist with several bitrates the stream check keeps the best audio variant; HLS that isn't AAC, MP3 or FLAC, or is DRM-protected, is refused with a message (FLAC from test build 0.8.3.0, D22; where a playlist lists AAC or MP3 beside FLAC, the check keeps the AAC or MP3, which is lighter for the server). A save that adds an HLS address the check refuses, or changes an address to one, is refused with the check's message beside the address. A station already in the list whose HLS check refuses it stays in the settings list and out of the channel. AES-128 HLS plays; SAMPLE-AES and other key formats count as DRM (test build 0.8.0.0). A CODECS value the check doesn't know counts as not given, and the check reads a segment to find the audio (test build 0.8.1.0). The check records the codec inside the stream (AAC, MP3 or FLAC); the saved stream gives it as its audio codec, and the settings page shows it, for example HLS (FLAC) (test build 0.8.3.0).
3. **RS-3:** The resolver identifies the format from the response content type, falling back to the first bytes of the stream (MP3 frame sync, ADTS header, Ogg page).
4. **RS-4:** When a listener presses play, `GetChannelItemMediaInfo` checks the station again in the background if its last check is more than 30 minutes old, and returns at once with no new source. The play uses the saved source, and a changed result reaches the next play. Jellyfin keeps the callback's answer for 5 minutes per item (test build 0.8.0.0).
5. **RS-5:** Play never waits on the check, and a failed check keeps the resolved address and stream values an earlier check found, so the station still plays its last good stream (test build 0.8.0.0).
6. **RS-6:** Each check has a timeout of 10 seconds per station and reads no more than 128 KB of a stream and 256 KB of a playlist.

### Refresh task

1. **RF-1:** A scheduled task, Refresh internet radio stations (category Internet Radio), checks every enabled station again and saves the results on the station, which updates the saved media sources (test build 0.8.0.0).
2. **RF-2:** Default schedule is daily at 4 AM server time; the administrator can change it in Scheduled Tasks, and Check all stations now in the settings page's Stream checks area runs it at once and reports how many stations worked.
3. **RF-3:** For each station the task records the check time, the problem if any, the resolved URL, and the format, sample rate, bitrate and channels. A failed check keeps the values an earlier check found.
4. **RF-4:** A station whose daily check fails 3 times in a row is marked unavailable. A setting, Hide unavailable stations (on by default), leaves these out of the channel; they stay in the settings list, marked Unavailable with the reason. Only the daily task counts failures; a check on save, on load or at play time doesn't add to the count (test build 0.8.0.0).
5. **RF-5:** A station whose check works again, whichever check it is, is marked available and shows again. Changing a station's address clears its count.
6. **RF-6:** The task reports progress, checks 4 stations at a time, and can be cancelled; results checked before a cancel are kept.

### Images

1. **IM-1:** A station with a logo URL shows that logo as its image in clients. Jellyfin downloads the logo the first time a client shows the station and serves its stored copy from then on, so the apps and Sonos never load it from the station's site, and a stored logo keeps working if the link later breaks (checked in the 12.4 code, Dec 12).
2. **IM-2:** A station with no logo shows the channel's default radio image, which ships inside the plugin (station.png, 512 × 512, drawn Dec 11).
3. **IM-3:** The channel itself has a 16:9 Primary image from the plugin, a cartoon radio with an antenna and the words Internet Radio, sized for the wide My Media tile on Home (channel.png, 1280 × 720, drawn Dec 11; `GetChannelImage`). The same picture is the plugin's card in Dashboard > Plugins, shipped beside the DLL as thumb.png (added in 0.4.3.0; before that the card showed Jellyfin's puzzle piece).
4. **IM-4:** Every admin-made folder and the All stations folder show one default folder image, which ships inside the plugin (folder.png, 512 × 512, drawn Dec 11). All three images and their SVG sources are in the project folder jellyfin-internet-radio/images.
5. **IM-5:** The station form on the settings page shows the picture the station will have, under the logo address: the logo itself, or the plugin's radio picture (IM-2) when the address is empty. It follows the address as it is typed, half a second after typing stops, and gives the logo's size in pixels, noting when it is under 100 pixels and may look blurry. An address that doesn't load as a picture shows the radio picture faded, with a line saying so; an address that isn't http or https loads nothing. The preview is loaded by the administrator's browser, as the logos in the station list and the Radio Browser results already are; it saves nothing (project owner, Dec 13; test build 0.8.2.0).

## Non-functional requirements

The plugin must load on any Jellyfin 12.1 or later server, keep the server responsive with dead or slow stations, and accept only web stream URLs.

### Compatibility

1. **NF-C1:** Builds against Jellyfin.Controller and Jellyfin.Model 12.1.0 and loads on 12.1 through the latest 12.x; the manifest's target ABI is 12.1.0.0. Tested on 12.4.
2. **NF-C2:** Uses only public plugin interfaces; no reflection into server internals and no patching of the web client.
3. **NF-C3:** Works whether or not the DLNA plugin is installed.
4. **NF-C4:** Browses and plays in Jellyfin apps that handle channel items differently from the web client, from 0.8.4.4. A filter in the plugin (ClientCompatFilter) changes requests and answers only for this channel and its stations, and only for the app that needs it. Roku app: opening the channel lists the folders and All stations, not every station; AAC stations play converted by the server to AAC, because the Roku player refuses a stream marked aac (MP3 stations still play direct); the player shows the station logo, not the folder image. Android TV app: stations are passed as server streams, so the app no longer drops them. The web client, Android app and DLNA get the same answers as before. Details and test plan: [client-compatibility.md](client-compatibility.md).

### Performance

1. **NF-P1:** Opening the channel or a folder of up to 500 stations returns in under 1 second, served from saved data with no network calls.
2. **NF-P2:** Pressing play starts audio on the web client within 5 seconds for a reachable MP3 or AAC station on a normal connection.
3. **NF-P3:** A refresh of 100 stations finishes in under 5 minutes when every station times out.
4. **NF-P4:** A playing station doesn't start ffmpeg on the server when the client can direct play it (checked on web, Android and Sonos with MP3 and AAC).

### Errors and dead stations

1. **NF-E1:** An unreachable station, a bad playlist or a timeout never throws out of the channel or the task; it is logged and recorded on the station.
2. **NF-E2:** One failing station doesn't stop the refresh of the others.
3. **NF-E3:** A malformed import file adds the entries it can read and reports the rest as skipped with line numbers.
4. **NF-E4:** The settings page shows each station's last check result and time.

### Logging

1. **NF-L1:** Uses Jellyfin's `ILogger`; information level for task start and end with counts, warning for a station failing, debug for resolve steps.
2. **NF-L2:** Logs show a URL's scheme, host and path but drop its query string, which can carry listener tokens.

### Security

1. **NF-S1:** Station and import URLs must be absolute http or https URLs. All other schemes (file, data, ftp, smb, rtsp, rtp and so on) are refused on save, on import and on redirect, in line with the March 2026 .strm advisory GHSA-j2hf-x4q5-47j3.
2. **NF-S2:** Resolving never follows a redirect or playlist entry to a non-http(s) URL, and never reads a local file.
3. **NF-S3:** Only administrators can read or change the station list; the settings page uses the dashboard's existing admin authorization.
4. **NF-S4:** Private network addresses are allowed, so a home Icecast server works, since only administrators can add stations (proposal).
5. **NF-S5:** Imported files are capped at 1 MB; a check reads at most 256 KB of a playlist and 128 KB of a stream (RS-6).
6. **NF-S6:** Station names, descriptions and imported titles are treated as text and encoded on the settings page.

### Licensing and code

1. **NF-G1:** Licensed GPL-3.0, the license of jellyfin-plugin-template and the DLNA plugin.
2. **NF-G3:** Unit tests cover the resolver (PLS, M3U, M3U8, HLS detection, redirects, scheme refusal) and the import parser, run by `dotnet test`.

## Data model and configuration

What the administrator enters is kept in the plugin's configuration file; what the refresh task learns is kept in a separate state file, so a settings save and a running refresh never overwrite each other (proposal).

### Station (configuration)

| Field | Type | Required | Notes |
| --- | --- | --- | --- |
| Id | GUID | Yes | Made on creation, never changes (CH-8) |
| Name | text, up to 200 characters | Yes | Shown in clients |
| StreamUrl | http(s) URL | Yes | As entered; may be a playlist or redirect |
| Format | Auto, mp3, aac, vorbis or opus | No | Auto guesses from the address, then from the stream check (D17); a save is refused only when neither shows it (test build 0.7.0.0) |
| Group | text | No | The ID of one of the groups in the plugin settings, shown on the settings page as the station's Folder; empty means All stations only |
| Genres | list of text | No | Shown as genres in clients |
| LogoUrl | http(s) URL | No | Station image |
| HomepageUrl | http(s) URL | No | Shown as a Homepage link on the station's page |
| Description | text | No | Shown as overview |
| Enabled | yes or no | Yes | Default yes |
| SortIndex | number | Yes | Order inside its folder |
| UserAgent | text | No | Advanced; sent when fetching the stream (MS-9) |
| PlayThroughServer | yes or no | Yes | Default no; every player gets the station through the server (MS-7); always on for an HLS station (D23) |

### Stream check results (kept on each station)

| Field | Type | Notes |
| --- | --- | --- |
| CheckedFor | text | The address and user agent the last check was for; a different one means the station needs a new check |
| ResolvedUrl | URL | Result of RS-1 and RS-2, used as the media source path |
| CheckedFormat | text | mp3, aac, vorbis, opus or hls, as the check found it |
| HlsCodec | text | aac, mp3 or flac: the audio inside an HLS stream, as the check found it (0.8.3.0) |
| SampleRate, Bitrate, Channels | numbers | From headers or the first audio frames |
| CheckedUtc | date and time | UTC |
| CheckProblem | text | Empty when the check worked; shown on the settings page |
| FailedChecks | number | Daily failures in a row; drives RF-4 |

### Plugin settings

| Setting | Default | Notes |
| --- | --- | --- |
| Groups | empty list | Each folder's ID, name and place in the display order (the Folders section of the settings page) |
| ShowAllStationsFolder | yes | CH-3 |
| HideUnavailableStations | yes | RF-4 |
| ShowNowPlaying | yes | NP-6; the Show the song in the Jellyfin apps box (0.8.4.1, D24) |

The failure count (3), the check timeout (10 seconds) and the number of stations checked at once (4) are fixed in the plugin, not settings (test build 0.8.0.0).

Configuration is the standard `BasePluginConfiguration` XML file in the server's plugin configurations folder. Check results are kept on each station in the same file; there is no separate state file (test build 0.8.0.0).

### Station file

A station file (SL-11, D21) is one JSON object in UTF-8, at most 1 MB and 1,000 stations (proposal). It carries what an administrator sets, not what a server works out: no station IDs, dates or stream check results, because each server makes its own IDs and checks the streams itself (SL-16). Field names are the station settings' names in camelCase. A loader refuses a file whose `format` is missing or different, or whose `version` is higher than it knows, and ignores fields it doesn't know, so a later version can add fields that older builds skip (proposal). An export leaves out fields that hold their default value, such as enabled when it's yes (test build 0.7.0.0).

```json
{
  "format": "jellyfin-internet-radio-stations",
  "version": 1,
  "name": "Starter stations",
  "settings": { "showAllStationsFolder": true },
  "folders": [ { "name": "Eclectic" }, { "name": "Electronic" } ],
  "stations": [
    {
      "name": "FIP",
      "streamUrl": "https://icecast.radiofrance.fr/fip-hifi.aac",
      "folder": "Eclectic",
      "format": "aac",
      "genres": [ "Eclectic", "Jazz" ],
      "homepageUrl": "https://www.radiofrance.fr/fip"
    },
    {
      "name": "SomaFM Groove Salad",
      "streamUrl": "https://ice5.somafm.com/groovesalad-128-mp3",
      "folder": "Electronic",
      "genres": [ "Ambient", "Downtempo" ]
    }
  ]
}
```

| Field | Type | Required | Notes |
| --- | --- | --- | --- |
| format | text | Yes | Always jellyfin-internet-radio-stations |
| version | number | Yes | 1 |
| name | text | No | Shown in the preview, such as Starter stations |
| settings.showAllStationsFolder | yes or no | No | CH-3; taken by Replace, and by Add into an empty list (SL-15) |
| folders | list of objects with a name | No | Folder order in the channel; names up to 100 characters. Objects, so later versions can add folder fields |
| stations | list | Yes | Station order within each folder |
| stations: name | text | Yes | Up to 200 characters |
| stations: streamUrl | text | Yes | Absolute http or https (NF-S1) |
| stations: folder | text | No | A folder name; a name not in folders is added after them; none means no folder |
| stations: format | text | No | mp3, aac, vorbis, opus or hls; left out means guess from the address, then check (SL-16) |
| stations: genres | list of text | No |  |
| stations: logoUrl, homepageUrl, description | text | No |  |
| stations: enabled | yes or no | No | Default yes |
| stations: playThroughServer | yes or no | No | Default no (MS-7) |
| stations: userAgent | text | No | Empty means the default (MS-9) |
| stations: radioBrowserId | text | No | Catalogue station UUID; such a station is kept with Source RadioBrowser and this as SourceRef (D18), others get Source Import |

### Starter stations

The starter file ships inside the plugin as Defaults/starter-stations.json, an embedded resource, in the station file format above (SL-12). Its stations and folders come from the separate task that picks the default stations, from the most popular stations on Radio Browser and other lists of popular stations; the project owner asked that it include FIP, SomaFM Groove Salad, WBUR and WERS. FIP stays on its AAC stream played direct. Each address passes the stream check before a release ships the file, and logos are addresses on the stations' own or Radio Browser's sites rather than image files in the plugin (proposal).

## Acceptance criteria and test plan

Version 1 is done when every test below passes on the Docker test server running Jellyfin 12.4, with the plugin installed from a release build.

### Test setup

- **Server:** official Jellyfin 12.4 Docker image with its own config and plugins folders, separate from the main server; DLNA plugin version 14 installed.
- **Clients:** web client (Chrome and Firefox), Jellyfin Android app, DLNA PlayTo to one Sonos S1 zone, and the project owner's Roku app 3.2.5 on a TCL TV (from Dec 15).
- **Stations:** one each of MP3, AAC (ADTS), Ogg Vorbis; one HLS station, to check it plays converted (stage 3); one PLS playlist URL; one M3U playlist URL; one URL that redirects; one dead URL; one station on a local Icecast server.
- **Files:** an M3U with `#EXTINF`, `tvg-logo` and `group-title`; a PLS with 3 entries; a malformed M3U; a station file with three folders, a station with no folder, a field the plugin doesn't know and one entry with a file: address (D21).

### Acceptance tests

| ID | Test | Pass when | Covers |
| --- | --- | --- | --- |
| AT-1 | Install the DLL and restart | Plugin shows as Active; Internet Radio page opens | SL-1, NF-C1 |
| AT-2 | Add, edit, reorder, remove stations | Changes show in the web client channel without a manual refresh | SL-2, SL-3, SL-10 |
| AT-3 | Paste 3 URLs | 3 stations added with sensible names | SL-4 |
| AT-4 | Import the test M3U and PLS | All entries added with titles, logos and folders; re-import adds 0 and counts duplicates | SL-5, SL-6 |
| AT-5 | Import the malformed M3U | Readable entries added; bad lines reported by number | NF-E3 |
| AT-6 | Save file:, rtsp: and data: URLs | Each refused with a message | SL-9, NF-S1 |
| AT-7 | Browse the channel | Admin-made folders and All stations in the set order; disabled stations absent | CH-3 to CH-6 |
| AT-8 | Inspect a station's media info in the web client | One audio stream, correct codec and bitrate, no video, container not strm | MS-4, MS-5 |
| AT-9 | Play MP3 and AAC stations on web and Android | Audio starts within 5 seconds and plays 30 minutes; server dashboard shows direct play | NF-P2, NF-P4 |
| AT-10 | Play the PLS, M3U and redirect stations | Each plays the stream behind it | RS-1, RS-4 |
| AT-11 | Add the HLS station and play it on web, Android and Sonos | Saved with stream format HLS; plays converted by the server (AAC to the apps, FLAC to Sonos) | RS-2 |
| AT-12 | Cast MP3 and AAC stations to Sonos S1 from the web client | Sonos plays 30 minutes with no ffmpeg process for the session | G2, MS-1 to MS-7 |
| AT-13 | Cast the PLS and redirect stations to Sonos | Plays, using the URL saved by the last refresh | RS-1, RF-1 |
| AT-14 | Run the refresh with the dead station | Task completes; dead station flagged after 3 runs and hidden; returns after it is fixed | RF-1 to RF-5, NF-E1, NF-E2 |
| AT-15 | Refresh 100 stations that all time out | Finishes in under 5 minutes; server stays responsive | NF-P3 |
| AT-16 | Play the local Icecast station | Plays | NF-S4 |
| AT-17 | Read the server log after AT-9 to AT-15 | No exceptions from the plugin; no query strings in URLs | NF-L1, NF-L2 |
| AT-18 | Mark a station as a favourite, then rename it | Favourite and play count survive | CH-8 |
| AT-19 | Run `dotnet test` | All resolver and parser tests pass | NF-G3 |
| AT-20 | On an empty list, press Load starter stations and confirm | The starter folders and stations show in the channel in the file's order; the checks finish in the background and every starter station plays | SL-12, SL-15, SL-16 |
| AT-21 | Load the test station file with Add, then load it again | First load adds the good entries and their folders and reports the file: entry as skipped; the second adds 0 and counts duplicates | SL-6, SL-13 to SL-15, NF-S1 |
| AT-22 | Mark a station as a favourite, then load with Replace a file that holds its address | The page names how many stations go; after confirming, the favourite and play count survive and stations not in the file are gone | SL-15, CH-8 |
| AT-23 | Export a station file, remove every station, load the file back | Stations, folders, their order and the All stations setting match the original | SL-7, SL-11 |
| AT-24 | Play FIP, SomaFM Groove Salad and KEXP in the web player and the Android app | Each shows its current song and artist within 15 seconds, and the song changes when the station's does | NP-1 to NP-4 |
| AT-25 | Cast FIP to the Sonos from the Android app | The app's player shows the song while it controls the Sonos | NP-5 |
| AT-26 | Untick Show the song in the Jellyfin apps and reload the web page | The players show only the station name | NP-6 |
| AT-27 | In the Roku app and the Android TV app, open Internet Radio and play an MP3 station and an AAC station | The top level shows the folders and All stations only; both stations play; the Roku player shows the station logo | NF-C4 |
| AT-28 | Cast a station from the iPad app to the Sonos, lock the iPad for a few minutes, change the station and pause it from another device, then unlock | Within about 10 seconds the iPad's player shows the new station, its song and the pause state | NP-8 |

AT-12 is the test that matters most, since Sonos casting is why this plugin exists.

## Decisions

All decisions are settled; D3 differs from my recommendation and moved HLS stations to version 2, D19 then brought them into stage 3 of version 1, and D6 to D13 come from the Android wireframes review on December 11.

| ID | Decision | Answer | Why |
| --- | --- | --- | --- |
| D1 | Radio Browser catalogue in version 1? | No, version 1.1. D18 brings the search for adding stations into version 1; the catalogue folders stay in 1.1. | Version 1 should prove playback, Sonos above all, with a small known list. The catalogue adds tens of thousands of stations, paging, an outside API and filter settings. |
| D2 | One shared list or per-user lists? | One shared, admin-kept list | Fits a home server and Jellyfin's admin-only plugin settings; per-user lists need their own storage and pages. |
| D3 | HLS stations | Not in version 1; maybe version 2. Changed by D19: in stage 3 of version 1, always converted by the server. | HLS sends a playlist of short audio chunks rather than one continuous stream. Sonos S1 can't take it directly, so it would need a conversion step. |
| D4 | Folder layout | Admin-defined folders (stored as groups) plus an All stations folder | Simple to build and predictable; genre and country folders come with the catalogue. |
| D5 | Name and license | Internet Radio, GPL-3.0 | Plain name for the dashboard; same license as the template and the DLNA plugin. |
| D6 | Folder images | One default folder image for every admin-made folder (IM-4) | Keeps the station list simple; no image field per folder. |
| D7 | Channel image | 16:9, a cartoon radio with an antenna and the words Internet Radio (IM-3) | The channel shows as a wide tile in My Media on Home. |
| D8 | Latest row on Home | Yes, a Recently Added in Internet Radio row (CH-10). The Jellyfin client writes the title; the project owner agreed to this wording, Dec 12 | Jellyfin builds this row only for channels that support latest media. |
| D9 | Empty title in the phone notification | Leave it blank for now | Filling the artist field could create artist entries in the music library. |
| D10 | Where the settings page sits | Under Dashboard > Plugins only, with no menu entry of its own | Matches other plugins; admins change it rarely. |
| D11 | Position of All stations | First, as sorting by name puts it | Easy to find and needs no extra sorting work. |
| D12 | Play all in a folder | Keep Jellyfin's behaviour: it queues every station, and Next moves to the next station | Gives a simple way to flip between stations. |
| D13 | Android Auto | Not in version 1 | The Android app's car view lists only Music, Books and Playlists, not channels. |
| D14 | Jellyfin version to target | Jellyfin 12 (12.1 or later, tested on 12.4); project owner, Dec 11 | The project owner's server is now on 12.4, and the DLNA plugin for Jellyfin 12 passes live stations on without the wait seen with the 10.11 version. |
| D15 | Build order | Three stages, each with a test build: 1 the station list and settings page; 2 folders (first called groups), All stations and the Latest row; 3 images, stream checks and the HLS flag. Project owner, Dec 11. Stage 1 is test build 0.4.0.0. D18 adds a Radio Browser search before stage 2, test build 0.5.0.0. Stage 2 is test build 0.6.0.0, Dec 12, then 0.6.1.0 with the Sonos pause fix (MS-11); the project owner's try at home worked with both, and hiding All stations works in 0.6.1.0, Dec 12. 0.6.2.0 calls groups folders on the settings page (D20); the project owner's try worked and it went to main, Dec 12. D19 adds HLS stations to stage 3, and D21 adds loading stations from a file. Stage 3's first test build, 0.7.0.0 (Dec 13), holds station files and the background stream checks (D21); 0.8.0.0 (Dec 13) holds HLS, playlist addresses, the Test button, the refresh task with Hide unavailable stations, and the play-time check; images were already in place from stages 1 and 2. 0.8.1.0 (Dec 13) fixes SomaFM Groove Salad's AAC HLS streams being refused in the search and on save. 0.8.2.0 (Dec 13) adds the logo preview in the station form (IM-5). 0.8.3.0 (Dec 13) accepts FLAC HLS (D22) and locks Play through server on for HLS (D23). | Each stage gives the project owner something to try at home before the next one starts. |
| D16 | Showing the current artist and song | Show it in the Jellyfin apps (Android app and web) and on Sonos, after version 1, in Phase 2. The plugin reads the titles for the Jellyfin apps; Sonos needs a change to the DLNA plugin. Project owner, Dec 12. | Nothing in Jellyfin 12 shows a stream's song today, and the server's relay drops the titles before Sonos sees them. The DLNA plugin change has to be accepted by Jellyfin's maintainers. |
| D17 | How the plugin learns a station's sample rate and bitrate | Check the stream when a station is saved, in stage 1 (0.4.4.0), rather than assume typical values. The check reads the first few seconds of the stream: codec, sample rate, bitrate and channels. Project owner, Dec 12. | Sonos takes AAC and MP3 as they are only when these are known, so FIP was reaching it as FLAC. Real values beat guesses. The daily refresh in stage 3 (RF-1) still checks every station again. |
| D18 | Radio Browser search when adding a station | Bring the Radio Browser search into version 1, built before stage 2. On the settings page the admin searches by name, country or tag; Add fills in the station form with the name, stream address, logo, homepage and tags; the admin picks the folder and saves, and the stream check runs. The catalogue folders stay in version 1.1. Project owner, Dec 12. | Adding stations from the catalogue saves looking up stream addresses, which makes folders and sorting easier to test in stage 2, and brings logos and genre tags with each station. |
| D19 | When HLS stations come | Stage 3 of version 1, instead of maybe version 2 (D3). The server always converts an HLS station (AAC to the apps, FLAC to Sonos), and the plugin picks the best-quality variant. Project owner, Dec 12. | The HLS investigation found Jellyfin 12.4 plays HLS when the server converts it, for about one to two days of plugin work and one conversion per listener. |
| D20 | What the settings page calls station groups | Folders, the word the apps use: the Folders section, the station form's Folder list and the Show folder list (test build 0.6.2.0). Stored settings, the API and item IDs keep the group names, so nothing moves. Project owner, Dec 12. | The apps show each group as a folder, so one word for both is clearer. |
| D21 | Loading stations from a file | Stage 3 of version 1. A starter station list ships with the plugin, and a button on the settings page loads it with its folders; an administrator can also load a file of their own. Project owner, Dec 12. The project owner asked for a standard format if one covers what the plugin keeps, and none does, so the plugin uses its own JSON station file (SL-11); M3U and PLS stay for lists from other apps (SL-5). The starter stations come from a separate task that picks them (Starter stations, under Data model). The project owner settled the details the same day: each load offers Add to my stations, the default, or Replace my stations (SL-15), and stage 3 also exports the list as a station file and as M3U and loads M3U and PLS through the same box (SL-5, SL-7). | Extended M3U holds a name, an address, a logo and one folder name, but not the folder order, homepage, description, genres, Play through server, user agent or the All stations setting. PLS holds only names and addresses. XSPF has no folders. OPML has nested folders but no agreed fields for a stream or a logo. Radio Browser exports M3U, PLS, XSPF, JSON and CSV, all without folders. |
| D22 | FLAC in HLS stations | Accept it. An HLS stream with FLAC audio is converted by the server like any HLS station (AAC to the apps, FLAC to Sonos). Where a playlist lists AAC or MP3 beside FLAC, the plugin plays the AAC or MP3. Changes D19's rule that HLS must be AAC or MP3. Test build 0.8.3.0. Project owner, Dec 13. | The project owner's try of 0.8.2.0: SomaFM Groove Salad's FLAC HLS stream was refused. Jellyfin 12.4's ffmpeg reads FLAC in fMP4 HLS and converts it, so the only cost is the stream's bandwidth (about 1.1 Mb/s per listener for SomaFM's). |
| D23 | Play through server for HLS stations | The station form ticks the box and greys it out for an HLS station, with a line saying HLS always plays through the server, and saves it ticked; switching the form away from HLS gives the box back as it was. Test build 0.8.3.0. Project owner, Dec 13. | HLS always plays through the server whatever the box says (MS-7, D19), so a box that could be unticked was misleading. |
| D24 | Song display in the main plugin | Build the artist and song display into the main plugin as 0.8.4.1, with a setting to turn it off (on by default). From then on each build raises only the last number of the version. Project owner, Dec 14. | The test plugin Internet Radio Now Playing 0.3.0.0 worked on the project owner's Android app and web player, also while casting to Sonos (Dec 13). The main plugin replaces it, so the test plugin should be removed. |
| D26 | Other Jellyfin apps (Roku, Android TV) | Work around what each app does differently inside the plugin, rather than wait for changes to the apps (NF-C4). Test build 0.8.4.4 fixed the Roku station list and Android TV playback; 0.8.4.5 makes AAC stations play on the Roku and shows the station logo in its player. The project owner found every station plays on the Roku with 0.8.4.5 and asked to merge it to main, Dec 15. Next build 0.8.4.6. | The project owner's Roku app (3.2.5 on a TCL TV) listed every station at the top level, played only the MP3 stations and showed the folder picture in the player. Two things stay: station tiles in the Roku grid are black, a bug in the Roku app itself; and folder names show only on the highlighted tile, which is the Roku app's Grid View Item Titles setting. |
| D27 | Public test through a plugin repository | Make the repository public for testers and publish each build as a GitHub Release, with a manifest.json on main that Jellyfin servers read as a plugin repository, so testers install and update from Dashboard > Plugins. A GitHub Action builds the zip, attaches it to the release and adds the version to the manifest. The README is written for testers, and the claude.ai working copies are no longer linked from the repository. Project owner, Dec 15. Next build 0.8.4.6. | Replaces the earlier choice to leave a repository manifest out of version 1. |
| D28 | Cast player falls behind the server | Build a resync into the plugin's web script (NP-8) rather than wait for an app fix: while casting, check the server's record every 10 seconds and when the app comes back to the front, update the player when it differs, and reopen a quiet live connection. Part of the song display, so the Show the song in the Jellyfin apps setting turns it off too. Project owner, Dec 19. | The iPad app (1.8.0.5) kept an old station and pause state while casting to a Sonos, while the server's record was right after every step in a replay on a 12.4 test server, so the app had stopped getting updates. The resync depends on the web client's remote player keeping its state in lastPlayerData, which a client update could change. |

## Risks and open questions

A two-day prototype of CH, MS and RS against Sonos should settle the first three before the rest is built (proposal).

1. **R1: Sonos S1 and the relayed stream.** How Sonos handles Jellyfin's relay of an endless stream: content type, no length, chunked transfer. If it fails, Phase 2's relay moves into version 1. On Dec 11, prototype 0.1.0.0 played all four test stations on the project owner's own 10.11 server, which had earlier local fixes. In a cloud test on Jellyfin 12.4 with DLNA plugin version 14, prototype 0.2.0.0 streams started over DLNA at once, both passed on and converted by the server. On Dec 11 the project owner ran the Sonos test at home on Jellyfin 12.4 with DLNA plugin 14.0.0.0 and prototype 0.2.0.0: the plugin loaded and all four stations cast to a Sonos S1 speaker, both those passed on and those converted by the server. R1 is settled for the prototype; the acceptance tests check it again with the full plugin.
2. **R2: Web client and endless MP3.** Whether the web client direct plays an endless MP3 or forces HLS transcoding; transcoding would break NF-P4 on web.
3. **R3: Favourites and playlists.** How channel audio items behave as favourites and in playlists across web, Android and DLNA. Version 1 accepts whatever clients do today.
4. **R4: Stale URLs on Sonos.** PlayTo reads only saved sources, so a station whose playlist target changes plays on Sonos only after the next refresh. A daily refresh plus refresh on save (SL-10) should be enough.
5. **R5: Probing.** Whether Jellyfin probes an endless remote source when `SupportsProbing` is true, delaying play (MS-8).
6. **R6: Item IDs on rename.** Whether `ChannelManager` keeps the item ID stable when the name changes, as CH-8 assumes.
7. **R7: Upstream fix.** The audio .strm fix (option 5) is separate work; if merged, your existing .strm setup would also work, but version 1 doesn't depend on it.
8. **R8: Starter addresses go stale.** Stations move their streams. The refresh task flags a dead starter station (RF-4), and a plugin update can ship a new starter file, but loading it again with Add adds a moved station as a new one beside the old. Proposal: Add also treats two stations with the same radioBrowserId as the same station and offers to update its address.

## Sources

- Jellyfin server source, tags v10.11.11 and v12.4: `IChannel`, `ChannelItemInfo`, `MediaSourceInfo`, `InternalChannelFeatures`, `IRequiresMediaInfoCallback`
- [jellyfin-plugin-template](https://github.com/jellyfin/jellyfin-plugin-template)
