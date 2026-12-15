# HLS radio stations: investigation

Status: investigation, 2026-12-12, for Ira's question "what would we need to change to support HLS streams?". Decision (Ira, 2026-12-12): HLS moves into stage 3 of version 1, instead of maybe version 2 (D3 in the MVP requirements). The spec changes proposed at the end go to the specs with that decision.

## Short answer

Jellyfin 12.4 can already play an HLS radio station, as long as the server always converts it. Its ffmpeg reads the HLS playlist and segments and sends the Android and web apps a plain AAC stream and the Sonos a FLAC stream. That worked on the test server for all three common segment formats. The plugin needs a modest change, about one to two days of work: recognise HLS, store it as its own stream format, and build the station's stream so that Jellyfin never tries to pass it through or "remux" it. Passing HLS audio to Sonos unconverted isn't possible today without a change in Jellyfin or the DLNA plugin, or a relay inside our plugin. Since Sonos then gets lossless FLAC made from the same audio, I don't think that's worth doing for its own sake.

## How it was tested

All tests ran on a Jellyfin 12.4 server built from source, with the DLNA plugin 14 (also built from source) and Internet Radio 0.5.0.0, on the build computer. Real HLS stations can't be reached from there, so ffmpeg made four live HLS test streams on the same computer:

| Test stream | Segments | Audio |
|---|---|---|
| TS | MPEG-TS, behind a master playlist | AAC-LC 128 kbps, 48 kHz |
| fMP4 | fragmented MP4 (CMAF style) | AAC-LC 96 kbps, 48 kHz |
| Packed | packed audio (.aac files) | AAC-LC 64 kbps, 44.1 kHz |
| Two bitrates | MPEG-TS, master playlist with 64 and 160 kbps variants | AAC-LC |

"The app" below means the request the web client makes to start audio (GET Audio/{id}/universal), which is also what the Android app sends. "Sonos" means the stream address the DLNA plugin hands a Sonos when you cast to it, using a copy of the plugin's Sonos profile (FLAC is its only conversion). Not tested: a real phone, a real Sonos, hours-long playback, and real stations on the internet.

The test streams can be made again with commands like this one (one per folder), served by any web server:

```
ffmpeg -re -f lavfi -i "sine=f=440:b=4:r=48000" -c:a aac -b:a 128k -ac 2 -f hls -hls_time 6 \
  -hls_list_size 6 -hls_flags delete_segments -master_pl_name master.m3u8 live.m3u8
```

## What happens today, in 0.5.0.0

An admin can type an HLS address by hand. The settings page asks for the stream format because the address doesn't show one; picking AAC lets the station save. The stream check then reports "The address leads to a playlist or a web page", but the station still goes into the channel. (Radio Browser search results marked HLS can't be added.)

| | Play through server on | Play through server off |
|---|---|---|
| The app | Plays: Jellyfin's ffmpeg reads the HLS stream and sends AAC; first sound after about 1.3 s on the test server | The app is sent straight to the station's playlist. The web client then plays it with its built-in HLS player (hls.js), which only works if the station allows web pages from other sites to read it (CORS headers) and, if your Jellyfin is opened over https, the station is https too. Not tested here. |
| Sonos | Plays as FLAC converted by the server | Plays as FLAC too, because the failed stream check leaves the sample rate unknown and the Sonos profile then converts. All three segment formats worked; one ran 75 seconds, past the end of the playlist's window, without a break. |

So you could try a real HLS station at home with 0.5.0.0 today: add it by hand, choose AAC, and turn on Play through server.

## What the plugin needs to change

Tried with a local, uncommitted test build that adds an HLS stream format:

| How the station's stream is described to Jellyfin | The app | Sonos |
|---|---|---|
| Container "hls", the rest as for other stations (pass-through allowed) | AAC, works | Breaks. Jellyfin offers Sonos a "remux" instead of a conversion: the DLNA address passes the playlist text through as if it were audio, and Jellyfin's own playback info gives an MPEG-TS stream holding MP3, which Sonos S1 can't play. |
| Container "hls", pass-through allowed, output container set to AAC | AAC, works | Still breaks through the DLNA plugin: its address is marked as a straight pass-through, so Sonos again gets the playlist text. |
| **Container "hls", pass-through and remux both turned off (SupportsDirectPlay and SupportsDirectStream false)** | **AAC, works (first sound after 1.2 s for TS, about 6 s for fMP4 and packed audio)** | **FLAC, works for all three segment formats** |

The last row is the one to build. The changes:

1. **A new stream format, HLS.** The settings page offers it, and the address guess picks it for addresses ending in .m3u8. Stored stations need no change; the architecture spec already plans this.
2. **The stream check recognises HLS** instead of reporting "a playlist or a web page": a playlist with #EXT-X tags is HLS. For a master playlist it reads the variants and their codecs (the CODECS attribute) and keeps the address of the highest-bitrate audio variant. This matters: in the two-bitrate test, Jellyfin's ffmpeg played the first variant listed, the 64 kbps one, not the best. The check refuses HLS that isn't AAC or MP3 audio, or that is DRM-protected.
3. **The station's stream** gets container "hls", SupportsDirectPlay and SupportsDirectStream false, and SupportsTranscoding true, so every player gets it converted by the server. The existing playback filter already keeps the app's request on plain HTTP AAC; it works for HLS stations unchanged.
4. **Radio Browser search** lets HLS results be added, with the format set to HLS.
5. **Tests** with local HLS streams like the ones above, in the station API checks and the DLNA check.

Cost on the server: one ffmpeg per listener, as for any Play through server station. Measured on the build computer (one 2.3 GHz core, a test tone, so music may differ a little): converting to AAC for the app takes about 7% of a core, and to FLAC for Sonos under 1%. FLAC to a Sonos is roughly 0.7 to 1 Mbps on the home network.

