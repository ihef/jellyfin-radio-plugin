# Internet Radio for Jellyfin

A Jellyfin plugin that adds internet radio stations to your server as a channel. Stations play in the Jellyfin apps and can be cast to a Sonos or other DLNA speaker with Play On.

**Status:** public test, version 0.8.4.x. It works day to day on the author's server, and feedback from other servers and apps is welcome.

## What it does

- **One station list for the whole server.** An administrator keeps it on the plugin's settings page under Dashboard > Plugins > Internet Radio, and every user sees the stations in the Internet Radio channel.
- **Easy to fill.** Load the 26 starter stations, search the [Radio Browser](https://www.radio-browser.info) catalogue by name, country or tag, type in a stream address, or load a station file or M3U/PLS playlist.
- **Folders.** Sort stations into folders. An All stations folder comes first, and Home shows the newest stations.
- **Most stream types.** MP3 and AAC streams, HLS (.m3u8) streams and playlist addresses (PLS, M3U, ASX, XSPF).
- **Song titles.** The Jellyfin web and Android apps show the artist and song a station is playing, also while they control a Sonos.
- **Cast player kept up to date.** While a Jellyfin web, Android or iPad app controls a speaker, its player checks with the server every 10 seconds and when the app comes back to the front, so it catches up if it stopped getting updates.
- **Daily check.** Every station is checked each day at 4 AM. A station that fails three days in a row is hidden until it works again.

## Requirements

- Jellyfin server 12.1 or later. Tested on 12.4 on Linux (Ubuntu and the official Docker image). Windows and macOS servers aren't tested yet.
- For casting to Sonos or other speakers: Jellyfin's DLNA plugin (tested with version 14).
- The server needs to reach the internet to play stations.

## Install

### From the plugin repository (recommended)

1. In Jellyfin, open **Dashboard > Plugins > Repositories** (on some versions, **Dashboard > Plugins > Catalog**, then the settings icon).
2. Add a repository named `Internet Radio` with this address:

   ```
   https://raw.githubusercontent.com/ihef/jellyfin-radio-plugin/main/manifest.json
   ```

3. Open the **Catalog**, find **Internet Radio** under Channels, and install it.
4. Restart the Jellyfin server.

New test builds then show up as updates in Dashboard > Plugins.

### By hand

1. Download `InternetRadio_<version>.zip` from the [Releases](https://github.com/ihef/jellyfin-radio-plugin/releases) page.
2. Unzip it into a new folder named `InternetRadio_<version>` inside the server's plugins folder (on most Linux installs, `/var/lib/jellyfin/plugins/`). Check that the Jellyfin user can read it.
3. Restart the Jellyfin server.

## First steps

1. Open **Dashboard > Plugins > Internet Radio**.
2. Press **Load starter stations** to add 26 stations in 7 folders, or use **Find a station** to search Radio Browser.
3. Open **Internet Radio** from Home in any Jellyfin app and play a station.

If a station plays in the apps but not on a speaker, edit it and tick **Play through server**. The server then converts the stream for each player.

## Which apps work

| App | Works? |
| --- | --- |
| Jellyfin web, Jellyfin Desktop / Media Player, Android phone, iOS | Yes |
| Android TV and Fire TV | Yes, since 0.8.4.4 (stations play through the server) |
| Roku | Yes, since 0.8.4.5. Station tiles show no logo, which is a Roku app bug. |
| Sonos and other DLNA speakers, cast from a Jellyfin app | Yes, with the DLNA plugin |
| Kodi with the JellyCon add-on | Should work, not tested |
| Swiftfin, Finamp, Kodi with the Jellyfin for Kodi add-on | No. These apps don't show channels. |

More detail is in [docs/client-compatibility.md](docs/client-compatibility.md).

## Known limits

- On Sonos, the speaker app shows the stream's address instead of the station name, and doesn't show the song. Both need changes in Jellyfin's DLNA plugin ([docs/dlna-issues.md](docs/dlna-issues.md)).
- Tapping Disconnect in a Jellyfin app while casting leaves the speaker playing. Press Stop first.
- HLS stations always play through the server, so the server does the converting work for each listener.
- Stations that send no song information keep showing the station name.

## What it does on your server

So you know what to expect from it as an administrator:

- **Adds one script to the Jellyfin web client** as the server sends it, to show the song in the web and Android apps and to keep the player up to date while casting. The files on disk aren't changed, and removing the plugin removes the script. Unticking **Show the song in the Jellyfin apps** on the settings page turns off the song display, the cast player check and the script.
- **Contacts these services:** the stations themselves; Radio Browser, when an administrator searches; and Radio France and SomaFM, for the song on their stations. Radio France's song address is one that other open-source radio players use; it isn't a documented public service.
- **Runs a scheduled task**, Refresh internet radio stations, every day at 4 AM. You can change the time under Dashboard > Scheduled Tasks.
- **Stores** the station list in the plugin's own configuration folder.

## Report a problem

Open an [issue](https://github.com/ihef/jellyfin-radio-plugin/issues) with:

- the plugin version and Jellyfin server version
- the app or speaker you used
- the station's stream address
- what happened, and any lines from the server log that mention InternetRadio

## Uninstall

Open **Dashboard > Plugins**, choose Internet Radio, choose **Uninstall**, then restart the server.

## Stations and logos

Station names, streams and logos belong to the stations. The plugin links to each station's own stream and logo addresses; it doesn't copy or redistribute them.

## How this was built

The plugin was written with Claude, Anthropic's AI assistant, and is reviewed and tested by the project owner on a real Jellyfin server with Sonos speakers. The specs are in [docs/](docs/README.md).

## Build from source

You need the .NET 10 SDK.

```bash
bash tools/package.sh dist
```

This builds the plugin and writes `dist/InternetRadio_<version>.zip`, the same zip a release has. Each push builds it on GitHub Actions too.

To publish a test build: raise the version in `build.yaml` and `Directory.Build.props`, add a changelog line in `build.yaml`, merge to main, then create a GitHub Release with the tag `v<version>`. The release workflow attaches the zip and adds the version to `manifest.json`.

## Layout

- `Jellyfin.Plugin.InternetRadio/`: the plugin
- `docs/`: the specs and reference notes ([index](docs/README.md))
- `tools/`: packaging, the manifest updater and test helpers (most need a running Jellyfin test server)
- `artwork/`: editable sources of the channel, station and folder images
- `experiments/now-playing/`: the earlier Now Playing test plugin, whose song display is now part of the main plugin. Don't install it beside the main plugin.
- `manifest.json`: the plugin repository file that Jellyfin servers read

## License

GPL-3.0, like the jellyfin-plugin-template it started from. See [LICENSE](LICENSE). The images in `artwork/` were drawn for this project; their lettering uses the Inter font (SIL Open Font License 1.1).
