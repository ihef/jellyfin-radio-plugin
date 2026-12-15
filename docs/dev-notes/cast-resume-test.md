# Internet Radio 0.5.1.0: play after pause on a Sonos

Test build 0.5.1.0 changes one thing from 0.5.0.0. When a station is cast to a Sonos (or any DLNA speaker) and paused, pressing play in the app starts the station again from now, instead of asking the speaker to carry on.

The ready-made `InternetRadio_0.5.1.0.zip` holds the DLL, meta.json and thumb.png. The DLL's SHA-256 is `058cd0ab7aaf6332392fa5dba98dad4d20a341b304eafb993fb1034db457ac3d`. To build it yourself: `tools/package.sh <output-folder>` (needs the .NET 10 SDK).

## What Ira saw with 0.5.0.0 (2026-12-12)

Casting a station to the Sonos S1 from the Android app, pause on the app's bottom player paused it. Pressing play there then failed:

- **Direct station (FIP):** nothing played for about 10 seconds, then the bottom player went away.
- **Through-server station (SomaFM Groove Salad):** the bottom player went away at once.

Pressing the play button under the station's picture started it again. Pause and play worked when not casting.

## Why

- The bottom player's play button sends PlayPause (or Unpause) to the speaker's session. The DLNA plugin passes it to the Sonos as a plain UPnP Play (PlayTo/PlayToSession.cs, SendPlaystateCommand).
- The Sonos is told the station is an ordinary track (class object.item.audioItem.musicTrack, see item 2 of [dlna-issues.md](../dlna-issues.md)), so on Play it tries to carry on from where it paused. A live stream has nothing to carry on from, so the Sonos gives up and reports that it stopped. The DLNA plugin then reports playback stopped, and the app's bottom player goes away.
- The Jellyfin server isn't what refuses. On a Jellyfin 12.4 test server with DLNA plugin 14 and a stand-in Sonos (`tools/fakesonos.py`), a paused stream's connection stayed open for 45 seconds, and asking for the stream again after a pause (with or without a Range header) got the live stream back, for direct and through-server stations alike.
- The play button under the picture sends a new Play of the station (SetAVTransportURI, then Play), which the Sonos handles like any new track. That's why it works.

What the real Sonos asks for when it tries to carry on wasn't seen, since the build computer has no Sonos. The fix doesn't depend on it.

## The fix in 0.5.1.0

`Api/CastResumeFilter.cs` watches the server's playstate command (POST Sessions/{id}/Playing/{command}). When the target is a DLNA speaker's session, it's paused, it's playing a station, and the command is Unpause or PlayPause, the plugin sends that session a new Play of the same station instead. For a through-server station it first ends the server's conversion for that speaker, so the station starts from now rather than from where the old conversion began. Pause, Stop and everything else, and any non-station item, go to Jellyfin unchanged. The filter acts only where Jellyfin would already let the caller control that session.

Not covered: the play button in the Sonos app itself, which talks to the Sonos directly, not to Jellyfin.

## Install

```bash
sudo systemctl stop jellyfin
sudo rm -rf /var/lib/jellyfin/plugins/InternetRadio_0.5.0.0
sudo unzip InternetRadio_0.5.1.0.zip -d /var/lib/jellyfin/plugins/InternetRadio_0.5.1.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/InternetRadio_0.5.1.0
sudo systemctl start jellyfin
```

Then check that **Dashboard > Plugins** shows Internet Radio 0.5.1.0 as Active. Stations, settings and item IDs carry over from 0.5.0.0.

## Things to try

1. Cast FIP to the Sonos, pause it on the bottom player, wait 10 seconds or more, and press play on the bottom player. FIP should start again within a few seconds and the bottom player should stay.
2. Do the same with SomaFM Groove Salad (through server). It takes a few seconds longer to start, as when you first cast it.
3. Pause and play on the phone without casting, to check it still works as before.
4. Optional: pause on the Android notification's controls instead of the bottom player.

## What to send back

What happened for each, and, if play still fails, these server log lines:

```bash
sudo journalctl -u jellyfin --since "15 min ago" \
  | grep -iE "CastResumeFilter|started playback|stopped playback|\[ERR\]" > cast-resume-log.txt
```

## What Ira found at home (2026-12-12)

The fix works on Ira's Sonos S1 with 0.5.1.0, and also in 0.6.1.0, which brings it into stage 2.

## What the checks on the build computer found (2026-12-12)

On a Jellyfin 12.4 server built from source, with DLNA plugin 14 (commit 21cd9fc) and `tools/fakesonos.py` set to give up on resume the way the Sonos does:

- With 0.5.0.0, play after pause left the session with nothing playing about 10 seconds later, the same as Ira saw.
- With 0.5.1.0, `tools/castresume_test.sh` passed for a direct AAC station (PlayPause and Unpause) and a through-server MP3 station: the station started again and was still playing 30 seconds later. The through-server station started a new conversion (first sound after about 5 seconds), so it played from now.
- Stage 1's `tools/stationapi_test.py` still passes.