Things to know about HLS radio that this approach handles or doesn't:

- **Delay behind live.** HLS players, ffmpeg included, start about three segments back from the newest one, so a station is typically 20 to 30 seconds behind its broadcast. That's normal for HLS.
- **Segment formats.** MPEG-TS, fMP4 and packed audio all played. HE-AAC, common on HLS radio, is decoded by ffmpeg like AAC-LC; not tested here.
- **Encryption.** Plain AES-128 encrypted segments should play, because ffmpeg fetches the key itself; DRM-protected streams can't.
- **Addresses that expire.** Some HLS stations hand out playlist addresses with a signed token that stops working after a while. Radio Browser's resolved address can carry such a token. For HLS stations the plugin should keep the station's own address and resolve it at play time (the stage 3 resolver), rather than storing the resolved one.
- **Long playback.** The 75-second test passed; hours-long playback and recovering from a dropped segment weren't tested. If ffmpeg gives up, the stream ends and the player stops, as with other converted stations.

## What would need Jellyfin or the DLNA plugin to change

Only needed for passing HLS audio through unconverted, which Option A below doesn't need:

- **Jellyfin server: audio "remux" never asks for a copy.** Jellyfin 12.4 decides that an AAC stream in an unsupported container can be remuxed, but the stream address it builds doesn't ask ffmpeg to copy the audio, so the server re-encodes it (and, for the Sonos profile, into MPEG-TS). Asking for it by hand (AudioCodec=copy on Audio/{id}/stream.aac) does work: Jellyfin runs a remux and the original AAC comes through. A fix would add that to the addresses it builds when audio is remuxed.
- **DLNA plugin: remuxed audio is marked as a pass-through.** The address it gives a renderer for a remux is marked Static=true, so the server sends the source file as it is, which for HLS is the playlist text. A fix would mark a remux as not static and ask for a copy.
- **Sonos itself** plays HLS (AAC in TS or MP4) only for Sonos music services, according to Sonos's developer documentation; nothing suggests an S1 takes an HLS address over DLNA, and the plugin's Sonos profile doesn't offer it.
- The known gap that Jellyfin can't serve its own HLS output for live audio (Audio/{id}/live.m3u8) doesn't matter here, because the playback filter keeps the app on plain HTTP.

## Now-playing titles (D16)

HLS stations don't use ICY titles, which the now-playing plan's title reader (Option A in now-playing-investigation.md) relies on. They carry the song, if at all, as timed ID3 tags inside the segments (packed audio puts them at the start of each segment; MPEG-TS has them as a separate data stream), sometimes as text on each segment's #EXTINF line, or only through the broadcaster's own web API. For HLS stations the title reader would need an HLS mode: poll the station's playlist and read the ID3 tags from the start of new segments, or use a station JSON address. That's perhaps one more day on top of the reader. Jellyfin's ffmpeg conversion drops these tags, like it drops ICY titles, so Sonos still can't show titles without the upstream DLNA work already listed for D16.

## How common HLS-only stations are

Not measured: the Radio Browser servers can't be reached from the build computer. Radio Browser marks each station with an hls flag, and our search already reads it. To count at home (downloads the whole catalogue, tens of megabytes):

```
curl -s 'https://de1.api.radio-browser.info/json/stations?hidebroken=true' | python3 -c "import sys,json; s=json.load(sys.stdin); print(sum(x.get('hls')==1 for x in s), 'HLS of', len(s), 'working stations')"
```

The flag doesn't say whether a station also has a plain stream; many broadcasters offer both.

## Options

| Option | What it takes | Result | Rough effort |
|---|---|---|---|
| A. Server converts every HLS station | The five plugin changes above | App gets AAC, Sonos gets FLAC; one ffmpeg per listener | 1 to 2 days, plus a test build |
| A+. Also let the app play HLS straight from the station | A, plus letting Play through server be turned off for HLS stations, so the app's own HLS player is used | Saves server work, but only for stations that allow it (CORS, https); Sonos still gets FLAC | Half a day more, and a test on a real phone per station |
| B. Plugin relay | The plugin runs its own ffmpeg that copies the HLS audio into a plain AAC stream, and offers that to Jellyfin as the station's address | Sonos gets the station's own AAC unconverted; the relay is also a natural place to read HLS song titles for D16 | 3 to 5 days: process handling, sharing one relay among listeners, keeping it reachable only from the server |
| C. Upstream fixes | The Jellyfin server and DLNA plugin changes above, proposed to their maintainers | Pass-through without a relay, for every remote stream that needs remuxing | Weeks, and depends on the maintainers |

## Recommendation

Option A when HLS comes in. It works with Jellyfin 12.4 and DLNA plugin 14 as they are, it's small, and it fits the plan already in the architecture spec, with one correction: remux has to be off as well as direct play. Ira chose on 2026-12-12 to build it in stage 3, alongside the HLS flag. Keep B for later, mainly if HLS song titles (D16) become important; skip A+ unless server load turns out to matter, and treat C as optional.

## Proposed spec changes (not made)

- Architecture spec, "HLS stations (version 2, D3)": the source also needs SupportsDirectStream false, otherwise Jellyfin offers Sonos a remux that breaks (the playlist text, or MP3 in MPEG-TS). The stream check picks the highest-bitrate variant of a master playlist and stores that address in the check results, while the station keeps its own address.
- MVP requirements, RS-2 and D3: record that Jellyfin 12.4 plays HLS when the server converts it, tested with MPEG-TS, fMP4 and packed audio segments, and that the cost is one conversion per listener.
- Now-playing investigation: HLS stations need the title reader's HLS mode (timed ID3) or a station JSON address.
