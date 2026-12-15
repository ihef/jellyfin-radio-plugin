# Internet Radio 0.8.3.0: FLAC HLS, and HLS always through the server

Test build 0.8.3.0 makes the two changes Ira asked for on Dec 13, after trying 0.8.2.0 (where Groove Salad's 320k AAC HLS stream played and cast to the Sonos, and its FLAC HLS stream was refused).

- **FLAC HLS plays (D22).** An HLS stream with FLAC audio, such as SomaFM Groove Salad's `.../FLAC/program.m3u8`, can now be tested, saved and added from the Radio Browser search. The server converts it like any HLS station: the Android and web apps get AAC, and the Sonos gets FLAC. When an HLS address lists AAC or MP3 beside FLAC, the plugin plays the AAC or MP3, which is lighter for the server; FLAC is used when it's the only audio. A FLAC HLS stream is about 1.1 Mb/s, so the server pulls that much from the station for each listener.
- **Play through server for HLS (D23).** HLS always plays through the server, so in the station form the Play through server box is ticked and greyed out whenever the station is HLS (picked as HLS, an address ending in `.m3u8`, or a saved station whose check found HLS), with a line saying why. Saving an HLS station saves it ticked. Switching the form away from HLS gives the box back as it was. The station list shows "Through server" on every HLS station.
- **The codec inside HLS is shown.** The Test result and the Stream checked line now name the audio inside an HLS stream, for example "Test worked: HLS (FLAC)." or "Stream checked: HLS (AAC), 44.1 kHz, 140 kbps, stereo."
- Opus, AC-3 and other audio the plugin can't convert are still refused, now with "This HLS stream isn't AAC, MP3 or FLAC audio".

## Install 0.8.3.0

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.8.1.0 /var/lib/jellyfin/plugins/InternetRadio_0.8.2.0
sudo unzip InternetRadio_0.8.3.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.8.3.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.8.3.0
sudo systemctl start jellyfin
```

The DLL's SHA-256 is `69756deac32845ed7e64fcb0d9865fc1e755eca844bc06885103fecdabc270d0`. After installing, reload the settings page in the browser (Ctrl+Shift+R) so it picks up the new page.

## Things to try in 0.8.3.0

1. Search Radio Browser for "groove salad" and press **Add** on the FLAC HLS entry, or add `https://hls.somafm.com/hls/groovesalad/FLAC/program.m3u8` by hand. Play through server shows ticked and greyed out.
2. Press **Test**. It should say "Test worked: HLS (FLAC)."
3. Save it, play it on the phone, then cast it to the Sonos. The phone gets AAC from the server and the Sonos gets FLAC.
4. Press **Edit** on the 320k AAC HLS station you added in 0.8.2.0. The box is ticked and greyed out there too, and its Stream checked line says HLS (AAC).
5. On a station that isn't HLS, tick Play through server, set Stream format to HLS, then back to Auto. The box goes back to ticked and can be changed again.

## Checks run for 0.8.3.0

On the local Jellyfin 12.4 test server, `tools/stage3_test.py` passes all checks. The FLAC-in-fMP4 HLS stream and a FLAC-only multi-variant playlist now pass Test. A new playlist listing FLAC and AAC picks the AAC. Test names the HLS codec (AAC, MP3 or FLAC). A saved FLAC HLS station keeps codec FLAC, reaches the app as AAC and a Sonos-like profile as FLAC. Opus HLS is still refused.

`tools/stage3page_test.js` passes, with new checks for the greyed-out box, its return to the earlier setting and the HLS (AAC) and HLS (FLAC) wording. `tools/catalogue_test.py` now accepts an HLS result listed as FLAC; its one stream-address check that depends on the stand-in's setup fails as before. `tools/logopreview_test.js` and `tools/stationfilespage_test.js` still pass.

SomaFM can't be reached from the build computer, so FLAC HLS was checked against a stand-in stream laid out like SomaFM's (FLAC in fMP4 with CODECS `fLaC`). The first real try is on Ira's server. How the greyed-out box looks was not checked in a real browser.

## Earlier build: Internet Radio 0.8.2.0: logo preview in the station form

Test build 0.8.2.0 adds what Ira asked for on Dec 13: the station form (Add station and Edit station on the settings page) shows the picture the station will have, under the logo address (IM-5). It also holds the 0.8.1.0 fix for SomaFM Groove Salad's HLS streams, below, which Ira hasn't tried yet.

- **With a logo address:** the logo appears half a second after you stop typing, with its size, for example "The station's logo. 300 × 300 pixels." A logo under 100 pixels gets a note that it may look blurry in the apps.
- **With no logo address:** the plugin's radio picture, the one the apps show for a station without a logo, with a line saying so.
- **An address that doesn't load as a picture:** the radio picture, faded, and "This address didn't load as a picture. Check it, or leave it empty to use the plugin's radio picture."
- **Radio Browser:** pressing Add on a result opens the form with the result's logo already showing.

The preview is only shown; nothing about it is saved. Your browser loads the logo straight from the station's site, as the station list and the Radio Browser results already do.

### Install 0.8.2.0

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.8.0.0 /var/lib/jellyfin/plugins/InternetRadio_0.8.1.0
sudo unzip InternetRadio_0.8.2.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.8.2.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.8.2.0
sudo systemctl start jellyfin
```

The DLL's SHA-256 is `00f4e6bb1e88bbc5db5de687e05f1f8a1563c545020c613f96c628e6242e1469`. After installing, reload the settings page in the browser (Ctrl+Shift+R) so it picks up the new page.

### Things to try in 0.8.2.0

1. Press **Edit** on a station that has a logo. Its logo shows under Logo address.
2. Press **Add station**. The radio picture shows. Paste a logo address and wait a moment: the logo replaces it.
3. Change the address to something that isn't a picture, such as a station's homepage. The faded radio picture and the line saying it didn't load appear.
4. Search Radio Browser and press **Add** on a result. Its logo shows in the form.
5. Then try the 0.8.1.0 items below (Groove Salad HLS).

### Checks run for 0.8.2.0

On the local Jellyfin 12.4 test server: the new `tools/logopreview_test.js` passes all 12 checks (the radio picture endpoint, its sign-in, the preview for no logo, a logo, one that doesn't load, an address that isn't http, typing fast, and editing a saved station). `tools/stage3page_test.js` and `tools/stationfilespage_test.js` still pass. jsdom doesn't draw pictures, so the test stands in a loader that reads the picture's size from the file; how it looks was not checked in a real browser.

## Earlier build: Internet Radio 0.8.1.0: fix for SomaFM Groove Salad HLS

Test build 0.8.1.0 fixes two things Ira found in 0.8.0.0 on Dec 13, when SomaFM Groove Salad's HLS streams were refused.

- **Radio Browser search.** Radio Browser lists Groove Salad's AAC HLS streams with the codec "MP4", the container rather than the audio. 0.8.0.0 treated any HLS codec other than AAC or MP3 as one it can't play, so these showed as unsupported and couldn't be added. From 0.8.1.0 an HLS result is refused in the search only when its codec names audio the plugin can't play (FLAC, Opus, Vorbis, AC-3, ALAC, DTS). For anything else, MP4 included, the check on save reads the stream and decides.
- **The check on save and the Test button.** The HLS check now treats a CODECS value it doesn't know as "not said" and reads the stream to find out, instead of refusing it, and it recognises an fMP4 segment that starts with a box other than the usual ones (such as a now-playing message). FLAC, Opus and the other codecs above are still refused.

SomaFM's HLS test page, hls.somafm.com, lists eight Groove Salad HLS streams, all fMP4. Six are AAC (320k, 128k, 64k HE-AAC, the 320k surround and two unprocessed ones) and should now pass Test and save. The two FLAC ones (`.../FLAC/program.m3u8`) were refused in this build; from 0.8.3.0 they play too (Ira, Dec 13).

The SomaFM and Radio Browser servers can't be reached from the build computer, so the fix was checked against stand-in streams laid out the same way (fMP4 AAC behind a multi-variant playlist with CODECS `mp4a.40.2`, and FLAC in fMP4) and a stand-in catalogue result with codec MP4. The first real try is on Ira's server.

### Install 0.8.1.0

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.8.0.0
sudo unzip InternetRadio_0.8.1.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.8.1.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.8.1.0
sudo systemctl start jellyfin
```

The DLL's SHA-256 is `05333e646a315021b6ec79cec62c4f61ea023bd26ec430f019f151ff1568d307`. Everything else in 0.8.0.0, below, is unchanged.

### Things to try in 0.8.1.0

1. Search Radio Browser for "groove salad". The HLS entries listed as MP4 can now be added; a FLAC one still says why it can't.
2. Add `https://hls.somafm.com/hls/groovesalad/128k/program.m3u8` by hand and press **Test**. It should work. The FLAC address failed in this build with "This HLS stream isn't AAC or MP3 audio"; 0.8.3.0 accepts it.
3. Save and play it on the phone and cast it to the Sonos.

### Checks run for 0.8.1.0

On the local Jellyfin 12.4 test server: `tools/stage3_test.py` passes all checks, with five new Test cases (fMP4 AAC behind a multi-variant playlist, fMP4 with a free box first, CODECS written as "aac", FLAC in fMP4 and a FLAC-only multi-variant playlist). `tools/catalogue_test.py` passes its two new checks (an HLS result with codec MP4 can be added, one with FLAC can't); its one stream-address check that depends on the stand-in's setup fails as before.

## Earlier build: Internet Radio 0.8.0.0: stage 3 test, part 2 (HLS, playlists and daily checks)

Test build 0.8.0.0 is the second part of stage 3 of version 1. It adds HLS (D19), playlist addresses and the stream checks (RS-1 to RS-6 and RF-1 to RF-6 in the MVP spec). Station and folder images were already in place from stages 1 and 2.

- **HLS stations.** An address ending in `.m3u8` (or a check that finds an HLS playlist) plays as an HLS station. The server always converts it: the Android and web apps get AAC, and the Sonos gets FLAC, as for other through-server stations. The check picks the variant with the highest bitrate that has AAC or MP3 audio. HLS with DRM, or with no AAC or MP3 audio, is refused on save with a message saying why.
- **Playlist addresses.** A station's stream address can be a `.pls`, `.m3u`, `.asx` or `.xspf` playlist. The check follows it (up to 3 playlists deep) to the stream it lists, and the station plays that stream. The row and the form say which host it plays from.
- **Test button.** The station form has a **Test** button next to the stream address. It checks the address without saving and says what it found, for example "Test worked: AAC, 48 kHz, 128 kbps, stereo." or "Test failed: ..." with the reason.
- **Daily check.** A scheduled task, **Refresh internet radio stations** (Dashboard > Scheduled Tasks, under Internet Radio), checks every station at 4 AM, four at a time. **Check all stations now** on the settings page runs it at once and shows "Check done: X of Y stations worked."
- **Hide unavailable stations.** A station whose daily check fails three days in a row is marked Unavailable. With **Hide unavailable stations** on (the default), it is left out of the channel until a check works again; with it off, it stays in the channel and its row says it is unavailable. One failed check doesn't change how a station plays: it keeps the stream values an earlier check found.
- **Check at play time.** Pressing play on a station whose last check is more than 30 minutes old checks it again in the background. Playback doesn't wait for it.
- **Station files and Radio Browser.** Loading a station file or M3U no longer skips HLS entries and playlist addresses. Radio Browser results that are HLS are marked "HLS stream: the server converts it for every player." and can be added.

Everything from 0.7.0.0 works as before. The station list, folders, favourites and play history carry over.

The ready-made `InternetRadio_0.8.0.0.zip` holds the DLL, meta.json and thumb.png. The DLL's SHA-256 is `a10961a351a8678ec9299904f3241b8e32fa501e38019e452133de8b92ff79af`. To build it yourself: `tools/package.sh <output-folder>` (needs the .NET 10 SDK).

### Install

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.7.0.0
sudo unzip InternetRadio_0.8.0.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.8.0.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.8.0.0
sudo systemctl start jellyfin
```

Then check that **Dashboard > Plugins** shows Internet Radio 0.8.0.0 as Active.

### Things to try

1. **An HLS station:** add a station with an HLS address, for example one from a Radio Browser search marked "HLS stream". Press **Test** first, then save. Play it on the phone and cast it to the Sonos. Expect it to start a few seconds later than other stations and to run about 20 to 30 seconds behind live.
2. **A playlist address:** add a station whose address is a `.pls` or `.m3u` link (many stations list one on their "listen" page). The row should say which host it plays from. Play it on the phone and on the Sonos.
3. **Test button on a bad address:** type an address that doesn't work and press **Test**. It should say why, and nothing is saved.
4. **Check all stations now:** press it on the settings page. The rows update as checks finish, and a line says how many worked.
5. **Scheduled task:** in **Dashboard > Scheduled Tasks**, find **Refresh internet radio stations** under Internet Radio. It runs daily at 4 AM; you can change the time there.
6. **Hide unavailable stations:** this needs three failed daily checks, so it takes three days for a real station. To see it sooner, add a station with an address that doesn't work and press **Check all stations now** three times; after the third, the station leaves the channel. Turn **Hide unavailable stations** off and it comes back, marked Unavailable on the settings page.
7. **Your existing stations:** play FIP (AAC, direct), Secret Agent (MP3, direct), KEXP and Groove Salad (through the server) on the phone and the Sonos, to check nothing changed.

### What to send back

Anything that didn't work or read oddly, and the server log if something failed:

```bash
sudo journalctl -u jellyfin --since "30 min ago" \
  | grep -iE "internet radio|internetradio|\[ERR\]|\[WRN\]" > radio-stage3-log.txt
```

### Known limits in this build

- An HLS stream in fMP4 segments shows its format but no sample rate or bitrate, because the plugin reads those from the first audio frames and fMP4 keeps them elsewhere. It still plays.
- HLS plays about 20 to 30 seconds behind live, and each HLS listener uses a little of the server's processor for the conversion.
- HLS with DRM, and HLS with only other audio (for example Opus), can't be added.
- Jellyfin keeps a station's play answer for 5 minutes, so a play-time check's result shows up on the next play after that.

### What the checks on the build computer found (2026-12-13)

The build was checked on a Jellyfin 12.4 server built from source, with fake endless MP3 and AAC streams and a fake live HLS server (several variants, AAC, MP3, Opus, fMP4, packed audio, AES-128 and a DRM playlist) and fake PLS, M3U, ASX and XSPF playlists. The real radio servers can't be reached from the build computer. The DLNA plugin isn't on the test server, so a Sonos-like device profile stood in for the Sonos.

- `tools/stage3_test.py`, all passed: the Test endpoint on 19 kinds of address (best variant, fMP4, packed audio, MP3 in TS, AES-128, Opus and DRM refused, each playlist kind, an empty playlist, a web page, a playlist loop, a bad address); HLS reaching the apps as AAC (first sound in under a second, packed audio in about 8 seconds) and a Sonos-like profile as FLAC; three daily failures marking a station unavailable, hiding it and showing it again; Hide off and on; a working check resetting the count; one failure keeping the last good values; a new address clearing the count.
- `tools/stage3page_test.js`, all passed in the real page script: the Test button and its result lines, the HLS format hint, Check all stations now and its result, the Hide unavailable checkbox, and the Unavailable rows.
- The play-time check, by hand: a station with an old check was played; it played at once from the stream its playlist lists, was checked again in the background, and a second play didn't check it again.
- `tools/stationfiles_test.py` (updated: HLS and playlist entries now load), `tools/stationfilespage_test.js`, `tools/stationapi_test.py`, `tools/groups_test.py` and `tools/settingspage_test.js` still pass. `tools/searchpage_test.js` and `tools/catalogue_test.py` pass apart from one check each that needs a fake stream on a port this run didn't use.

## Earlier build: Internet Radio 0.7.0.0: stage 3 test, part 1 (station files)

Test build 0.7.0.0 is the first part of stage 3 of version 1. It holds station files (D21, SF-1 to SF-10 in the MVP spec) and the stream check that now runs in the background:

- **Load starter stations.** The settings page has a new **Station files** section. **Load starter stations** shows what the 27-station starter list (7 folders, with FIP, SomaFM Groove Salad, WBUR and WERS) would add, and adds it when you press the **Add** button under the preview, which counts the stations it adds. An empty station list shows the same button at the top.
- **Load your own file.** **Choose file** reads an Internet Radio station file (`.json`), an M3U playlist (`.m3u`, `.m3u8`) or a PLS playlist (`.pls`). A preview lists the stations it adds and changes, the new folders, any duplicates and any lines it skips, with the reason for each. Nothing changes until you press the button under the preview.
- **Add or Replace.** **Add to my stations** (the default) adds the file's stations after yours and skips any whose address is already in your list. **Replace my stations** makes your list match the file: stations with the same address keep their item, favourite and play history and take the file's settings, and the rest are removed. Before it removes any, the page asks, naming how many.
- **Export.** **Export station file** saves your list, with its folders, as `internet-radio-stations.json`; loading that file back with Replace leaves the list as it is. **Export M3U** saves an M3U playlist other players can open. **Download starter file** saves the starter list as a station file.
- **Stream checks in the background.** A new or changed station is saved at once and its stream is checked afterwards, six at a time, so loading 27 stations doesn't wait for 27 checks. While checks run, the station rows say "Checking the stream…", and the page updates itself when they finish. An address that doesn't show its format (no `.mp3` or `.aac`) now saves without picking a format when the check finds it.

Not in this build, and coming in 0.8.0.0: HLS stations (D19), playlist addresses (`.pls`, `.m3u` and the like as a station's stream address), the Test button, the daily check of every station, the check at play time, and station and folder images. Until then, loading a file skips HLS entries and playlist addresses, and says so in the preview.

Everything from 0.6.2.0 works as before. The station list, folders, favourites and play history carry over.

The ready-made `InternetRadio_0.7.0.0.zip` holds the DLL, meta.json and thumb.png. The DLL's SHA-256 is `d1f076c40a947a19c4e37e4968b0294673dc0f09f901bddbbd195499bc90bf06`. To build it yourself: `tools/package.sh <output-folder>` (needs the .NET 10 SDK).

### Install

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.6.2.0
sudo unzip InternetRadio_0.7.0.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.7.0.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.7.0.0
sudo systemctl start jellyfin
```

Then check that **Dashboard > Plugins** shows Internet Radio 0.7.0.0 as Active.

### Things to try

1. **Export first:** on the settings page, press **Export station file** and keep the file. It's your way back if a load goes wrong.
2. **Load starter stations with Add:** press **Load starter stations**. The preview should list the starter stations, the new folders, and as duplicates any starter station you already have (FIP, Groove Salad, WBUR). Press the **Add** button under the preview. The rows say "Checking the stream…" for a little while, then show each stream's format.
3. **Play some:** in the Android app, open Internet Radio. The starter folders show after your own. Play FIP (AAC, played direct) and WERS (played through the server), on the phone and cast to the Sonos.
4. **Replace with your saved file:** choose the file from step 1, pick **Replace my stations**, and press **Replace my stations** under the preview. The page asks before removing the starter stations, naming how many. After it, your list is back as it was, and your favourites still show their hearts.
5. **An M3U or PLS playlist:** if you have one from another player, load it with **Add to my stations** and look at the preview. Lines it can't use say why.
6. **Export M3U** and open it in VLC: each station should play.
7. **A station with no format in its address:** add a station whose address has no `.mp3` or `.aac` at the end, without picking a format. It saves, and after the check its row shows the format.

### What to send back

Anything that didn't work or read oddly, and the server log if something failed:

```bash
sudo journalctl -u jellyfin --since "30 min ago" \
  | grep -iE "internet radio|internetradio|\[ERR\]|\[WRN\]" > radio-stage3-log.txt
```

### What the checks on the build computer found (2026-12-13)

The build was checked on a Jellyfin 12.4 server built from source, with fake endless MP3 and AAC streams. The real radio servers can't be reached from the build computer, so the starter stations' own streams weren't played or checked there; their checks fail there, as expected.

- `tools/stationfiles_test.py`, 40 checks, all passed: loading the starter file; a save against an old list is refused; FIP stays AAC played direct; folders come in the file's order; Radio Browser stations keep their Radio Browser ID; WERS plays through the server; duplicates against the list and within the file; M3U skips and duplicates; the background check finds the format without changing the list's revision; channel items for loaded stations; both exports; an export loaded back with Replace keeps every station's ID; Replace with a smaller file; Add keeps the All stations setting; 8 kinds of bad file each get their message; a PLS preview; and an address with no format saving once the check finds it.
- `tools/stationfilespage_test.js`, 21 checks in the real page script, all passed: the starter button on an empty list, the preview and its counts, Add, the "Checking the stream…" rows and their end, Replace asking first with the number it removes, skipped lines with their line numbers, both downloads, and a file that isn't a station list.
- Stage 1's `tools/stationapi_test.py`, stage 2's `tools/groups_test.py` and `tools/settingspage_test.js` still pass. `tools/searchpage_test.js` passes too, apart from one check that needs a fake stream on a port this run didn't use.
