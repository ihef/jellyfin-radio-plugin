<!--
  Internet radio for Jellyfin: plugin feasibility, revision 1 (2026-12-11).
  One prior-art note in the Prior art and What I read sections is left out of
  this copy at the project owner's request.
  Note added 2026-12-11: the project now targets Jellyfin 12 (12.1 or later,
  tested on 12.4), Ira's decision of Dec 11. A check of the 12.4 source found
  the same gap: audio .strm items still never get their URL swapped. The
  verdict holds; see mvp-requirements.md D14 and architecture.md
  "Jellyfin 12 changes" for what changed.
-->

# Internet radio for Jellyfin: plugin feasibility

Dec 11, 2026 · @Ira

## Verdict

Yes, most of a proper internet radio feature can be built as a server plugin on stock Jellyfin 10.11, without touching the core.

The best fit is a **channel plugin**: a "Radio" channel whose stations are audio items with remote HTTP media sources that the plugin describes itself. That route never goes through the .strm code or the Live TV video defaults, and DLNA PlayTo (so Sonos) can use it for MP3 and AAC streams.

What a plugin can't do: add a dedicated radio player screen to the web client, or show now-playing song titles (ICY metadata) through the normal players. Those need web client or core changes. A few small core fixes are also worth sending upstream either way.

Items marked (inferred) are my reading of the code, not something I ran.

## Why the current paths are kludgy

### Audio .strm files never get their URL swapped in

- `MediaBrowser.Controller/Entities/BaseItem.cs`, `GetVersionInfo` (around line 1175): the step that replaces a .strm file's path with the URL inside it runs only for `Video` items.
- `Emby.Server.Implementations/Library/Resolvers/Audio/AudioResolver.cs` marks audio .strm items as shortcuts, and `MediaBrowser.Providers/MediaInfo/ProbeProvider.cs` reads the URL into `ShortcutPath`, so probing and metadata look fine.
- But the static media source for an audio .strm item keeps the path of the .strm file itself, with protocol File and container "strm". Anything that plays from the static source hands ffmpeg that file path. That matches what we saw when casting to Sonos.
- The same video-only check is in 10.9, 10.10, 10.11 and master, so in this code it's a long-standing gap rather than a recent regression.
- The March 2026 security fix for .strm files (advisory GHSA-j2hf-x4q5-47j3, commit 0581cd6) limited .strm targets to http, https, rtsp and rtp, but left audio out of the URL swap.

### The Live TV M3U route assumes television

- `src/Jellyfin.LiveTv/TunerHosts/M3UTunerHost.cs`, `CreateMediaSourceInfo`: every M3U channel is declared with a video stream plus an audio stream, and marked as needing to be opened as a live stream.
- `src/Jellyfin.LiveTv/TunerHosts/M3uParser.cs` never sets the Radio channel type. `MediaBrowser.Controller/LiveTv/LiveTvChannel.cs` only treats a channel as audio when its type is Radio, so every M3U station is a TV channel.
- When a live stream is served directly, the response type is hard-coded to MPEG-TS video (`video/mp2t`), with a TODO noting it. This is in `Jellyfin.Api/Helpers/AudioHelper.cs` and copied in the DLNA plugin's `src/Jellyfin.Plugin.Dlna.Playback/AudioHelper.cs`.
- DLNA PlayTo (`src/Jellyfin.Plugin.Dlna/PlayTo/PlayToSession.cs`, `CreatePlaylistItem`) only reads static media sources and never opens a live stream, so Live TV stations can't reach Sonos this way. A Jellyfin forum thread from late 2024 reports an HTTP 500 from PlayTo when casting a radio Live TV channel to Sonos, and a moderator replied that it isn't supported.
- Nothing in the server reads ICY (Shoutcast/Icecast) now-playing metadata.

## What a plugin can hook into

| Extension point | Where | What a radio plugin could do with it |
| --- | --- | --- |
| Plugin and settings page | `BasePlugin<T>`, `IHasWebPages` | Station list and options page in the admin dashboard |
| Service registration | `IPluginServiceRegistrator` | Register its own channel, tuner host, Live TV service or helpers |
| Channels | `IChannel`, `IRequiresMediaInfoCallback`, `ISupportsLatestMedia`, `IHasCacheKey` | Folders of stations; for audio, `src/Jellyfin.LiveTv/Channels/ChannelManager.cs` creates real `Audio` items and tags live ones |
| Media sources | `IMediaSourceProvider` (collected in `Emby.Server.Implementations/ApplicationHost.cs`) | Add play-time sources to any item and open its own live stream objects |
| Tuner hosts | `ITunerHost` | A radio-aware tuner that emits Radio channels with audio-only streams |
| API endpoints | Plugin assemblies are added as controllers (`Jellyfin.Server/Extensions/ApiServiceCollectionExtensions.cs`) | Its own stream relay, playlist resolving or now-playing endpoint |
| Scheduled tasks | `IScheduledTask` | Refresh the station catalogue, check dead stations |
| Web client | Only dashboard config pages | No player or screen of its own (see option 4) |

