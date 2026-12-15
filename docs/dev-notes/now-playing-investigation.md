# Now-playing artist and song: investigation

Status: investigation, 2026-12-11. Decision D16 (Ira, 2026-12-12): show the artist and song in the Jellyfin apps (Android app and web) and on Sonos, after version 1, in Phase 2. The MVP requirements and architecture spec now record it; the feasibility note below is still only proposed.

## Short answer

Nothing in Jellyfin 12, its web and Android clients, or the DLNA plugin shows a radio stream's current song today, and the server's own stream relay throws the song titles away before they reach Sonos. Showing them needs the plugin to read the titles itself and push them out. The plugin can reach the web client and the Android app with a modest amount of work. Sonos through the DLNA plugin can't be reached by this plugin alone.

## How stations send now-playing information

| Way | What it is | Test stations |
|---|---|---|
| ICY (Shoutcast/Icecast) in-stream titles | The player sends `Icy-MetaData: 1`; the station answers with `icy-metaint: N` and puts a short `StreamTitle='Artist - Title';` block after every N bytes of audio. Only MP3/AAC over plain HTTP streams. | SomaFM streams are known to send it (Secret Agent, Groove Salad). FIP and KEXP: not confirmed (see below). |
| Station web APIs (JSON) | Each broadcaster has its own. | FIP: Radio France `livemeta` JSON (used by community tools without a key; unofficial, and the official Radio France API needs a key). KEXP: public `api.kexp.org/v2/plays/`. SomaFM: song lists per channel on somafm.com. |
| HLS timed ID3 | Song info carried as ID3 frames inside HLS segments. | None of the test stations. HLS stations come in stage 3 (D19); see below. |

Couldn't test from the cloud: this session's network blocks the four stream hosts, so which stations really send ICY titles is from public sources, not a live check. Ira can check at home with:

```
ffprobe -v error -show_entries format_tags -of default=nw=1 https://ice5.somafm.com/groovesalad-128-mp3
```

A station that sends titles shows a `TAG:StreamTitle=` line (ffprobe asks for ICY by default). Running it on the FIP and KEXP addresses settles those two.

## What Jellyfin 12 does with them today

- **Server.** Nothing reads ICY titles (as the feasibility study found). When the server relays a remote stream as is (our "direct" stations, and every stream it hands to Sonos through DLNA), it does a plain GET that sends only the User-Agent, so the station never adds titles, and it passes back only the audio and its content type (`FileStreamResponseHelpers.GetStaticRemoteStreamResult`).
- **"Via server" stations.** ffmpeg asks the station for ICY titles and strips them; it doesn't carry title changes into the converted output (ffmpeg ticket 4566, closed as won't fix).
- **Web client and Android app.** The now-playing bar and the phone notification show the item's own name and artist fields, read once when playback starts. Browsers don't expose ICY titles to web pages, so even a station played straight from its own address shows no song.
- **DLNA plugin and Sonos.** The DLNA plugin gives Sonos a server stream address and the item's name in its DIDL metadata, but in Ira's test on Dec 12 the Sonos app showed the stream's address (such as stream.aac?DeviceProfileId=…) rather than the station name; see item 2 in dlna-issues.md. Sonos does read ICY titles itself for streams it plays as its own radio (the S1 app's "Add radio station"), but through Jellyfin the server relay has already dropped them.
- **Server hooks a plugin can use.** `ISessionManager` lets a plugin see which sessions are playing which item and send a session a text message (`SendMessageCommand`, the "DisplayMessage" command the web client shows as a pop-up note). There's no hook to change the now-playing text in a client, and live-item lyrics are read once, so they don't help either.

## Options

| Option | What it takes | Reaches | Rough effort |
|---|---|---|---|
| 0. No change | Play the station as a Sonos radio station outside Jellyfin. | Sonos only, and only for stations that send ICY. | None, but it's outside the plugin. |
| A. Plugin title reader with pop-up notes | While a station plays (seen through session events), the plugin opens one extra connection to the station asking for ICY titles and throws away the audio, or polls the station's JSON page where an admin has set one. On each new song it sends a short note to the sessions playing that station, and offers the current title at a plugin endpoint. | Web client and Android app (pop-up note, not the now-playing bar). Not Sonos. | About 2 to 3 days, plus a test build. |
| A+. Title on the plugin's own page | Same reader, plus a small "now playing" page served by the plugin that shows each station's current song. | Any browser or phone that opens the page. | About 1 more day on top of A. |
| B. Rename the item each song | Change the station item's name or description to the song. | Lists only; the playing screen still shows the old name. Churns the library database. | Small, but not recommended. |
| C. Upstream changes | A now-playing field for live items in the server and jellyfin-web, and the DLNA plugin passing titles to renderers (refreshing the DIDL metadata or forwarding ICY). | Every client, including Sonos. | Weeks, and needs the Jellyfin maintainers to accept it. |

Costs of A: one extra stream per playing station from the server (about the station's bitrate), and pop-up notes may feel noisy; they can be optional per user or per station.

## Recommendation

Keep song titles in Phase 2 as the MVP says, and finish the v1 stages first. If Ira wants titles sooner, start with option A for the web and Android clients, with ICY as the default source and an optional station JSON address for stations like FIP and KEXP. Treat Sonos titles as an upstream DLNA plugin change.

## Open questions for Ira

1. Where do you most want to see the song? Answered 2026-12-12: in the Jellyfin apps (Android app and web) and on Sonos.
2. Would a pop-up note on each new song be welcome, or only a page you open when you want to know?
3. Is one extra connection to the station per playing station acceptable on your connection?
4. Should stations with no in-stream titles (possibly FIP and KEXP) get a per-station JSON address, or be left without titles?

## Spec changes

Made on 2026-12-12 for D16: the MVP scope table and decisions table, and a Phase 2 now-playing section in the architecture spec, which also no longer says a relay endpoint alone would bring titles to Sonos. Still only proposed:

- Feasibility: add the server relay finding to "What a plugin can't do".

## HLS stations (added 2026-12-12)

D19 brings HLS stations into stage 3 of version 1. They don't carry ICY titles, which the title reader above relies on. They carry the song, if at all, as timed ID3 tags inside the segments, as text on each segment's #EXTINF line, or only through the broadcaster's own web address. So when the now-playing work comes, the title reader needs an HLS mode: poll the station's playlist and read the ID3 tags at the start of new segments, or use a station JSON address. That adds perhaps a day to the Phase 2 work (HLS investigation, docs/hls-investigation.md). Sonos still needs the upstream DLNA change listed above.
