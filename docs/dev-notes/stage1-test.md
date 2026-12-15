# Internet Radio 0.4.4.0: stage 1 test

Stage 1 of the version 1 build (D15 in the MVP spec) adds the station list: a settings page where the admin adds, edits, reorders, hides and removes stations, and a channel that serves them with item IDs that stay the same through edits. Groups, the All stations folder, the Latest row, images, the daily stream refresh and the HLS flag come in stages 2 and 3. Checking a station's stream when it is saved came forward into stage 1 in 0.4.4.0 (D17).

The ready-made `InternetRadio_0.4.4.0.zip` holds the DLL, a meta.json and thumb.png, the picture on the plugin's card in Dashboard > Plugins. The DLL's SHA-256 is `968257f4ea7e062598b0220385bb3ce5969f93761096053d3e052d3ee5264dbf`. 0.4.1.0 and 0.4.2.0 fix stations set to Play through server failing in the web and Android apps; 0.4.3.0 adds the card picture; 0.4.4.0 checks each station's stream when it is saved, so the Sonos gets AAC and MP3 stations as they are instead of converted to FLAC (see Ira's tests below). To build it yourself: `tools/package.sh <output-folder>` (needs the .NET 10 SDK).

## What happens to the test stations

On first start, 0.4.x reads the station list that 0.3.0.0 saved and moves the four stations into the new list. Each keeps its name, address and format, and the old "via server" stations get Play through server ticked. They get new item IDs, so favourites and play counts on these four test stations start fresh, and Refresh Channels swaps the old items for the new ones. On a server that never had the plugin, the list starts empty.

## Install

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.4.3.0 /var/lib/jellyfin/plugins/InternetRadio_0.4.2.0 /var/lib/jellyfin/plugins/InternetRadio_0.4.1.0 /var/lib/jellyfin/plugins/InternetRadio_0.4.0.0 /var/lib/jellyfin/plugins/InternetRadio_0.3.0.0
sudo rm -f /var/lib/jellyfin/plugins/Jellyfin.Plugin.InternetRadio.dll /var/lib/jellyfin/plugins/meta.json
sudo unzip InternetRadio_0.4.4.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.4.4.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.4.4.0
sudo systemctl start jellyfin
```

The zip has no folder inside it, so the unzip line names the plugin's own folder. The install steps for 0.4.0.0 to 0.4.2.0 left that out and would have put the DLL and meta.json loose in the plugins folder; the rm -f line clears those if they're there.

Then check that **Dashboard > Plugins** shows Internet Radio 0.4.4.0 as Active with the radio picture on its card, and run **Refresh Channels** once in **Dashboard > Scheduled Tasks**. Going from any 0.4 build to 0.4.4.0 keeps your station list and item IDs.

Stations saved before 0.4.4.0 haven't had their stream checked; each shows "Stream not checked yet" in the list. Open any station in the settings page and press **Save** without changing anything: that save checks every unchecked station, which takes up to 10 seconds.

## Things to try in the settings page

Open **Dashboard > Plugins**, then Internet Radio's settings. You should see the four stations.

1. **Add** a station: a name and a stream address are required. Leave Stream format on Auto when the address ends in .mp3, .aac, .ogg or .opus; otherwise pick the format. Save, then open Internet Radio in the Android app: the new station is there.
2. **Edit** a station's name or description and save. In the app it shows the new name, and a favourite you set on it stays.
3. **Move** a station up or down. The channel lists stations in this order.
4. **Hide** a station by unticking Show in channel. It leaves the channel but stays in the list as Hidden.
5. **Play through server**: play KEXP, Groove Salad and any station with Play through server ticked on the phone itself. Sound may take about 10 seconds to start while the server reads the start of the stream. Then cast them to the Sonos: they should play there as before. The server converts them to FLAC, the only conversion the Sonos settings offer.
6. **Homepage**: fill in a homepage address. The station's page in the app shows a Homepage link.
7. **Remove** a station. It leaves the channel after the save.
8. **Stream check**: after a save, each station's row has a line such as "Stream checked: AAC, 48 kHz, 192 kbps, stereo." A station that couldn't be checked says why. Cast FIP to the Sonos: the Sonos app should no longer show an address ending in stream.flac, because the server now passes FIP on as it is.

Then cast each of the four test stations to one Sonos S1 zone, as in the 0.3.0.0 test, to check that nothing changed there.

## What to send back

Anything that didn't work, looked wrong or read oddly in the settings page, and the server log if something failed:

```bash
sudo journalctl -u jellyfin --since "30 min ago" \
  | grep -iE "internet radio|internetradio|dlna|\[ERR\]|\[WRN\]" > radio-stage1-log.txt
