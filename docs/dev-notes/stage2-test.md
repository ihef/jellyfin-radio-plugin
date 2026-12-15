# Internet Radio 0.6.2.0: stage 2 test (folders, All stations and the Latest row)

Test build 0.6.2.0 is stage 2 of version 1, first built as 0.6.0.0, with the Sonos pause fix from 0.5.1.0 added in 0.6.1.0, and with groups called folders on the settings page in 0.6.2.0 (D20) (CH-3 to CH-5, CH-10 and the stage 2 settings in the MVP spec):

- **Folders.** The settings page has a Folders section: add, rename, reorder and remove folders. The station form has a Folder list, and each station row starts with its folder's name. A **Show folder** list above the stations shows one folder's stations; while it's set, the up and down arrows move a station among that folder's stations, and a new station starts in that folder. (Before 0.6.2.0 the page called them groups. Only the words changed; your folders and stations stay as they are.)
- **Folders in the channel.** The Internet Radio channel opens on an **All stations** folder with every station, then each of your folders, in the order set on the settings page. A folder with no stations doesn't show.
- **All stations setting.** "Show an All stations folder" is on by default. Turned off, each station sits in its folder, and stations with no folder sit at the top of the channel after the folders.
- **Recently Added in Internet Radio** on Home (the Latest row) lists the newest stations first.
- **Sonos pause fix (from 0.5.1.0, MS-11).** When a station is cast to the Sonos and paused, pressing play in the app starts the station again from now, instead of the player closing. See [cast-resume-test.md](cast-resume-test.md) for the background.

HLS stations aren't in this build; they come in stage 3 (D19).

Everything from 0.5.0.0 works as before. The station list carries over. Each station keeps its item, favourite and play history: on the first start after 0.5.x, the plugin moves the stations into All stations and puts favourites back, about 20 seconds after the server starts.

The ready-made `InternetRadio_0.6.2.0.zip` holds the DLL, meta.json and thumb.png. The DLL's SHA-256 is `188d08873d263fde1ea583270df0ba068d22ec19f3ed419969f1be8ea4bcb530`. To build it yourself: `tools/package.sh <output-folder>` (needs the .NET 10 SDK).

## Install

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.5.0.0 /var/lib/jellyfin/plugins/InternetRadio_0.5.1.0 /var/lib/jellyfin/plugins/InternetRadio_0.6.0.0 /var/lib/jellyfin/plugins/InternetRadio_0.6.1.0
sudo unzip InternetRadio_0.6.2.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.6.2.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.6.2.0
sudo systemctl start jellyfin
```

Then check that **Dashboard > Plugins** shows Internet Radio 0.6.2.0 as Active. Wait half a minute before opening the channel, so the first-start update has run. No Refresh Channels is needed.

## Things to try

1. **Favourites carry over:** before installing, mark one station a favourite in the Android app. After installing, open Internet Radio: it shows one folder, All stations, with every station in it, and the favourite still shows its heart.
2. **Make folders:** in the settings page, add two or three folders (for example Music, News, Talk). Each says "No stations yet, so it doesn't show in the channel" until it has one. Try adding a folder with a name that's already taken.
3. **Put stations in folders:** edit stations and pick a folder. In the app, the channel now shows All stations first, then each folder that has stations.
4. **Order:** move folders up and down on the settings page; the channel follows. Pick a folder under **Show folder** and move a station within it; that folder follows, and All stations keeps the same stations in the overall order.
5. **Rename and remove:** rename a folder; it keeps its place and any favourite on it. Remove a folder; its stations stay in the list with no folder, and the folder leaves the channel.
6. **Hide All stations:** untick "Show an All stations folder". The channel shows your folders, then the stations with no folder. Favourites stay. Tick it again.
7. **Latest row:** add a station, then look at Home in the Android app and in the web app. Recently Added in Internet Radio shows the new station first.
8. **Pause on the Sonos:** cast a station from one of your folders to the Sonos, pause it from the mini player at the bottom of the app, wait ten seconds or more, then press play there. The Sonos starts the station again from now. Try it with a Play through server station too.
9. **Play and cast:** play a station from All stations and one from one of your folders, on the phone and cast to the Sonos. The same station in your folder is a second item in Jellyfin, so a favourite or played mark set on one doesn't show on the other.

## What to send back

Anything that didn't work or read oddly, and the server log if something failed:

```bash
sudo journalctl -u jellyfin --since "30 min ago" \
  | grep -iE "internet radio|internetradio|\[ERR\]|\[WRN\]" > radio-stage2-log.txt
```

## What Ira found at home (2026-12-12)

Ira tried 0.6.0.0 and 0.6.1.0 on the home server: the folders look right in both, and in 0.6.1.0 play after pause on the Sonos starts the station again. Ira then asked why the settings page said groups when the apps show folders; 0.6.2.0 calls them folders (D20).

In 0.6.1.0 the setting that hides the All stations folder works. The row on Home reads "Recently Added in Internet Radio": the Jellyfin client writes that title from its own text and the channel's name, so the plugin can only change the name part.

Ira then tried 0.6.2.0: it looks good, and Ira asked for it to go to main (Dec 12).

## What the checks on the build computer found (2026-12-12)

The checks below ran on 0.6.0.0, and the group, settings page and station checks ran again on 0.6.1.0 with the same results, and again on 0.6.2.0 after the change of wording. For 0.6.1.0, `tools/castresume_test.sh` with a stand-in Sonos (DLNA plugin 14) also passed: a station cast from a group folder (played direct) and a Play through server station each started again after pause and play, and the stand-in received audio again within half a second (direct) or five seconds (through the server).

The build was checked on a Jellyfin 12.4 server built from source, with fake endless MP3 and AAC streams.

- `tools/groups_test.py`, 39 checks, all passed: group names are checked (empty, duplicate); new groups get their own IDs and stations follow them; a station can't name a group that doesn't exist; the channel shows All stations first, then group folders in order, with no folder for an empty group; a group folder holds a second item for its station, which plays and shows the homepage link; the Latest row lists the newest station first, with the group folders' items after every main item; renaming and reordering groups keeps each folder's item; hiding All stations moves each station into its group folder with the same item and favourite, and showing it again moves it back; the stock plugin configuration endpoint drops a group that doesn't exist; removing a group removes its folder and items.
- `tools/settingspage_test.js`, now 45 checks in the real page script, all passed, including 25 for groups: adding, the duplicate-name message, the Show group filter and its empty message, a new station starting in the filtered group, the group name on each row, moving and renaming groups, the All stations setting, and removing a group with its stations kept.
- Stage 1's `tools/stationapi_test.py` still passes (it now reads the stations from the All stations folder).
- **Upgrade from 0.5.0.0:** three stations and a favourite made on 0.5.0.0 came through with the same item IDs and the favourite kept.
- Two problems found and fixed on the way:
  - Jellyfin refreshes each new item's metadata in the background, and that refresh could save over the sort order the plugin had just set, so one new station could sort out of place. The plugin now looks again 10 and 60 seconds after it made new items.
  - If items go missing while Jellyfin's three-hour channel cache still holds their folder (seen after going back to 0.5.0.0 and forward again), Jellyfin didn't make them again. The plugin now notices missing items and reads the channel again.