The web client loads players only from its own bundled list (`src/config.json` and `src/components/pluginManager.js` in jellyfin-web) or from scripts already on the page. A server plugin could only add one by patching the web client's page, which community script-injection plugins do; that's fragile across upgrades (inferred).

## How a channel plugin avoids the problems

- **Media sources the plugin controls.** For each station it returns a media source with the resolved stream URL, protocol HTTP, the real container (mp3, aac), an audio-only stream with codec, bitrate and sample rate, and flags for an endless remote stream. `ChannelManager` saves these, and `BaseItem.GetMediaSources` returns them before ever reaching the .strm code.
- **DLNA and Sonos.** PlayTo reads those static sources, and the Sonos profile in the DLNA plugin (`src/Jellyfin.Plugin.Dlna/Profiles/Xml/Sonos.xml`) direct-plays MP3 and AAC. The URL sent to Sonos points back at Jellyfin, whose "static remote stream" code relays the station and passes on the station's own content type (`Jellyfin.Api/Helpers/FileStreamResponseHelpers.cs`, `GetStaticRemoteStreamResult`) (inferred end to end; needs a test on your S1 gear).
- **Streams Sonos can't take directly** (HLS stations, unusual codecs) would fall back to the Sonos transcoding profile, which is FLAC. For a stream with no end that means ffmpeg running the whole time the station plays. Worth testing, and a plugin endpoint that re-encodes to MP3 is a possible fix (inferred).
- **Resolving at play time.** `IRequiresMediaInfoCallback` lets the plugin resolve PLS and M3U playlists and redirects when someone presses play. PlayTo ignores those play-time sources, so for Sonos the saved sources must already be good, refreshed by the channel refresh task (inferred).
- **Where stations come from.** A list you keep in the settings page (pasted URLs, or an M3U or PLS import), and optionally the public Radio Browser catalogue for genre and country folders.

## Options

1. **Channel plugin (recommended).** Pure plugin on stock 10.11, shows up in every client as a channel of audio items, works with DLNA, skips the .strm and Live TV paths. Costs: stations live under Channels rather than Music; favourites and playlists of channel items behave unevenly across clients; no song titles; the list updates when the channel refresh task runs.
2. **Radio-aware Live TV tuner plugin.** Gives Radio channel types and the Live TV screens. But it still goes through the live stream path, the hard-coded MPEG-TS content type and PlayTo's lack of live stream support, so Sonos stays broken without core and DLNA plugin changes.
3. **Media source provider plus its own endpoints.** Radio items in a regular library, with the plugin supplying sources and a relay endpoint that can re-encode to a Sonos-friendly MP3 and read ICY titles. The most control and the most code; still no web player screen.
4. **Dedicated audio-first player in the web client.** Needs a jellyfin-web change (contributed upstream or a fork). Only needed for a radio-specific screen with a station grid and now-playing text. Not a plugin.
5. **Small upstream fixes,** useful whatever you build: swap the URL in for audio .strm items in `GetVersionInfo`; let the M3U tuner mark stations as Radio with audio-only streams; send the right content type for live audio; let PlayTo open live streams.

## Recommendation

- **Phase 1:** a channel plugin named something like Internet Radio, with a settings page for your station list, static audio media sources and play-time playlist resolving. Test web, Android and Sonos (DLNA) playback.
- **Phase 2:** a plugin endpoint that relays or re-encodes streams for Sonos and reads ICY titles, if Phase 1 shows Sonos needs it.
- **Alongside:** the one-line-scale upstream fix for audio .strm files, which would also repair your existing setup.
- **Later, optional:** a web client contribution for a proper radio screen.

### Check in a prototype

- How Sonos S1 handles the relayed stream: content type, no length, chunked transfer.
- Whether the web client plays an endless MP3 directly or forces HLS.
- Favourites and playlists of channel audio items in the clients you use.

## Prior art

- Jellyfin's own docs describe only the Live TV M3U tuner method for internet radio.
- I found no existing Jellyfin radio channel plugin in my searches; that search wasn't exhaustive.

## What I read

- jellyfin/jellyfin, branch release-10.11.z at 10.11.11 (commit 1fbd873), with history back to October 2025; spot checks of 10.9, 10.10 and master.
- jellyfin/jellyfin-plugin-dlna, main (commit cc2d0d6, October 2026).
- jellyfin/jellyfin-web, branch release-10.11.z.
- Jellyfin docs page on internet radio and the Jellyfin forum thread on DLNA online radio and Sonos.