```

## Ira's test of 0.4.0.0 (2026-12-12)

On Ira's server, adding a station (WBUR) in the settings page worked, and it played in the Android app. Every station with Play through server on (KEXP, Groove Salad, and WBUR once it was ticked) failed in the Android app with "Playback failed due to a fatal player error", and played once the box was unticked. All of them played when cast to the Sonos.

Cause: the Android app runs the web client, which asks the server for HLS first when a station can't be played straight from the station. For a stream with no end, Jellyfin 12.4 answers with an HLS playlist that points at `Audio/{id}/live.m3u8`, and that address only exists for video, so the player gets a 404. The DLNA plugin asks for a plain MP3 stream instead, which is why the Sonos was fine. 0.4.1.0 removed HLS from the app's playback info request for station items.

## Ira's test of 0.4.1.0 (2026-12-12)

The plugin showed as 0.4.1.0, but through-server stations still failed in the Android app with the same error; direct stations played.

Cause: for audio, the web client doesn't use the playback info request at all. It starts audio with one request, `Audio/{id}/universal`, which carries its own ask for HLS (`TranscodingProtocol=hls`). 0.4.1.0 didn't touch that request, and the build computer's check had copied the wrong one. 0.4.2.0 also changes that request for station items, so the server answers it with a plain AAC stream instead of the HLS playlist. The check now sends the same request the app sends, read from the web client's own code: on 0.4.1.0 it got the HLS playlist that fails, and on 0.4.2.0 it gets audio.

If a station through the server still fails in the app on 0.4.2.0, send the server log lines from the try:

```bash
sudo journalctl -u jellyfin --since "10 min ago" \
  | grep -iE "universal|PlaybackInfo|m3u8|transcod|ffmpeg|\[ERR\]|\[WRN\]" > radio-android-log.txt
ls -t /var/log/jellyfin/FFmpeg.Transcode-* | head -2
```

## Ira's test of 0.4.2.0 (2026-12-12)

Every station played in the Android app and on the Sonos S1, with Play through server on and off, including a new station Ira added (Vermont Public, MP3). Three other things showed up:

1. **Disconnecting the Sonos in the app leaves it playing**, and playback doesn't move back to the phone. The web client, which the app runs, offers to end a remote session only when the device reports an end-session command, and the DLNA plugin can't report one because the server has no such command; so Disconnect only hands control back to the phone. It's the same for any music cast over DLNA, so this plugin can't change it; press Stop before disconnecting. A fix would be mainly in the web client; see [dlna-issues.md](../dlna-issues.md).
2. **The plugin's card in Dashboard > Plugins showed a puzzle piece.** Jellyfin shows the picture that meta.json names in `imagePath`, and the zip had none. 0.4.3.0 ships the channel picture as thumb.png and names it there; on the build computer the server now reports an image for the plugin and serves the PNG.
3. **The plugin's page says "An error occurred while getting the plugin details from the repository."** The web client looks every plugin up in the plugin repositories added under Dashboard > Plugins > Repositories and shows this note when it can't find it. That's expected for a plugin installed by hand, and the plugin works the same. It would go away only if the plugin were published in a repository, which the MVP spec leaves out of version 1.

## Ira's test of 0.4.4.0 (2026-12-12)

- After one save in the settings page, FIP and all the other stations showed "Stream checked".
- Cast to the Sonos S1, FIP now shows as "stream.aac?DeviceProfileId=…" in the Sonos app instead of "stream.flac?…", so the server passes FIP on as AAC without converting it.
- The Sonos still shows the address rather than the station name; that is item 2 in dlna-issues.md.

## Checks run on the build computer (Jellyfin 12.4, 2026-12-11 and 12)

- Stream check (0.4.4.0), with local test streams: MP3 44.1 kHz 128 kbps, AAC 44.1 kHz 128 kbps, AAC 48 kHz 192 kbps, MP3 22.05 kHz mono 48 kbps, Ogg Vorbis and Ogg Opus were each read correctly; a web page, a closed port and a station set to AAC that sends MP3 were each reported, and the last one's values weren't used. Values sent by the page were ignored, and a second save didn't check working stations again. With the Sonos settings (`Profiles/Xml/Sonos.xml`), the checked AAC and MP3 stations that pass straight through now direct play; stations through the server still go to FLAC. The real stations (FIP, SomaFM, KEXP) can't be reached from the build computer, so their checks fail here; on Ira's server they should read. `stationapi_test.py` and `settingspage_test.js` gained checks for the stream check; both pass on 0.4.4.0.

- `tools/stationapi_test.py`: refused entries (file, rtsp and data addresses, a missing name, an unknown or unguessable format, a javascript logo, a user agent with line breaks), the conflict when the list changed since the page loaded, add, edit with the same item ID, reorder, hide and show, homepage link, playback info direct and through server, remove, and (added for 0.4.1.0) playback info asked for the way the web client asks, with HLS first: a station through the server now comes back as a plain HTTP stream, and the server streams audio from it. Added for 0.4.2.0: the `Audio/{id}/universal` request exactly as the web client builds it, with HLS asked for: a direct station is redirected to the station, and a station through the server comes back as an AAC audio stream, with sound after about 10 to 13 seconds on the test server. All passed on 0.4.2.0 (0.4.3.0 changes no code). On 0.4.0.0 and 0.4.1.0 the universal request came back as the HLS playlist that fails.
- `tools/settingspage_test.js`: the settings page script in jsdom against the server, 20 checks from listing to remove. All passed. The page wasn't tried in a real browser.
- Admin only: no sign-in gets 401, a non-admin user gets 403.
- Carry-over: a hand-written 0.3.0.0 list moved over with new IDs, formats kept and via server turned into Play through server.
- DLNA (`tools/dlnatest.sh`): a local MP3 station streamed direct at once; a local AAC station set to Play through server streamed as MP3 converted by the server, with sound after 11 seconds. (Corrected Dec 12: that check used the default profile. With the Sonos profile every station is converted to FLAC, which matches what Ira saw; see dlna-issues.md.) 0.4.1.0 and 0.4.2.0 don't change DLNA; the same check gave the same result. The real stations can't be reached from the build computer.
