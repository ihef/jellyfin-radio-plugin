# Internet Radio prototype 0.3.0.0: Sonos test

A bare-bones build of the Internet Radio channel plugin for Jellyfin 12 (12.1 or later, tested on 12.4), made on 2026-12-11 to check one thing before the full build: does a station from a channel plugin play on a Sonos S1 zone through the DLNA plugin's Play On?

Ira's test of 0.2.0.0 on December 11 answered yes: on Jellyfin 12.4 with the DLNA plugin 14.0.0.0, the plugin loaded and all four stations cast to the Sonos. Version 0.3.0.0 makes the four stations four different stations, so each one sounds different on the speaker, and keeps the mix: two AAC and two MP3, two passed on as they are and two converted by the server.

Earlier versions: 0.1.0.0 was built for Jellyfin 10.11. On 12.4 it still loads and lists its stations, but none of them plays, because Jellyfin 12 drops the stream it saved for each station. 0.2.0.0 fixed that for Jellyfin 12 with four FIP stations.

## Getting the plugin

Build it from this repository with the .NET 10 SDK:

```bash
dotnet build -c Release
```

The DLL is at `Jellyfin.Plugin.InternetRadio/bin/Release/net10.0/Jellyfin.Plugin.InternetRadio.dll`. Put it in a folder named `InternetRadio_0.3.0.0` (a `meta.json` is optional; Jellyfin writes one on first start). A ready-made `InternetRadio_0.3.0.0.zip` of build 0.3.0.0 was also handed over with this guide; it holds that folder with the DLL and a meta.json. The DLL's SHA-256 is `4b14f49c7fdc1095666a2709820046622f2e890c29d76f1cc9bf58d783c6cc97`.

The `tools/` folder holds the helpers used for the smoke test (a fake endless radio stream and a DLNA browse script).

## The four stations

The channel is called **Internet Radio** and holds four different stations:

| Station | Stream | How the server sends it to Sonos | Sounds like |
| --- | --- | --- | --- |
| FIP (AAC) | Radio France AAC, about 192 kbps | Passed on as it is | French eclectic music, French announcers |
| SomaFM Secret Agent (MP3) | SomaFM MP3, 128 kbps | Passed on as it is | Spy-film lounge music |
| KEXP (AAC, via server) | KEXP AAC-LC, 160 kbps | Converted by the server's ffmpeg | Seattle station, DJs talking between songs |
| SomaFM Groove Salad (MP3, via server) | SomaFM MP3, 128 kbps | Converted by the server's ffmpeg | Ambient and downtempo electronica |

FIP (AAC) is the same station as in 0.1.0.0 and 0.2.0.0, so it keeps its item and any favourite.

