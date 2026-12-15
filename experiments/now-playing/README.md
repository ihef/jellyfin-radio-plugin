# Internet Radio Now Playing (test plugin)

A separate test plugin that shows what each Internet Radio station is playing.
Since 0.2.0.0 it shows the song in the Jellyfin web player (and the Android
app, which uses the same page); since 0.3.0.0 also while those apps control a
Sonos speaker over DLNA. It also has an admin page that lists the songs. It doesn't touch the station list or the
channel. It lives on this task's branch only and is not part of the main plugin.

The findings behind it are in [docs/song-data-sources.md](../../docs/dev-notes/song-data-sources.md).

## In the web player (0.2.0.0)

While a station plays in a web browser, the player bar, the full-screen player
and the browser's media controls show:

- first line: the song title (or the show's name, when the station sends only that)
- second line: the artist and the station, as `Artist · Station`
- album: the album when the station gives one, otherwise the station's name

When the station sends nothing useful (an advert, a slogan, no titles) the player
shows the station's name as before. The song is asked for every 15 seconds.

How it works:

- The plugin adds one line to the web page as the server sends it:
  `<script defer src="../InternetRadioNowPlaying/ClientScript"></script>` before
  `</body>` of `/web/index.html`. The file on disk is not changed; removing the
  plugin removes the line.
- The script finds the web player's playback manager through `window.Events`,
  and when a station starts playing on this device it asks
  `GET /InternetRadioNowPlaying/Current?itemId=` for the song. It writes the song
  into the web player's own copy of the item and asks the player screens to
  redraw. Nothing is sent back to the server, and the library is not changed.
- On the server, each station that someone is listening to is followed once: one
  ICY connection that stays open, so a song change shows within seconds and a
  pre-roll advert plays only once. Radio France and SomaFM are asked through
  their APIs instead. A station nobody asked about for 90 seconds is hung up.

## While an app controls a Sonos speaker (0.3.0.0)

When the web or Android app plays to a Sonos speaker over DLNA, it shows what the
server records about that speaker's playback, not what this browser plays. So
every 10 seconds the plugin looks at each session playing an Internet Radio
station (not paused, reported within the last minute) and writes the song into
that session's own copy of the item: the same lines as above. Jellyfin keeps that
copy through the speaker's progress reports while the station stays the same, and
sends it to every app showing the speaker. The library item is never changed, and
the station's name comes back when the song info stops (an advert, for example).
The Dashboard's list of active devices shows the song too.

Limits: the web part uses the web player's internals, which Jellyfin can change
in any release (written against jellyfin-web 12.4). The Sonos app itself still
shows the stream address: that needs a change in the DLNA plugin (D16).

## What it reads

- **Radio France stations** (FIP and its webradios, France Inter, France Info,
  France Musique, France Culture, Mouv'): the song comes from Radio France's
  livemeta address (`api.radiofrance.fr/livemeta/live/{id}/...`), because their
  streams carry no titles. Picked from the stream address, so FIP stays on its
  AAC stream.
- **SomaFM**: the song comes from SomaFM's song list
  (`somafm.com/songs/{channel}.json`), which isn't cut short, gives the album,
  and works for SomaFM's HLS streams. If the list can't be read, the ICY title is
  used instead.
- **Everything else**: the ICY titles inside the stream (SomaFM, SWR3, KEXP,
  KCRW, Radio Paradise, Jazz24 and the rest). The reader connects with
  `Icy-MetaData: 1` and skips advert blocks. For the admin page's Read button it
  stops at the first block with a title and hangs up (at most 20 seconds). For
  stations that are playing it stays connected (see above).

Each station's title is split with a title pattern. Auto picks one by the
stream's host:

| Host | Pattern | Example |
| --- | --- | --- |
| most stations | Artist - Title | `Pizzicato Five - Twiggy Twiggy` |
| kcrw.com | Title-Artist-Album | `Song-Artist-Album` |
| current.stream.publicradio.org | Title-Artist | `Song-Band` |
| other publicradio.org | Title - Artist | `"Work" - Composer -` |
| wfmu.org | "Title" by Artist on Show | `"Heroes" by David Bowie on The Show on WFMU` |
| walmradio.com | Title by Artist - ... | `Stand by Me by Ben E. King - Classic Vinyl on walmradio.com` |
| ntslive.net, dlf.de | Show name only | `NTS 1 - SHOW` |
| bbcmedia.co.uk | Ignore | `BBC World Service Online` |

A title that equals the station's name is not a song, nor is one that holds a
web address (Dance Wave!'s "Tracklist: https://..."). A title that only says
"Advert" (WQXR) counts as an advert and is skipped. Jazz24's
`&artist=&title=&album=` and Radio Paradise's cover address are used when present.
Answers are kept for 20 seconds per station.

## Install

1. Install the Internet Radio plugin first (this one reads its station list).
2. Delete any older copy, such as
   `/var/lib/jellyfin/plugins/InternetRadioNowPlaying_0.2.0.0/`.
3. Unzip `InternetRadioNowPlaying_0.3.0.0.zip` into
   `/var/lib/jellyfin/plugins/InternetRadioNowPlaying_0.3.0.0/`.
4. Restart Jellyfin: `sudo systemctl restart jellyfin`.
5. In the browser, reload the Jellyfin page with Ctrl+Shift+R so it picks up the
   new page.

To remove it, delete that folder and restart.

## Use

Dashboard > Plugins > Internet Radio Now Playing (test).

- **Playing now** lists each app or speaker playing an Internet Radio station,
  with its song (the same followed copy the web player shows). It refreshes every 20 seconds while the page is open. An app
  that hasn't reported for over a minute is listed apart as probably stopped:
  Jellyfin keeps such sessions for up to five minutes.
- **Your stations** lists your stations. Read shows the current song for one
  station; Read all reads them all, four at a time. The pattern list lets you
  try another title pattern for a station.

Each answer shows where it came from, the text the station sent, how many advert
blocks were skipped, and how long it took.

## API

Admin only:

- `GET /InternetRadioNowPlaying/Song?url=&name=&userAgent=&pattern=&fresh=`
- `GET /InternetRadioNowPlaying/Playing`

Any signed-in user:

- `GET /InternetRadioNowPlaying/Current?itemId=` gives `{IsStation, Station, Song}`
  for an Internet Radio station. The stream address always comes from the
  station's own settings, never from the caller.

No sign-in: `GET /InternetRadioNowPlaying/ClientScript` (the web player script).

## Build

```
dotnet build experiments/now-playing -c Release
```

Targets Jellyfin 12 (12.1+), net10.0, no other libraries.
