<!--
  Issues to raise with the Jellyfin DLNA plugin, revision 7 (2026-12-12).
-->

# Issues to raise with the Jellyfin DLNA plugin

2026-12-12

Things found while building the Internet Radio plugin that belong to the DLNA side of Jellyfin. Each one says what happens, what the code shows and where a fix would go, so it can be turned into an issue on GitHub.

Setup for all of them: Jellyfin server 12.4 on Ubuntu, DLNA plugin 14.0.0.0, the Jellyfin Android app, Sonos S1 speakers. Code read: jellyfin-web tag v12.4, jellyfin server tag v12.4, jellyfin-plugin-dlna at commit 21cd9fc (version 14).

## 1. Disconnect leaves a DLNA speaker playing

**What happens:** cast something to a Sonos S1 from the Android app (Play On), then tap Disconnect without stopping first. The Sonos keeps playing, and playback doesn't move back to the phone. Pressing Stop before Disconnect stops the Sonos. Seen by the project owner on December 12, 2026, with internet radio stations, but nothing in the code is specific to radio, so any music cast over DLNA should behave the same.

**What you'd expect:** Disconnect asks whether to stop playback on the speaker, as it already does for Chromecast ("end the session on …?"), or simply stops it.

**What the code shows:**

- The Android app runs Jellyfin's web client. Its Disconnect button (components/playback/playerSelectionMenu.js, disconnectFromPlayer, and the newer apps/modern/components/AppToolbar/menus/RemotePlayActiveMenu.tsx) only offers to end the session when the player's supported commands include "EndSession". Otherwise it just switches control back to the phone (setDefaultPlayerActive) and sends nothing to the speaker.
- For a DLNA speaker, the supported commands are what the DLNA plugin reports when it creates the session (PlayTo/PlayToManager.cs, ReportCapabilities): volume, mute, audio and subtitle track, and PlayMediaSource. EndSession isn't among them.
- EndSession isn't one of the server's command types (MediaBrowser.Model/Session/GeneralCommandType.cs), so the DLNA plugin couldn't report it today even if it wanted to. The web client's player for remote sessions (plugins/sessionPlayer/plugin.js) also has no endSession action; only the Chromecast player has one, which stops playback and then closes the receiver app.
- The DLNA plugin already handles Stop (PlayTo/PlayToSession.cs, SendPlaystateCommand, PlaystateCommand.Stop calls SetStop on the device). That's why pressing Stop first works.

**Where a fix would go:** mostly in jellyfin-web. On Disconnect from a remote session, it could ask "Stop playback on <device>?" and, on yes, send the Stop command that the DLNA plugin already handles. A cleaner fix would add an end-session capability to the server's command types so the DLNA plugin could report it, which needs a server change as well. The DLNA plugin alone can't fix it, so this may be better raised on jellyfin-web, with a link from the DLNA plugin's tracker.

**Playback moving back to the phone:** the web client has no hand-back from a remote player to the phone for any kind of cast, so that part is a feature request rather than a bug.

**Not checked yet:** the web client in a desktop browser, and whether an issue for this already exists on either project.

**Workaround:** press Stop before Disconnect.

## 2. Sonos shows the stream address instead of the station name

**What happens:** casting FIP (AAC) from the Android app to a Sonos S1, the app shows "FIP (AAC)" but the Sonos app shows "stream.flac?DeviceProfileId=9490…", the file name of the stream address. Seen by the project owner on December 12, 2026.

**What you'd expect:** the Sonos shows the item's name, as the Jellyfin app does.

**What the code shows:**

- When you cast, the DLNA plugin tells the speaker what to play with one SetAVTransportURI call (PlayTo/Device.cs, SetAvTransport). It carries two things: the stream address (CurrentURI) and a description of the item (CurrentURIMetaData), a DIDL-Lite block built by Didl/DidlBuilder.cs, GetItemDidl, the same builder used when a speaker browses the library.
- That description has the item's name as its title (dc:title, written in AddCommonFields), the class object.item.audioItem.musicTrack for any audio item, the description and the picture. Browsing the Internet Radio channel on a Jellyfin 12.4 test server as a Sonos gives the title "FIP (AAC)" for that station.
- So the name is sent to the Sonos, and the Sonos shows the address instead.

**Likely reason (not confirmed yet):** the Sonos seems to treat an endless stream as radio and not show a title it was given for an ordinary track. Other Sonos tools mark a live stream as radio so the title shows: the class object.item.audioItem.audioBroadcast, and the Sonos-only x-rincon-mp3radio: form of the address in place of http:.