Stream addresses, as each station publishes them (KEXP on its streaming page, SomaFM on each channel's direct stream links page, checked on 2026-12-11). The build computer can't connect to radio servers, so the streams themselves were not played from here. SomaFM says its direct server addresses can change; if one stops working, its channel page has the current one.
- FIP: `https://icecast.radiofrance.fr/fip-hifi.aac`
- SomaFM Secret Agent: `https://ice5.somafm.com/secretagent-128-mp3`
- KEXP: `https://kexp.streamguys1.com/kexp160.aac`
- SomaFM Groove Salad: `https://ice5.somafm.com/groovesalad-128-mp3`

On a Jellyfin installed from the Ubuntu package, the station list lives in `/var/lib/jellyfin/plugins/configurations/Jellyfin.Plugin.InternetRadio.xml`. Jellyfin saves it the first time the plugin loads, so 0.1.0.0 or 0.2.0.0 will already have saved the four FIP stations there. When 0.3.0.0 starts and finds that FIP list unchanged, it replaces it with the four stations above; a list you have edited is left alone. You can change a `StreamUrl`, or set `ConvertOnServer` to true or false, then restart Jellyfin.

## Install on your Jellyfin server

These steps are for a Jellyfin 12 server installed from the Ubuntu package, where plugins live in `/var/lib/jellyfin/plugins`. This is the way 0.1.0.0 and 0.2.0.0 were tried on December 11.

1. Stop Jellyfin and take out the older version. Use the name of the folder it is in, if it differs:

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.2.0.0
```

2. Unpack 0.3.0.0 into the plugins folder and give it to the jellyfin user:

```bash
sudo unzip InternetRadio_0.3.0.0.zip -d /var/lib/jellyfin/plugins/
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.3.0.0
sudo systemctl start jellyfin
```

You should now have `/var/lib/jellyfin/plugins/InternetRadio_0.3.0.0/` with the DLL and meta.json in it.

3. In **Dashboard > Plugins**, check that Internet Radio 0.3.0.0 shows as Active, and that **DLNA** shows as Active at version 12 or later (14 is the current one for Jellyfin 12.1 and later). If DLNA shows an older version or "Not supported", install DLNA from **Dashboard > Plugins > Catalog** and restart Jellyfin. In the DLNA plugin's settings, make sure **Enable Play To** is on.

4. In **Dashboard > Scheduled Tasks**, run **Refresh Channels** once. The three FIP stations that are gone disappear, and the three new stations appear. FIP (AAC) keeps its item.

## Test

1. In the Jellyfin Android app, open **Internet Radio** (Home, My Media). You should see the four stations.
2. Play each station on the phone itself first. If one doesn't play there, its stream address has changed, and the plugin isn't at fault.
3. Tap the cast (Play On) icon and pick **one Sonos S1 zone**. Then play the stations in this order, giving each 30 seconds:
   1. FIP (AAC)
   2. SomaFM Secret Agent (MP3)
   3. KEXP (AAC, via server)
   4. SomaFM Groove Salad (MP3, via server)
4. For each one, note: did it play, was it the station you picked (see Sounds like), how long before sound started, and did it keep playing.

## What to send back

The results from step 4, and the server log from the test window:

```bash
sudo journalctl -u jellyfin --since "30 min ago" \
  | grep -iE "dlna|playto|sonos|internet radio|transcod|ffmpeg|\[ERR\]|\[WRN\]" > radio-test-log.txt
ls -t /var/log/jellyfin/FFmpeg.Transcode-* | head -2
```

Send `radio-test-log.txt` and the newest one or two `FFmpeg.Transcode-...log` files listed by the second command.

## Removing the plugin

Stop Jellyfin, delete `/var/lib/jellyfin/plugins/InternetRadio_0.3.0.0` and start Jellyfin again. Going back to 0.1.0.0 isn't useful on Jellyfin 12: its stations list but don't play there.

## Ira's Sonos test, Jellyfin 12.4 (2026-12-11)

On Ira's own Ubuntu server, on Jellyfin 12.4 with the DLNA plugin 14.0.0.0, prototype 0.2.0.0 loaded, and all four FIP stations cast to a Sonos S1 speaker through Play On: both passed on as they are and converted by the server. Because all four were FIP, the test couldn't show that each one was the station picked, which is why 0.3.0.0 has four different stations.

## Upgrade check of 0.3.0.0 on the build computer (2026-12-11)

On the same Jellyfin 12.4 test server, 0.3.0.0 dropped in over 0.2.0.0 with the four FIP stations saved: it replaced the saved list with the new four, Refresh Channels removed the three old FIP items, FIP (AAC) kept its item, and all four stations returned working playback info (the plain ones for direct play, the "via server" ones converted to MP3).

## Smoke test results on the build computer, Jellyfin 12.4 (2026-12-11)

Jellyfin 12.4 and the DLNA plugin version 14, both built from their release tags, with local fake radio streams standing in for FIP (the build computer can't reach Radio France):

- 0.1.0.0 loads on 12.4 and lists the four stations, but every playback request fails: Jellyfin 12 drops each station's saved stream, so the station has nothing to play.
- 0.2.0.0 dropped in over 0.1.0.0: the stations keep their item IDs, each now has one stream, and playback requests succeed.
- App and web path: the plain stations stream straight away (first byte under 0.1 s); the "via server" stations are converted to MP3 and start after about 8 seconds.
- DLNA as Sonos: the plain AAC and MP3 stations now start at once (first byte under 0.1 s), with audio/aac and audio/mpeg types. The "via server" stations start after about 11 seconds, as MP3. (Corrected December 12: this check used the default profile, not the Sonos one. With the Sonos profile every station is converted to FLAC, because the plugin doesn't give the sample rate and bitrate the Sonos rules need.)
- Not tested here: a real Sonos speaker, and the real FIP streams.

## Earlier smoke test, Jellyfin 10.11.11 (2026-12-11)

Jellyfin 10.11.11 built from its release tag, the DLNA plugin version 11 built from its release tag, and local fake radio streams standing in for FIP (the build computer can't reach Radio France):

- Plugin loads; the Internet Radio channel lists the stations, with the channel and station images.
- Item IDs stay the same across restarts and after the stream address is changed. A changed address takes effect after a restart.
- App and web path (`/Audio/{id}/stream`): live MP3 and AAC streams play through the server straight away (first byte under 0.3 s, real-time rate). Clients with a Sonos-like profile get "direct play" for both.
- DLNA browse as Sonos: all four stations show as music tracks with correct audio/aac and audio/mpeg types.
- DLNA stream, passed on as it is: no response at all from a live stream (the DLNA plugin waits for the stream to end). A finite file works, which is why this only shows with real radio.
- DLNA stream, converted on the server: works. As FLAC (what the Sonos profile asks for), sound data starts after about 5 seconds and then streams; as MP3 192k, after about 11 seconds.
- Not tested here: a real Sonos speaker, and the real FIP streams.
