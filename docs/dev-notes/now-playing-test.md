# Internet Radio 0.8.4.1: artist and song in the Jellyfin apps

Test build 0.8.4.1 builds the song display into the main Internet Radio plugin, as Ira asked on Dec 14 (D24), after the test plugin Internet Radio Now Playing 0.3.0.0 worked at home on Dec 13.

- **The web and Android apps show the song.** While a station plays, the player bar and the now-playing screen show the song as the title, "Artist · Station" as the artist line, and the station as the album. It changes within about 15 seconds of a new song.
- **Also while casting.** When the app controls a Sonos or another DLNA speaker, the app's player shows the song the same way. The Sonos app itself still shows the stream address; that needs a change in the DLNA plugin (D16, DLNA issue list items 2 and 3).
- **Where the song comes from.** Radio France stations (FIP and its sister stations, France Inter, France Info) use Radio France's now-playing address, SomaFM stations use SomaFM's song list, and the rest use the song titles inside the stream. Adverts and titles that only repeat the station's name are left out. Stations that send no song keep showing their name. See [song-data-sources.md](song-data-sources.md).
- **A setting turns it off.** The settings page has a Now playing area with the box Show the song in the Jellyfin apps, ticked by default. After changing it, reload the Jellyfin page in the browser.
- **Version numbers.** From 0.8.4.1 each build raises only the last number (0.8.4.2, 0.8.4.3 and so on), as Ira asked.

## Install 0.8.4.1

This replaces both the main plugin and the separate test plugin, so remove both old folders first. Leaving the test plugin in would show the song twice over.

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.8.3.0 /var/lib/jellyfin/plugins/InternetRadioNowPlaying_*
sudo unzip InternetRadio_0.8.4.1.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.8.4.1
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.8.4.1
sudo systemctl start jellyfin
```

The DLL's SHA-256 is `0ffcf31624858e1fa5ce914d19f1cc799b9d7718d1f6eac3122ab6b39561c7b6`. After installing, reload the Jellyfin page in the browser with Ctrl+Shift+R, and close and reopen the Android app, so they load the new script.

## Things to try in 0.8.4.1

1. Play FIP in the web player. Within about 15 seconds the title shows the song and the artist line shows "Artist · FIP".
2. Play SomaFM Groove Salad and KEXP the same way, and the same three on the Android app.
3. Cast FIP to the Sonos from the Android app. The app's player keeps showing the song.
4. Play WBUR or another talk station. It shows the station name, or the programme name where the station sends one.
5. In Dashboard > Plugins > Internet Radio, untick Show the song in the Jellyfin apps and reload the page. Playing a station shows only its name. Tick it again to bring the songs back.

## Checks run for 0.8.4.1

On the local Jellyfin 12.4 test server, with jellyfin-web 12.4 built from source:

- The web page gets the script tag, also when the browser asks for a compressed page. The song address answers only signed-in users, and works for a user who isn't an administrator.
- Against a stand-in station that changes its song every 8 seconds, the song address followed each change, with one connection to the station however often it was asked.
- A pretend Sonos session (DLNA-style playback reports, no item sent) showed the song in the server's session list, changing with the station, while the library item kept the station's name.
- Unticking the setting took the script tag out of the web page, made the song address answer as for a non-station, and put the station's name back on the pretend Sonos session. Ticking it brought both back. A save from an older page that doesn't send the setting keeps it as it was.
- `tools/nowplaying_script_test.js` (the web player script against a stand-in player, 11 checks), `tools/nowplayingpage_test.js` (the new box on the settings page), `tools/stationapi_test.py` and `tools/settingspage_test.js` all pass.

The real stations can't be reached from the build computer, so the first try with FIP, SomaFM and KEXP is on Ira's server. The same reading code worked there in the test plugin 0.3.0.0.
