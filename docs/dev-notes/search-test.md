# Internet Radio 0.5.0.0: Radio Browser search test

Test build 0.5.0.0 adds **Find a station** to the settings page (D18 in the MVP spec). The Jellyfin server searches the Radio Browser catalogue by name, country or tag. **Add** on a result opens the station form filled in with the station's name, stream address, logo, homepage and tags, and the stream format when the address doesn't show it. Saving checks the stream, as in 0.4.4.0. The station remembers its Radio Browser entry. Everything from stage 1 works as before, and the station list and item IDs carry over from any 0.4 build.

The ready-made `InternetRadio_0.5.0.0.zip` holds the DLL, meta.json and thumb.png. The DLL's SHA-256 is `441d8761c1a1361c716ed50a1e942b647820d07de7ef081ff361a88c97a9f12e`. To build it yourself: `tools/package.sh <output-folder>` (needs the .NET 10 SDK).

## Install

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.4.4.0 /var/lib/jellyfin/plugins/InternetRadio_0.4.3.0
sudo unzip InternetRadio_0.5.0.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.5.0.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.5.0.0
sudo systemctl start jellyfin
```

Then check that **Dashboard > Plugins** shows Internet Radio 0.5.0.0 as Active. No Refresh Channels is needed.

The server must reach `all.api.radio-browser.info` and the `*.api.radio-browser.info` servers over HTTPS. The search's Country list fills in when the settings page opens; if it stays at Any country, the server couldn't reach Radio Browser.

## Things to try in the settings page

1. **Search by name:** type FIP in Name and press Search. Each result shows its logo, country, codec, bitrate and first tags.
2. **Search by country and tag:** pick a country, type jazz in Tag, and search. Up to 50 stations come back, most-voted first.
3. **Add one:** press Add on a result. The form opens as "Add station from Radio Browser" with the fields filled in. Pick nothing else and press Save; the save checks the stream (up to 10 seconds), and the result now says "Already in your list". The station's row in the list says "From Radio Browser" and what the stream check found.
4. **Marked results:** HLS stations and stations in a format the plugin can't play, such as FLAC, say why, and their Add button is off. A station whose last Radio Browser check failed says so, but can still be added.
5. **Logos:** open the new station in the Android app. Its logo shows; Jellyfin downloads it the first time and keeps its own copy.
6. **Play it:** play a few added stations on the phone and cast them to the Sonos, as for any other station.

Add several stations this way to have a longer list for stage 2's groups and sorting.

## What to send back

Anything that didn't work or read oddly, and the server log if a search failed:

```bash
sudo journalctl -u jellyfin --since "30 min ago" \
  | grep -iE "internet radio|internetradio|radio browser|\[ERR\]|\[WRN\]" > radio-search-log.txt
```

## What the checks on the build computer found (2026-12-12)

Radio Browser can't be reached from the build computer, so the search was checked against a stand-in catalogue (`tools/fakecatalogue.py`) that answers with Radio Browser's own field names, on a Jellyfin 12.4 server built from source. The plugin was pointed at it with the `INTERNETRADIO_CATALOGUE_URL` environment variable, which is only for testing.

- `tools/catalogue_test.py`, all checks passed: only admins can search; empty or bad searches are refused; results keep the stream address, logo, homepage and up to five tidied tags; addresses that aren't http or https are dropped; MP3, AAC and AAC+ map to formats; HLS and FLAC are marked as not playable; the user agent names the plugin; repeat searches come from the cache; a catalogue failure gives a clear message; a result saved through the station list keeps its Radio Browser ID and gets its stream checked.
- `tools/searchpage_test.js`, 29 checks in the real page script, all passed: the Country list, the search messages, result rows, Add filling in the form (format from the codec only when the address doesn't show it), the save, "Already in your list", "From Radio Browser" in the list, editing keeping the Radio Browser ID, and the failure message.
- Stage 1's `tools/stationapi_test.py` and `tools/settingspage_test.js` still pass.
- Without the stand-in, a search on the build computer fails within two seconds with "Radio Browser couldn't be reached from the Jellyfin server", after trying the three fallback servers.

## Ira's try at home (2026-12-12)

The search worked on Ira's Jellyfin 12.4 server. Stations added from it played. Build 0.5.0.0 moved to main the same day.