**Where a fix would go:** in the DLNA plugin. For a live item (one with no run time) cast to a Sonos, it could send the broadcast class, and possibly the Sonos radio form of the address, so the speaker shows the name. This needs a test on a real Sonos S1 before it's raised, to show which of the two changes makes the name appear.

**Also seen:** the address ends in stream.flac, so the server converts FIP to FLAC when casting from the app, although FIP is set to pass through. The Sonos profile's AAC rule (Profiles/Xml/Sonos.xml) requires the sample rate, channels and bitrate to be known, which a radio station may not report. That one is for the Internet Radio plugin to check first, not the DLNA plugin. Checked December 12: that is the cause. With the sample rate and bitrate filled in, FIP, SomaFM Secret Agent and a local MP3 station passed straight through in a test with the Sonos profile, so the fix belongs in the Internet Radio plugin and isn't one to raise with the DLNA project. Stations set to Play through server still reach the Sonos as FLAC, the profile's only conversion. Fixed in Internet Radio 0.4.4.0, which checks each stream when a station is saved. The project owner confirmed it on December 12: with 0.4.4.0 the Sonos app shows "stream.aac?DeviceProfileId=…" for FIP, so FIP now passes through as AAC. The Sonos still shows the address rather than the station name, so this issue stands.

## 3. Show the current artist and song on the Sonos

**What you'd want:** once the Internet Radio plugin can show the current artist and song in the Jellyfin apps (planned for after version 1, decision D16), the Sonos shows them too.

**What the code shows:** the DLNA plugin sends the item's description once, when playback starts, and nothing updates it while a stream plays. The server's relay of a remote stream also drops the song titles some stations send inside the stream (ICY metadata), which is how a Sonos shows songs for its own radio stations.

**Where a fix would go:** in the DLNA plugin, either refreshing the description sent to the speaker when the song changes, or passing the station's song titles through in the stream. This depends on item 2: if the Sonos ignores the title it's given for a live stream, it would ignore song titles sent the same way too.

## 4. Play after Pause doesn't resume a live stream on a Sonos

**What happens:** cast an internet radio station to a Sonos S1 from the Android app, press pause on the player bar at the bottom, then press play there. For a station that passes straight through (FIP, AAC), nothing plays for about 10 seconds and then the player bar goes away. For a station played through the server (Groove Salad, converted to FLAC), the bar goes away at once. Pressing play under the station's picture starts it again. Pause and play work when not casting. Seen by the project owner on December 12, 2026.

**What you'd expect:** play carries on with the station, live from now.

**What the code shows:**

- The player bar's play button sends PlayPause (or Unpause) for the speaker's session (POST Sessions/{id}/Playing/{command}). The DLNA plugin turns both into a plain UPnP Play on the speaker (PlayTo/PlayToSession.cs, SendPlaystateCommand, which calls SetPlay in PlayTo/Device.cs). It doesn't send the address again.
- When the speaker then reports STOPPED, the plugin's poll (Device.cs, TimerCallback) clears the media info and reports playback stopped, and the app removes the player bar.
- The stream is sent as an ordinary track (object.item.audioItem.musicTrack, as in item 2), so the speaker is asked to carry on a track it can't seek in: the server answers with Accept-Ranges none and DLNA.ORG_OP=00.

**Checked on the server side, with a stand-in for the speaker on a Jellyfin 12.4 test server:** a renderer that keeps the paused connection open and reads on after Play gets the stream for both kinds of station. A renderer that drops the connection on pause and asks again, with or without a Range header, gets a 200 and the live stream for both. So the server doesn't refuse the speaker. A renderer that gives up after Play reproduces exactly what the project owner sees. What the real Sonos asks for on resume wasn't captured, so the speaker's side is inferred.

**Where a fix would go:** in the DLNA plugin. For a live item (no run time), Play after Pause could send the item again (SetAVTransportURI, then Play) rather than a bare Play. Marking live streams as radio for a Sonos (item 2's audioBroadcast class or x-rincon-mp3radio: address) may also make the Sonos treat pause as a stop and play as a fresh start, which a test on a real Sonos would show.

**Workaround:** Internet Radio 0.5.1.0 catches play after pause for a station on a DLNA speaker and starts the station again from now, so the bar stays. Before it starts a station played through the server, it ends the old conversion so the speaker doesn't get stale audio. The project owner confirmed on a real Sonos S1 on December 12, 2026, that play after pause works with 0.5.1.0, and still does in 0.6.1.0. The DLNA plugin fix is still worth raising, since other channels and live items have the same problem.

**Not checked yet:** the play button in the Sonos app itself, which talks to the speaker directly and doesn't go through Jellyfin.
