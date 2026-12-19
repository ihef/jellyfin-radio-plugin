# Internet Radio on other Jellyfin apps

Written 2026-12-15 for test builds 0.8.4.4 and 0.8.4.5. The plugin was built and tested with the Jellyfin web app
and the Jellyfin Android phone app, plus casting to Sonos. This note covers how the other Jellyfin
apps browse and play the channel, what the plugin changes in 0.8.4.4, and a short test plan.

Findings come from reading each app's source code (versions below), not from running the apps,
except where it says tested.

## Summary

| App | Browsing | Playing | Plugin fix |
|---|---|---|---|
| Web, Jellyfin Desktop / Media Player, Android phone, iOS (official app) | Fine | Fine | Not needed |
| Roku 3.2.5 | Top level showed every folder and station, stations in folders twice; station tiles show no logo | MP3 stations played, AAC stations didn't (the project owner's TV, 0.8.4.4) | 0.8.4.4 fixes the list; 0.8.4.5 fixes AAC playback and the player's picture; tile logos need a Roku app fix |
| Android TV / Fire TV 0.20.x | Fine | No station plays at all | 0.8.4.4 makes stations play through the server |
| Swiftfin (iOS/tvOS) | Channel probably empty | n/a | Not fixable in the plugin |
| Kodi, JellyCon add-on | Fine | Direct and through-server should play; HLS may fail | None yet |
| Kodi, Jellyfin for Kodi add-on | Channels not shown | n/a | Not fixable in the plugin |
| Finamp | Channels not shown (music libraries only) | n/a | Not fixable in the plugin |

## Roku (jellyfin-roku 3.2.5)

**Browsing.** When you open a channel, the Roku app asks the server for every item at every level
under it (`/Items?ParentId=<channel>&Recursive=true`). Inside folders it asks one level at a time,
which is fine. At the top level Jellyfin answered with All stations, every folder and every
station, and a station that is in a folder came twice (once from All stations, once from its folder).

0.8.4.4 adds a filter: for that one request (recursive, the Internet Radio channel's top level, no
search or type filter) it asks for the top level only. The Roku app then shows All stations and the
folders, as the other apps do. A search or a type-filtered request still covers every level.

**Pictures.** The Roku app shows channel items as tall 2:3 tiles and crops to fill them, so square
station logos lose their left and right edges. The app's "Library Image Orientation" setting offers
only portrait or landscape. The plugin can't change this.

**Song titles.** The Roku app doesn't run the web player's script, so it shows no artist and song.

**Folder names.** The Roku app shows a tile's name only on the highlighted tile unless its
setting Settings > User Interface > Libraries > Grid View Item Titles is set to Always Show.

**Station tiles.** The Roku app's library grid gives every Audio item a picture field the wrong
way (a web address where it expects a picture node), so the tile shows the station name on a black
box instead of the logo. This happens in jellyfin-roku 3.2.5 and on its master branch on
2026-12-15. It is a one-line fix in the Roku app (`components/ItemGrid/LoadItemsTask2.bs`, the
`item.Type = "Audio"` case); the plugin can't work around it.

**Player picture.** For a song, the Roku player shows the album's or parent folder's picture
before the song's own, so a station showed its folder's picture. 0.8.4.5 leaves the station's
parent out of the Roku app's request for one station, so the player shows the station's logo.

**Playing.** The Roku app asks the server for playback info with its own list of what it can play.
For a direct station whose format the Roku lists (MP3, AAC), it plays the server's copy of the
stream (`/Audio/<id>/stream?static=true`) and tells the Roku player the format by name: `mp3` or
`aac`. For through-server and HLS stations it asks the server to convert, and the server sends
plain AAC (ADTS) with no format name, so the Roku player works it out itself.

The project owner's results on a TCL Roku TV with 0.8.4.4 and the starter stations (2026-12-15): every MP3
station played, direct (Groove Salad, Drone Zone, Secret Agent, WFMU) and through the server
(WERS). Every AAC direct station failed (FIP, Radio Paradise, KEXP, KCRW). So the Roku player takes
`mp3` as a format name but not `aac`, and plays AAC fine when the server sends it unnamed.

0.8.4.5 turns off direct play for the Roku app's playback info on any station that isn't MP3. The
server then sends the station as AAC the same way it does for WERS. MP3 stations still play
directly. Tested on a local Jellyfin 12.4 server posing as the Roku app: AAC stations now get a
server stream (`stream.aac`); other apps get the same answer as before.

## Android TV and Fire TV (jellyfin-androidtv 0.20.x)

**Browsing** is fine: the app opens folders one level at a time.

**Playing.** Since version 0.19.0 (March 2025) the app's audio player only uses a stream that the
server marks as one of its own files. It skips any stream marked remote, which every station is,
so no station plays.

0.8.4.4 marks a station's stream as the server's own in the playback info the server sends to this
app (client name starting "Jellyfin for Android TV"). The app then plays it through the server.
Nothing else changes and other apps get the same answer as before.

Tested on a local Jellyfin 12.4 server, posing as the app: MP3 and AAC direct stations play from
the server's copy of the stream; through-server MP3 and HLS stations get a converted MP3 stream.

## Swiftfin (iOS and tvOS)

Swiftfin's library view, opened on a channel, asks only for live TV programmes, so Internet Radio
probably shows empty. The plugin can't change that. On iPhone and iPad, the official Jellyfin app
(which uses the web app) works.

## Kodi

- **JellyCon** lists channels and opens them one level at a time. It plays through the server
  (`/Videos/<id>/stream?static=true`), which works for direct and through-server stations. For HLS
  stations it asks for a converted HLS stream, which may fail.
- **Jellyfin for Kodi** doesn't show channels.

## Finamp

Finamp shows music libraries only, so Internet Radio isn't listed.

## Jellyfin Desktop / Jellyfin Media Player

Uses the web app with its own player, so it behaves like the web app.

## Test plan

Not every app needs testing for every build. One pass per app family covers the different ways
apps browse and play:

1. **Web** (already the main test app): covers Jellyfin Desktop and the iOS app too.
2. **Android phone** (already tested).
3. **Roku**: open Internet Radio, check the top level shows All stations and the folders only;
   open a folder; play one station of each kind: MP3 direct (SomaFM Secret Agent), AAC direct
   (FIP), through-server (WERS) and HLS if you have one. Check each plays and the player shows
   the station's logo.
4. **Android TV / Fire TV** (if one is around): play the same four stations.

Retest Roku and Android TV only when a build changes playback, the channel's folders or the
filter in `Api/ClientCompatFilter.cs`.
