<!--
  Internet Radio for Jellyfin: architecture specification, revision 125 (2026-12-12),
  kept up to date as decisions are made.
  The overview diagram is redrawn as a static SVG in images/architecture-overview.svg.
-->

# Internet Radio for Jellyfin: architecture specification

Internet Radio is one C# assembly, Jellyfin.Plugin.InternetRadio.dll, that adds a channel, a settings page, a small admin API, a scheduled task and a background sync worker to a stock Jellyfin 12 server (12.1 or later). It keeps the admin's station list in the plugin's XML configuration, keeps what it learns about each stream in a separate JSON state file, and hands every station to clients as one saved audio media source.

## Purpose and scope

This spec says how version 1 of the plugin is built: its parts, the Jellyfin interfaces each part uses, the data it keeps and where, the outside code it needs, and how it leaves room for version 1.1 (Radio Browser) and for the HLS stations that stage 3 adds (D19).

It builds on one earlier document:

- [Internet radio for Jellyfin: MVP requirements](mvp-requirements.md): requirement IDs (SL, CH, MS, RS, RF, IM, NF) and decisions D1 to D13.

Settled inputs: C# on .NET 10 for Jellyfin 12.1 and later, tested on 12.4 (target chosen by the project owner on December 11, 2026), started from jellyfin-plugin-template; GPL-3.0; one shared admin-kept list; admin groups plus an All stations folder; a Radio Browser search for adding stations (D18), with the catalogue folders designed for but not built; HLS stations kept in settings, flagged unsupported and left out of the channel; settings page under Dashboard > Plugins.

Every interface named here was checked in the Jellyfin server source, first on branch release-10.11.z and again at tag v12.4, on December 11, 2026. The channel interfaces and the ChannelManager behaviour this design rests on are the same in 12.4; the differences that matter are under Jellyfin 12 changes. Only the Sonos test prototype has been built and run so far. Where reading the source changed a detail of the MVP requirements, the section says so and the change is listed under Risks and open questions for your decision.

## Architecture at a glance

![Plugin parts and how they sit inside Jellyfin 10.11](images/architecture-overview.svg)

*Plugin parts and how they sit inside Jellyfin 10.11*

The channel answers Jellyfin from the two stores and never waits on a station. The resolver is the only part that calls stations, and the sync worker keeps Jellyfin's saved items in step after each change.

## Components

The plugin has twenty parts in four layers: Jellyfin-facing adapters (plugin entry, channel, scheduled task, API, settings page), two stores, a resolver, and a sync worker that keeps Jellyfin's saved channel items in step with the stores.

| Part | Class (namespace Jellyfin.Plugin.InternetRadio) | Jellyfin contract | What it does | Requirements |
| --- | --- | --- | --- | --- |
| Plugin entry | Plugin | BasePlugin\<PluginConfiguration>, IHasWebPages | Plugin identity (name, GUID), loads and saves configuration, lists the settings page and its script as embedded pages | SL-1, D10 |
| Service registration | PluginServiceRegistrator | IPluginServiceRegistrator | Registers the channel as IChannel, the stores, resolver, sync worker (hosted service) and a named HttpClient | NF-C2 |
| Settings page | Configuration/configPage.html (embedded, with its script inline) | PluginPageInfo, the dashboard's ApiClient | Station table by folder, add and edit form, reorder, paste, Load starter stations, load a file, Add or Replace, export, Test, last-check column, plugin settings | SL-1 to SL-9, NF-E4, NF-S6 |
| Admin API | Api/InternetRadioController | ASP.NET Core ControllerBase, policy RequiresElevation | Validates and saves the list, runs Test, previews and applies imports and station files, builds the exports, queues a refresh | SL-2 to SL-10, NF-S3 |
| Station files | Import/StationFileReader, StationFileWriter and StationImporter; Defaults/starter-stations.json (embedded) | none (System.Text.Json) | Reads and writes station files, reads M3U and PLS through PlaylistParser, builds the load preview and applies Add or Replace through the station store, then hands the loaded stations to the check queue (stage 3, D21) | SL-5 to SL-7, SL-11 to SL-16 |
| Check queue | Streams/StationCheckQueue | BackgroundService (IHostedService) | Runs the stream check (D17) outside the request for stations a load added or changed, six at a time, and saves each result as the on-save check does; the refresh task uses it too (stage 3) | SL-16, RF-6 |
| Image endpoint | Api/InternetRadioImagesController | ControllerBase, anonymous | Serves the three built-in PNGs so channel items can point at them by URL | IM-2, IM-4 |
| Station store | Storage/StationStore | Plugin.Configuration (XML) | Single writer for the admin's list; validates, gives new stations and groups their IDs, bumps the list revision | SL-2 to SL-10, CH-8 |
| State store | none (dropped in 0.8.0.0) | none | Not built: the check results, ResolvedUrl and FailedChecks are kept on each station in the configuration (Plugin.SaveCheckResults) | RF-3 to RF-5, RS-5 |
| Resolver | Streams/StreamProbe with StreamPlaylist, HlsPlaylist, SegmentAudio and AudioFrameReader (0.8.0.0) | IHttpClientFactory | Follows redirects and up to 3 playlists (PLS, M3U, ASX, XSPF), picks the best HLS variant and refuses DRM or HLS that isn't AAC, MP3 or FLAC (FLAC from 0.8.3.0), identifies MP3, AAC or Ogg and reads bitrate, sample rate and channels; enforces http(s) only and size and time caps | RS-1 to RS-3, RS-6, NF-S1, NF-S2, NF-S5 |
| Channel | Channel/InternetRadioChannel with ChannelItemFactory | IChannel, ISupportsLatestMedia, IRequiresMediaInfoCallback, IHasCacheKey | Answers folder and item requests from the two stores with no network calls; builds each station's media source | CH-1 to CH-10, MS-1 to MS-10, IM-3 |
| Refresh task | Tasks/RefreshStationsTask | IScheduledTask | Re-checks every enabled station through the check queue's StreamProbe, four at a time; saves the results on the stations, counts daily failures, and updates the channel only when something visible changed (test build 0.8.0.0) | RF-1 to RF-6, NF-E1, NF-E2, NF-P3 |
| Sync worker | Sync/ChannelSyncService | BackgroundService (IHostedService), IChannelManager, ILibraryManager | After a save, a refresh or a changed play-time check: bumps the channel's data version, re-reads the channel's folders, then corrects names, images, sort order and user data on items Jellyfin already saved | SL-10, CH-5, CH-8, IM-1, R4 |
| Homepage link | Channel/HomepageLinkProvider | IExternalUrlProvider | Shows a station's homepage as a Homepage link on its page, read from the station list, since Jellyfin 12 doesn't store an item's homepage | CH-7 |
| Playback filter | Api/StationStreamFilter | IAsyncActionFilter added to MvcOptions | For a station item, turns an ask for HLS into a plain HTTP stream: on GET Audio/{id}/universal, which the web client uses to start audio, an HLS transcoding protocol becomes HTTP with an AAC or MP3 container; on POST Items/{id}/PlaybackInfo, the player's HLS audio profiles are dropped | MS-7, Q4 |
| Song readers | NowPlaying/IcyReader, RadioFranceReader, SomaFmReader, TitleParser, SongReader (0.8.4.1) | IHttpClientFactory, raw TcpClient and SslStream for ICY | Reads a station's current song: ICY titles from the stream (asks with Icy-MetaData: 1, HTTP/1.0 so Shoutcast's ICY 200 OK status is read too), or the Radio France and SomaFM now-playing addresses for those stations; splits Artist - Title, leaves out adverts and titles that only repeat the station's name | NP-1, NP-2, D24 |
| Song tracker | NowPlaying/SongTracker | none | Keeps one ICY connection per station while anyone listens (the audio is thrown away), so ten listeners still make one connection; the first ask waits up to 6 seconds for a title; hangs up when nobody has asked for 90 seconds; station APIs are read at most every 20 seconds | NP-3, NF-P3 |
| Web player script | NowPlaying/WebScriptFilter, NowPlaying/now-playing.js, Api/NowPlayingController | IStartupFilter (middleware), ControllerBase | Adds one script tag to the web client's index.html as the server sends it (the Android app runs the same web client). The script asks GET /InternetRadio/NowPlaying/Current every 15 seconds while the local player plays a station and puts the song into the player bar and the now-playing screen. While the app controls another device it also asks GET /Sessions every 10 seconds and on return to the front, gives the remote player the server's record when it differs, and closes a quiet live connection so the client library opens a new one (0.8.4.7, D28) | NP-4, NP-8 |
| Session song updater | NowPlaying/SessionSongUpdater, StationResolver | IHostedService, ISessionManager | Every few seconds, for each session playing a station (a DLNA speaker such as a Sonos included), writes the song into that session's now-playing item, so an app controlling the speaker shows it; puts the station's own name back when the song display is turned off | NP-5 |
| Cast resume filter | Api/CastResumeFilter | IAsyncActionFilter added to MvcOptions | Filters POST Sessions/{id}/Playing/{command}. For a paused station on a DLNA session, it treats Unpause or PlayPause as a restart: it ends that device's old conversion and sends PlayNow with the same item and source. Only for a caller allowed to control that session (0.5.1.0, in stage 2 from 0.6.1.0) | MS-11 |
| Client compatibility filter | Api/ClientCompatFilter | IAsyncActionFilter added to MvcOptions, ILibraryManager | Fixes for other Jellyfin apps, chosen by the Jellyfin-Client name in the caller's token and only for this channel and its stations. GET Items with Recursive=true and ParentId the channel (Roku opening the channel) becomes non-recursive, so the top level shows folders only. POST Items/{id}/PlaybackInfo: for the Roku app, a station that isn't MP3 gets enableDirectPlay=false, so the server sends AAC the Roku player accepts; for the Android TV app, the station's media source is returned as a server file stream (Protocol File, IsRemote false), which the app keeps. GET Items/{id} for a station from the Roku app drops ParentId, so its player shows the station logo (0.8.4.4 and 0.8.4.5) | NF-C4, D26 |

### Why a sync worker

Reading ChannelManager in 10.11 and 12.4 shows that it copies most fields from a channel item only when the item is first created. Name, overview, genres, tags and date added are set once; the image is set only if the item has none; the homepage URL is never copied, and 12.4 doesn't store it at all; the saved media source is rewritten only when the item's DateModified moves forward. Without a worker, a renamed station, a new logo or a moved stream URL would not reach clients.

The worker runs one job at a time from a queue, collapses bursts (a save followed by a refresh becomes one run), and does four things:

1. Bump the channel's DataVersion, which changes the folder of Jellyfin's 3-hour channel cache, so the next read goes to the plugin.
2. Call IChannelManager.GetChannelItemsInternal for the channel root and each folder. Jellyfin then creates new items, deletes items the plugin no longer returns, and rewrites media sources for items whose DateModified moved.
3. Query the channel's saved items with ILibraryManager.GetItemList (filter ChannelIds) and, matching on ExternalId, set Name, Overview, Genres, Tags, ForcedSortName and the Primary image where they differ, then save with UpdateToRepositoryAsync.
4. For items that were just created, call BaseItem.ReattachUserDataAsync so a station that was hidden and comes back gets its favourite and play count back.

Since stage 2 the worker also runs once about 20 seconds after the server starts, so a plugin update that changes the folders is applied, and favourites are put back, before anyone browses. If an item it expects is still missing after the reads, which happens when Jellyfin's 3-hour cache still holds that item's folder, it gives the channel's cache key a new value and reads again. After a run in which Jellyfin made or moved items, it looks again 10 and 60 seconds later, because Jellyfin's background metadata refresh of a new item can save over the sort name the worker just set.

### Channel item IDs

Jellyfin turns each channel item's Id string into its library item ID by hashing it with the channel name, so the strings below must never change for a given station, and the channel must always be named Internet Radio.

| Item | Channel item Id | Notes |
| --- | --- | --- |
| All stations folder | all | Always first (ForcedSortName 0); group folders sort with 1 and the group's place in five digits, stations with 2 and their place in the list |
| Group folder | g:{groupId} | Group GUID, so renaming a group keeps its ID |
| Station in All stations | s:{stationId} | The station's main item: Latest row, favourites, play count |
| Station in a group folder | s:{stationId}:g:{groupId} | A second item for the same station |

A station that sits in a group therefore appears as two library items. One item in two folders does not work in 10.11 or 12.4: ChannelManager stores a single parent per item and moves it on every fresh read, so with the cache in place the station would vanish from whichever folder was read first. The cost is that a favourite set in a group folder is separate from one set in All stations, and that the Latest row can show both copies; the copies get an old date added (January 1, 2000) so they sort after every main item. With the All stations folder hidden (ShowAllStationsFolder off) there are no copies: each main item s:{stationId} sits in its group's folder, or at the channel root after the folders when it has no group, so turning the setting off or on moves main items and keeps their favourites. A group with no shown stations gets no folder.

### Play-time check

InternetRadioChannel implements IRequiresMediaInfoCallback, but GetChannelItemMediaInfo returns no sources. In 10.11 and 12.4 the server lists saved sources first and callback sources second, and every client picks the first, so a fresh source from the callback would never play; it would only add a second version to the item.

Instead the callback is a cheap trigger. If the station's last check is older than 30 minutes, or was for another address or user agent, it hands the station to the check queue and returns at once, so pressing play never waits on a slow station (NF-P2). If the resolved URL or stream values change, ModifiedUtc moves and the channel update rewrites the saved source, so the next play uses the new URL; an unchanged result is saved without a channel update (test build 0.8.0.0). Jellyfin caches the callback's answer for 5 minutes per item, which also caps how often a station is re-checked.

### Admin API and settings page

The settings page talks only to the plugin's own endpoints under /InternetRadio, through the dashboard's ApiClient, which sends the admin's token. Every endpoint except the image one requires the RequiresElevation policy (NF-S3).

| Endpoint | Body or result | Requirements |
| --- | --- | --- |
| GET /InternetRadio/Stations | Groups, stations, settings, each station's check results, and CheckingIds: the stations whose stream check is still queued or running (test build 0.7.0.0); HideUnavailableStations, and Refreshing: whether the refresh task is running (0.8.0.0) | SL-2, NF-E4 |
| PUT /InternetRadio/Stations | Whole list and settings, with the Revision the page loaded; returns per-field errors (400), including a new or changed address whose check refused it as HLS the plugin can't play (RS-2, 0.8.0.0), a conflict (409) when the list changed since the page loaded, or the saved list | SL-2, SL-3, SL-9, SL-10 |
| POST /InternetRadio/Stations/Test | One URL and optional user agent; checks it without saving and returns Ok, Problem, Format, HlsCodec (the audio inside HLS, from 0.8.3.0), SampleRate, Bitrate, Channels, ContentType, ResolvedUrl (the stream a playlist lists, or the best HLS variant) and FinalUrl (after redirects); 400 for an address that isn't http or https (test build 0.8.0.0) | SL-8 |
| POST /InternetRadio/Import | A station file, M3U or PLS text (read in the browser, at most 1 MB), with the mode (add or replace); pasted URLs (SL-4) and a URL to fetch aren't in stage 3. Tells a station file from M3U or PLS by its content and returns a preview with the list's Revision: stations to add or change, duplicates, new folders, stations Replace would remove, a change to the All stations setting, and skipped entries with the reason and place in the file. Saves nothing | SL-4 to SL-6, SL-11, SL-13 to SL-15, NF-E3, NF-S5 |
| GET /InternetRadio/Export | With format=stations, the list as a station file (SL-11); with format=m3u, an M3U file with #EXTINF, tvg-logo and group-title | SL-7 |
| POST /InternetRadio/Import/Apply | The same text and mode as the preview, with the Revision the preview returned. The server reads the file again rather than keeping previews, saves it as one change, starts a sync and queues the checks; 409 when the list changed since the preview | SL-14 to SL-16 |
| GET /InternetRadio/Images/Station | The plugin's radio picture (station.png, PNG), for the logo preview in the station form; administrators only, like the other endpoints (0.8.2.0) | IM-5 |
| GET /InternetRadio/StarterStations | The built-in starter station file, for Load starter stations and as a download to copy and edit | SL-12, SL-13 |
| GET /InternetRadio/Catalogue/Search | Name, country code and tag; returns up to 50 Radio Browser stations with name, stream address, logo, homepage, tags, country, codec, bitrate, HLS and last-check flags, and why it can't be added if the plugin can't play it (D18); 400 for an empty or bad search, 502 when no catalogue server answers | SL-2 |
| GET /InternetRadio/Catalogue/Countries | The countries Radio Browser has stations for, with code, name and station count, by name; fills the search's Country list (D18) | SL-2 |
| POST /InternetRadio/Refresh | Queues the refresh task now and returns 204; the page polls GET /InternetRadio/Stations while Refreshing is true (test build 0.8.0.0) | RF-2 |
| GET /InternetRadio/Images/{name} | station.png, folder.png or channel.png from embedded resources; anonymous and cacheable | IM-2, IM-4 |

The page is one embedded HTML file and one embedded script, written in plain JavaScript with the dashboard's existing emby-\* form elements, as in the template. It has four areas: Stations (by folder, with up and down buttons for order and a last-check column), Folders, Station files, and Settings. All text from stations and imports is set with textContent, never innerHTML (NF-S6). Import is two steps: the server parses and returns a preview, and nothing is added until the admin confirms. From stage 3 (D21) the Station files area has Load starter stations, Choose file (a station file, M3U or PLS), a choice of Add to my stations or Replace my stations, Download starter file, Export station file and Export M3U; Replace asks first, naming how many stations it removes. While the list is empty, the Stations area shows Load starter stations too (SL-12). Load starter stations fetches the file's text from GET /InternetRadio/StarterStations and sends it like a chosen file. While checks run, the page reads the list again every 3 seconds and shows Checking the stream on those stations. From 0.8.2.0 the station form shows the picture the station will have under the logo address (IM-5): the browser loads the logo address itself, half a second after typing stops, with no referrer, and shows its size; with no address, or one that doesn't load, it shows the radio picture from GET /InternetRadio/Images/Station, fetched once with the page's sign-in and kept as a blob address.

## Jellyfin interfaces

The plugin uses only public types from the Jellyfin.Controller, Jellyfin.Model and Jellyfin.Common packages (NF-C2). The table lists each one with what the 10.11 source shows about it, rechecked at 12.4; paths are in the [jellyfin repository](https://github.com/jellyfin/jellyfin/tree/release-10.11.z), branch release-10.11.z.

| Type | Source file | Used by | What the source shows (10.11, rechecked at 12.4) |
| --- | --- | --- | --- |
| [IChannel](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/MediaBrowser.Controller/Channels/IChannel.cs) | MediaBrowser.Controller/Channels/IChannel.cs | Channel | Name, Description, DataVersion, HomePageUrl, ParentalRating, GetChannelFeatures, IsEnabledFor, GetChannelItems, GetChannelImage, GetSupportedChannelImages. ChannelManager receives channels as IEnumerable\<IChannel> from dependency injection, so the plugin must register its channel there. |
| [ChannelManager](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/src/Jellyfin.LiveTv/Channels/ChannelManager.cs) (server class, read only) | src/Jellyfin.LiveTv/Channels/ChannelManager.cs | Sync worker design | Item ID = hash of channel item Id + channel name; 3-hour folder cache keyed by DataVersion and IHasCacheKey; items not returned are deleted; most fields set only on creation; saved sources in channelmediasourceinfos.json rewritten when DateModified moves forward; the "livestream" tag added when IsLiveStream is true. |
| [ChannelItemInfo](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/MediaBrowser.Controller/Channels/ChannelItemInfo.cs), ChannelItemResult, InternalChannelItemQuery, InternalChannelFeatures | MediaBrowser.Controller/Channels/ | Channel | Folder items use Type Folder and FolderType Container (the only folder kind whose name ChannelManager updates). Station items use Type Media, MediaType Audio, ContentType Song, which makes them Audio library items. |
| [ISupportsLatestMedia](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/MediaBrowser.Controller/Channels/ISupportsLatestMedia.cs) | MediaBrowser.Controller/Channels/ISupportsLatestMedia.cs | Channel | Works as a marker: the Latest row is a library query over the channel's non-folder items sorted by date added, after ChannelManager re-reads the root and one level of folders. Its GetLatestMedia method is never called, so the plugin returns an empty list (CH-10). |
| [IRequiresMediaInfoCallback](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/MediaBrowser.Controller/Channels/IRequiresMediaInfoCallback.cs) | MediaBrowser.Controller/Channels/ | Channel | Called on every playback-info request, answer cached 5 minutes per item; sources it returns are listed after the saved ones. Used here as the play-time check trigger. |
| IHasCacheKey | MediaBrowser.Controller/Channels/IHasCacheKey.cs | Channel | Adds a string to the folder cache key; returns the list revision (CH-1). DataVersion already does the same job, so this is belt and braces. |
| [MediaSourceInfo](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/MediaBrowser.Model/Dto/MediaSourceInfo.cs), MediaStream | MediaBrowser.Model/Dto/, MediaBrowser.Model/Entities/ | Channel | Fields set per MS-1 to MS-10. SupportsProbing defaults to true, so the plugin sets it false when the codec is known. Id is left empty (MS-10): Jellyfin 12 drops a saved source whose GUID-shaped Id isn't the item's own. |
| [IMediaSourceManager](https://github.com/jellyfin/jellyfin/blob/release-10.11.z/Emby.Server.Implementations/Library/MediaSourceManager.cs) (server behaviour) | Emby.Server.Implementations/Library/MediaSourceManager.cs | Design only | Saved sources come first in playback info, then callback sources; sorting keeps that order for equal sources. In 12.4 the source carrying the item's ID sorts first. |
| ILibraryManager, BaseItem | MediaBrowser.Controller/Library/, MediaBrowser.Controller/Entities/BaseItem.cs | Sync worker | GetItemList with InternalItemsQuery.ChannelIds; BaseItem.Name, Overview, Genres, Tags, ForcedSortName, SetImagePath, UpdateToRepositoryAsync, ReattachUserDataAsync. |
| IChannelManager | MediaBrowser.Controller/Channels/IChannelManager.cs | Sync worker | GetChannelItemsInternal(query with ChannelIds and ParentId) re-reads a folder and saves its items. |
| BasePlugin\<T>, BasePluginConfiguration | MediaBrowser.Common/Plugins/ | Plugin entry | Configuration saved as XML in the plugin configurations folder; UpdateConfiguration raises ConfigurationChanged. |
| IHasWebPages, PluginPageInfo | MediaBrowser.Model/Plugins/ | Plugin entry | Name, EmbeddedResourcePath, EnableInMainMenu (left false, D10). |
| IPluginServiceRegistrator | MediaBrowser.Controller/Plugins/ | Service registration | RegisterServices(IServiceCollection, IServerApplicationHost), run once at start-up. |
| IScheduledTask, TaskTriggerInfo | MediaBrowser.Model/Tasks/ | Refresh task | Found by the server automatically; default trigger daily at 4:00 (RF-2). |
| IServerApplicationHost | MediaBrowser.Controller/IServerApplicationHost.cs | Channel | GetApiUrlForLocalAccess gives the server's own address for built-in image URLs. |
| DynamicImageResponse | MediaBrowser.Controller/Providers/ | Channel | GetChannelImage returns the embedded 16:9 PNG as a stream (IM-3). |
| Policies.RequiresElevation | MediaBrowser.Common/Api/Policies.cs | Admin API | Admin-only authorization for every endpoint except built-in images (NF-S3). |
| IHttpClientFactory, ILogger\<T> | Microsoft.Extensions (shipped with the server) | Resolver, all | Named client with automatic redirects off, so the resolver can check every hop's scheme (NF-S2). |

Two interfaces are deliberately left out. ISupportsMediaProbe would make Jellyfin probe stations with ffprobe, which an endless stream doesn't need. IDisableMediaSourceDisplay would hide the version picker, but with one source per item there is nothing to hide, and in 10.11 and 12.4 it also switches on every metadata and image fetcher for the channel's items, including online music lookups.

### Jellyfin 12 changes

The project owner moved the server to Jellyfin 12.4 and chose on December 11, 2026 to target Jellyfin 12. Comparing tags v10.11.11 and v12.4 shows one change the plugin must handle, the media source ID.

- **Version names:** Jellyfin dropped the "10." prefix, so 10.11 was followed by 12.0; 12.4 came out on October 26, 2026. Plugins build for net10.0 against the Jellyfin.Controller and Jellyfin.Model 12.x packages.
- **Unchanged interfaces:** IChannel, ChannelItemInfo, MediaSourceInfo, InternalChannelFeatures, IRequiresMediaInfoCallback, ISupportsLatestMedia, IChannelManager, IPluginServiceRegistrator, IScheduledTask and BasePlugin are the same in 12.4.
- **Media source IDs:** since 12.0, playback info drops a saved source whose Id looks like a GUID unless it is the item's own ID or another library item. Since 12.1, ChannelManager gives an empty Id the item's ID. The plugin leaves Id empty (MS-10) and so needs 12.1 or later (targetAbi 12.1.0.0). Prototype 0.1.0.0 set its own GUID-shaped Id: on 12.4 its stations list but won't play.
- **Channel paging:** a Limit of 0 now means every item.
- **Audio .strm gap:** still there in 12.4; BaseItem.GetVersionInfo uses a .strm address only for video.
- **DLNA plugin:** version 14 is for 12.1 and later. Since version 12 it relays a passed-on remote stream without downloading it first, which ends the stall the 10.11 version had with live stations.
- **API sign-in header:** 12.4 refuses the old X-Emby-Token header; test scripts use the Authorization header.
- **Homepage:** 12.4 has no database column for an item's homepage and sends none to apps. The plugin shows it instead through an IExternalUrlProvider, which apps list as a Homepage link on the station's page (found in the stage 1 test).
- **Live audio and HLS:** the web client, which the Android app runs, starts audio with GET Audio/{id}/universal rather than playback info, and asks there for HLS when it can't play the station direct. For a stream with no end, 12.4 answers with a playlist that points at Audio/{id}/live.m3u8, a route that only exists for video, so the player stops with a fatal player error (found in the project owner's test of 0.4.0.0). The plugin's playback filter changes that ask to a plain HTTP stream of AAC or MP3 for station items, and drops HLS audio profiles from playback info requests too. 0.4.1.0 only covered playback info, which the app doesn't use for audio, so it still failed in the project owner's test; 0.4.2.0 covers the universal request.

### Other Jellyfin apps (D26)

The plugin was built for the web client, the Android app and DLNA. The project owner tried the Roku app 3.2.5 on a TCL TV on Dec 15, and reading the Roku and Android TV apps' code showed why some stations failed. The client compatibility filter (Api/ClientCompatFilter) works around each one inside the plugin; other apps get the same answers as before. Details and a test plan for each app are in [client-compatibility.md](client-compatibility.md).

- **Roku station list:** opening the channel asks for every item under it at once (Recursive=true), so all stations showed at the top level. The filter makes that one request non-recursive.
- **Roku AAC stations:** direct play tells the Roku player the stream's container, and it refuses aac (mp3 works). For a station that isn't MP3 the filter turns direct play off, and the server sends ADTS AAC, which plays. MP3 stations still play direct.
- **Roku player picture:** the player shows the parent folder's image when an item has a ParentId. The filter drops ParentId from a station's item for the Roku app, so the station logo shows.
- **Roku grid:** station tiles stay black because the Roku app's grid puts an address where it needs an image node, a bug in the app itself (also on its main branch). Folder names show only on the highlighted tile because of the app's Grid View Item Titles setting.
- **Android TV:** from 0.19 the app drops media sources that aren't local files. The filter returns a station's source as a server stream (Protocol File, IsRemote false), and the server converts it as for any file.
- **Other apps:** Swiftfin, Kodi, Finamp and Jellyfin Media Player are not tested; the doc lists what to try in each.

The project owner found every station plays on the Roku with 0.8.4.5 and asked to merge it to main, Dec 15.

## Data model and storage

The plugin keeps two files and nothing else of its own: the admin's list in the plugin's XML configuration, and what the plugin learns about each stream in a JSON state file. Jellyfin keeps the channel's library items, their saved media sources and user data itself.

| Store | Location (paths relative to the server's data directory) | Format | Written by | Rebuildable |
| --- | --- | --- | --- | --- |
| Configuration | plugins/configurations/Jellyfin.Plugin.InternetRadio.xml | XML via BasePlugin\<T>.SaveConfiguration | StationStore only | No: it is the admin's list (exported as a station file for backup, SL-7, SL-11) |
| State | None: dropped in 0.8.0.0, check results are kept with each station in the configuration | JSON (System.Text.Json), written to a temp file then renamed | nobody | Yes: the next refresh fills it again |
| Channel items | Jellyfin's library database, plus channelmediasourceinfos.json in each item's metadata folder | Jellyfin's own | Jellyfin, prompted by the channel and the sync worker | Yes: re-read from the channel |
| Channel item cache | cache/channels/{channelId}/{dataVersion hash}/ | Jellyfin's own JSON | Jellyfin | Yes: expires after 3 hours or on a DataVersion change |

Each store has a single writer holding a SemaphoreSlim, so a settings save and a running refresh never overwrite each other. Readers get an immutable snapshot, which lets the channel answer folder requests from memory in well under a second for 500 stations (NF-P1).

### Configuration (PluginConfiguration : BasePluginConfiguration)

The MVP's station fields stay as they are, with four additions and one change. Groups become objects with their own ID so that renaming a group keeps its folder's item ID (the settings page calls groups folders, D20, from 0.6.2.0; the stored settings, the API and item IDs keep the name group, so nothing moves on upgrade); stations gain AddedUtc for the Latest row, ModifiedUtc to push edits into saved sources, and Source and SourceRef so that Radio Browser stations can sit in the same list in version 1.1.

| Field | Type | Notes |
| --- | --- | --- |
| SchemaVersion | int | 1; lets later versions migrate the file |
| Revision | long | Raised on every save; feeds DataVersion and IHasCacheKey (SL-10) |
| Groups | list of GroupConfig | Id (GUID), Name (up to 100 characters), SortIndex. Replaces the MVP's list of group names |
| Stations | list of StationConfig | Below |
| ShowAllStationsFolder | bool, default true | CH-3 |
| HideUnavailableStations | bool, default true | RF-4; the Hide unavailable stations box in the Stream checks area |
| ShowNowPlaying | bool, default true | NP-6, D24; the Show the song in the Jellyfin apps box in the Now playing area (0.8.4.1). Off: the web script tag isn't added (so the cast player resync, NP-8, is off too), Current answers as for a non-station, and sessions get the station's name back |

The failure count (StationRules.FailuresBeforeUnavailable, 3), the check timeout (StreamProbe.Timeout, 10 seconds), the refresh task's parallel checks (RefreshStationsTask.MaxChecksAtOnce, 4) and the play-time recheck age (InternetRadioChannel.RecheckOnPlayAfter, 30 minutes) are constants, not settings (test build 0.8.0.0).

| StationConfig field | Type | Notes |
| --- | --- | --- |
| Id | GUID | Made on creation, never changes (CH-8) |
| Name | text, up to 200 characters | Required |
| StreamUrl | absolute http(s) URL | Required; as entered, may be a playlist or redirect |
| Format | empty (Auto), mp3, aac, vorbis, opus or hls (0.8.0.0) | New in stage 1: sets the media source's container and codec until the resolver finds them; Auto guesses from the last word of the address path, then from the stream check (CheckedFormat); a save is refused only when neither shows it (test build 0.7.0.0) |
| GroupId | GUID or empty | Replaces the MVP's Group text; empty means All stations only (CH-4) |
| Genres | list of text | Item genres |
| LogoUrl, HomepageUrl | absolute http(s) URL or empty | IM-1, CH-7 |
| Description | text | Item overview |
| Enabled | bool, default true | CH-6 |
| SortIndex | int | Order inside its group (CH-5) |
| UserAgent | text or empty | Sent when resolving and as RequiredHttpHeaders (MS-9) |
| PlayThroughServer | bool, default false | Q4: SupportsDirectPlay off, so every player gets the station through the server |
| AddedUtc | UTC date and time | New: item date added, drives the Latest row (CH-10) |
| ModifiedUtc | UTC date and time | New: set on every edit; feeds the channel item's DateModified |
| Source, SourceRef | Manual, Import or RadioBrowser; text | New: version 1 writes Manual or Import; version 1.1 stores the catalogue's station UUID in SourceRef |
| CheckedFor, CheckedUtc, CheckProblem, CheckedFormat, HlsCodec (0.8.3.0), SampleRate, Bitrate, Channels | text, UTC date and time, numbers | Stream check results (D17); written only by the server, values the page sends are ignored |
| ResolvedUrl | URL or empty | RS-1 and RS-2 result: the stream a playlist lists, or the best HLS variant; the media source path (MS-2) (0.8.0.0) |
| FailedChecks | int | Daily check failures in a row; 3 marks the station unavailable (RF-4); reset by any check that works and by a new address (0.8.0.0) |

### Check results (kept on each station)

There is no separate state file. The planned StationStateStore and state.json were dropped: the check results, ResolvedUrl and FailedChecks are StationConfig fields (above), saved in the plugin configuration by Plugin.SaveCheckResults, which doesn't raise Revision. It moves ModifiedUtc, and so updates the channel, only when the stream values, the problem or the unavailable state change. A failed check keeps the last good ResolvedUrl and stream values (test build 0.8.0.0). An HLS station whose check for its current address failed with no format found is refused (StationRules.IsRefusedHls) and stays out of the channel.

### How the stores map to what clients see

- Folder list: All stations (if shown), then groups by SortIndex, each with the built-in folder image (IM-4) and ForcedSortName set by the sync worker so the order holds whatever sort the client asks for (CH-3, D11).
- Station item: name, description, genres and tags from configuration; DateCreated from AddedUtc; DateModified = ModifiedUtc, which a changed check result also moves; image from LogoUrl, or the built-in station image (IM-1, IM-2). Jellyfin downloads the logo the first time a client shows the item (in 12.4 the image endpoint calls LibraryManager.ConvertImageToLocal) and serves its stored copy after that, so the apps and Sonos never load the station's link, and a stored logo survives the link breaking. A changed LogoUrl reaches the stored image only through the sync worker (IM-1).
- Station media source: the ResolvedUrl from the last good check of the current address, or the entered URL when there is none; container and codec from the station's format, with the checked sample rate, bitrate and channels when the check found that format.

## Key flows

Only the refresh task, the Test button, imports and the play-time check touch the network; browsing and pressing play are served from the stores.

### Save the station list (SL-2 to SL-10)

1. The settings page sends the whole list to PUT /InternetRadio/Stations.
2. StationStore validates it: required fields, http(s) only (NF-S1), lengths, known group IDs. Errors come back per field and nothing is saved.
3. New stations and groups get GUIDs, AddedUtc and ModifiedUtc; edited stations get a new ModifiedUtc; Revision goes up; the configuration is saved.
4. The store queues a resolve of new and changed stations and a sync run. The page shows Saved at once and updates the check column as results arrive.
5. The sync worker resolves those stations (HLS ones it can't play are flagged and kept out), bumps DataVersion, re-reads the channel's folders and corrects names, images and sort order. Clients see the change on their next folder load (AT-2).

The stock Plugins configuration endpoint still works for scripts; Plugin listens to ConfigurationChanged and gives new stations their IDs, raises Revision and starts the same sync; only the admin API refuses invalid entries, so the two paths can't drift.

### Load a station file (SL-11 to SL-16, stage 3, D21)

1. The page reads the chosen file in the browser (at most 1 MB), or fetches the starter file from GET /InternetRadio/StarterStations, and sends its text with the mode, add or replace, to POST /InternetRadio/Import.
2. StationFileReader, or PlaylistParser for M3U and PLS, reads it without touching the network; UrlPolicy skips entries that aren't absolute http or https. StationImporter matches it against the current list: duplicates by normalised address (SL-6), folders by name ignoring case, and for Replace the stations to keep (same address) and to remove. In 0.7.0.0, entries for HLS streams and playlist addresses were skipped with a reason; from 0.8.0.0 they load, and their check resolves them. The preview comes back with the list's Revision.
3. The admin confirms, and the page sends the same text, mode and Revision to POST /InternetRadio/Import/Apply. The server reads the file again and answers 409 if the list changed since the preview.
4. StationStore applies it as one save: new stations and folders get GUIDs, AddedUtc and ModifiedUtc; kept stations keep their IDs, so favourites stay (CH-8); Source is RadioBrowser with the catalogue UUID as SourceRef when the file gives a radioBrowserId, otherwise Import; Revision goes up and the sync worker runs, so the stations show at once.
5. The store hands the added and changed stations to the check queue, which runs the stream check six at a time, at most 10 seconds each, and saves each result as the on-save check does (D17). The page polls GET /InternetRadio/Stations and shows Checking until each result arrives. A station whose format the file doesn't give and the address doesn't show stays out of the channel until its check finds one. StationCheckQueue is a hosted background service. It saves results in batches under the station lock without raising Revision, and moves ModifiedUtc only when the stream values or the problem change, so a page left open can still save. PUT /InternetRadio/Stations skips a station still queued with the same address and user agent.

Unlike PUT /InternetRadio/Stations, a load doesn't check streams before saving, because a file of a few hundred stations would hold the request for minutes.

### Browse (CH-3 to CH-7, NF-P1)

1. The client opens the channel or a folder; Jellyfin calls GetChannelItems with the folder's Id, or none for the root, unless its cache for the current DataVersion is still fresh.
2. The channel reads the two snapshots and returns folders or stations: enabled, not HLS that the check refused, and not unavailable when HideUnavailableStations is on.
3. Each station item carries its media source (built by ChannelItemFactory), its image URL and its dates. Jellyfin saves new items and their sources, and deletes items that are no longer returned.

### Play on the web client or Android (NF-P2, NF-P4)

1. The client asks for playback info. Jellyfin returns the station's saved media source and calls the channel's callback, which may start a background re-check and returns nothing.
2. The web client, which the Android app also runs, plays a remote http(s) source with no required headers straight from the station URL. Stations with a UserAgent set carry RequiredHttpHeaders, which makes the client play through the server's /Audio/{id}/stream endpoint instead. Stations set to Play through server (Q4) have SupportsDirectPlay off and go the same way; over DLNA they reach the Sonos S1 as FLAC converted by the server, because FLAC is the only conversion the Sonos profile offers. (Corrected Dec 12: an earlier check said MP3, but it didn't use the Sonos profile.) In the web and Android apps the playback filter keeps them off HLS, so they get a plain HTTP stream of AAC; on the test server sound starts after about 10 seconds while Jellyfin's ffmpeg reads the start of the stream. Stations passed straight through reach the Sonos as they are only once their stream has been checked: the Sonos profile passes AAC and MP3 through only when the sample rate and bitrate are known. From 0.4.4.0 saving a station checks its stream (D17); an unchecked station, or one whose check failed, still reaches the Sonos as FLAC. Confirmed on the project owner's Sonos S1 on Dec 12: after one save every station's check worked, and FIP reached the Sonos as AAC.
3. No ffmpeg runs in either case, because the source is direct play.

### Cast to Sonos S1 through the DLNA plugin (G2, MS-1)

1. The user picks the Sonos zone in Play On. The DLNA plugin reads the item's saved media sources and builds a stream URL on the Jellyfin server for the Sonos.
2. The Sonos pulls audio from Jellyfin, and Jellyfin relays the station stream from the saved path. Whether Sonos S1 accepts that relay for an endless stream is risk R1, the first thing the prototype must test. The DLNA plugin for 10.11 (version 11) waited for a passed-on stream to end, so a live station never started; version 12 and later, for Jellyfin 12, relay it at once (checked on 12.4 with version 14). In the project owner's test on December 11, all four prototype stations played on a Sonos S1 speaker this way.
3. Disconnect in the app's Play On menu doesn't stop the Sonos and doesn't move playback to the phone. The web client offers to end a remote session only when the device reports an end-session command, and the DLNA plugin can't report one because the server has no such command, so the web client only hands control back to the phone and leaves the Sonos playing; pressing Stop before disconnecting stops it. This is the same for any music cast over DLNA, not something the plugin can change; a fix would be mainly in the web client, and the doc Issues to raise with the Jellyfin DLNA plugin has the details (found in the project owner's test, Dec 12).

### Refresh task (RF-1 to RF-6)

1. RefreshStationsTask (key InternetRadioRefreshStations, category Internet Radio, daily at 4:00) takes a snapshot of enabled stations and checks them with StreamProbe, four at a time, each with its own 10-second timeout and the task's cancellation. POST /InternetRadio/Refresh queues the same task through ITaskManager.
2. The results are saved together, in a finally block so a cancelled run keeps what it checked, with Plugin.SaveCheckResults(daily: true): a check that works resets FailedChecks; a failure increments it, and 3 makes the station unavailable; a failure keeps the last good values.
3. Progress is reported per station, and the log line gives how many were checked, failed and are unavailable. If anything visible changed, the save goes through UpdateConfiguration, which raises ConfigurationChanged and one channel sync; otherwise it is saved without a sync (test build 0.8.0.0).

### Latest row on Home (CH-10, D8)

1. Home asks for the latest items of each user view, including the channel. Because the channel implements ISupportsLatestMedia, ChannelManager re-reads the root and each folder (served from cache when fresh) and then queries the channel's audio items by date added, newest first.
2. Main station items carry AddedUtc as date added; group copies carry January 1, 2000, so they come last.
3. A station hidden as unavailable and later shown again is a new item to Jellyfin; it keeps its original AddedUtc, so it doesn't jump to the front of the row. The Jellyfin client titles the row Recently Added in Internet Radio from its own words and the channel's name; the plugin sets only the name.

## Third-party libraries and code

Version 1 ships no third-party runtime library: everything it needs at run time is already loaded by the Jellyfin server, so the install stays one DLL. The playlist parsers and stream sniffer are small enough to write and unit test in the plugin.

### Packages

| Package | Version | Licence | Use | Shipped in the DLL folder |
| --- | --- | --- | --- | --- |
| Jellyfin.Controller, Jellyfin.Model | 12.1.0, runtime assets excluded | GPL-2.0 (the server's licence) | Compile against the server's public types | No, the server provides them |
| Microsoft.Extensions.Http, Microsoft.AspNetCore.App (framework reference) | as shipped with .NET 10 | MIT | IHttpClientFactory, controllers | No, the server provides them |
| StyleCop.Analyzers, SerilogAnalyzer, SmartAnalyzers.MultithreadingAnalyzer | as in the template | MIT or Apache-2.0 | Code style and logging checks at build time | No, build only |
| xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk | current stable | Apache-2.0 or MIT | Unit tests (NF-G3) | No, test project only |
| RichardSzalay.MockHttp | current stable | MIT | Fake HTTP responses for resolver tests: redirects, playlists, stream bytes | No, test project only |

FluentAssertions is left out on purpose: version 8 moved to a paid licence, and xunit's own Assert is enough.

### Code written for the plugin

- PlaylistParser: PLS (\[playlistN\] File, Title, Length entries) and M3U or M3U8 (#EXTM3U, #EXTINF with tvg-logo and group-title attributes, comments, relative URLs resolved against the playlist URL). Reports skipped lines with numbers (NF-E3). HLS detection: #EXT-X-TARGETDURATION, #EXT-X-STREAM-INF, #EXT-X-MEDIA-SEQUENCE, or #EXTINF entries whose targets end in .ts, .aac or .m4s (RS-2).
- AudioFrameReader: reads at most 128 KB (RS-6) and identifies MP3 by eight matching frames (bitrate, sample rate and channels from the frame headers), AAC by the ADTS header (sample rate index, channel configuration), and Ogg by the OggS page with a Vorbis or Opus identification header. The icy-br or ice-audio-info header gives the bitrate when sent.
- StreamProbe (the resolver, as built in 0.8.0.0): opens the address on Jellyfin's default named HttpClient, which follows redirects, with the station's UserAgent if set, otherwise a plugin user agent, and a 10-second timeout. A text answer is read as a playlist (StreamPlaylist: PLS, M3U, ASX, XSPF, at most 256 KB) and its first stream entry is followed, up to 3 playlists deep; a web page, an empty playlist or a loop fails with a message. An HLS playlist goes to HlsPlaylist, which picks the highest-bandwidth variant whose CODECS are AAC, MP3 or not given (a code it doesn't know counts as not given from 0.8.1.0; Opus, Vorbis, AC-3, E-AC-3, AC-4, ALAC and DTS count as audio it can't play). From 0.8.3.0 FLAC variants count too (D22), after AAC and MP3 ones, which are lighter for the server to convert, and before ones with no CODECS; refuses SAMPLE-AES or a non-identity KEYFORMAT as DRM, and reads the first segment; SegmentAudio finds the audio in MPEG-TS or packed audio segments (fMP4 gives the format but no rates; from 0.8.1.0 an fMP4 section may start with an emsg, prft, free, skip or mdat box; from 0.8.3.0 a fLaC entry in fMP4 is FLAC). The HLS check returns the codec inside the stream as HlsCodec (aac, mp3 or flac), which StationConfig.HlsCodec keeps and ChannelItemFactory gives as the source's audio codec, so the server converts from the right one. It returns a StreamCheck and never throws for station problems (NF-E1).
- UrlPolicy: absolute http or https only, on entry, import and every redirect (NF-S1, NF-S2); a redaction helper that logs scheme, host and path without the query string (NF-L2). Private addresses are allowed (NF-S4).
- Import and export: StationFileReader and StationFileWriter for the station file (System.Text.Json, no extra package; fields it doesn't know are ignored, a higher version is refused), and StationImporter, which turns station file or parser output into a preview and an applied list: duplicates on the normalised URL (SL-6), folders by name, Replace keeping the IDs of matched stations (SL-15). It writes M3U for export too. The starter file is an embedded resource, Defaults/starter-stations.json, read with the same reader.

### Artwork

Three PNGs ship as embedded resources: the 16:9 channel image (a cartoon radio with an antenna and the words Internet Radio, IM-3), a square station image (IM-2) and a folder image (IM-4). They were drawn for the project on December 11, 2026 (Q3): channel.png is 1280 × 720, station.png and folder.png are 512 × 512, and editable SVG sources sit beside them in the project folder jellyfin-internet-radio/images. Jellyfin 10.11 shows square images on square cards and 16:9 images on wide cards, so none is cropped. The plugin zip also carries channel.png as thumb.png beside the DLL, named in meta.json's imagePath, so Dashboard > Plugins shows it on the plugin's card instead of a puzzle piece (0.4.3.0).

### Code taken from elsewhere

The project skeleton, build.yaml, analyzer settings and the settings-page pattern come from [jellyfin-plugin-template](https://github.com/jellyfin/jellyfin-plugin-template) (GPL-3.0). No code is taken from any other plugin.

## Room for version 1.1 and version 2

Version 1 leaves three seams so the Radio Browser catalogue and, in stage 3, HLS stations can be added without changing stored data or item IDs: a folder-provider list inside the channel, the Source and SourceRef fields on stations, and the Format field on the station.

### Folder providers inside the channel

InternetRadioChannel doesn't build folders itself; it asks a list of IFolderProvider objects (an interface inside the plugin). Version 1 has one, StationListFolders, which owns the folder Ids all, g:… and s:…. Each provider owns an Id prefix, so the channel routes a folder request by prefix.

### Radio Browser catalogue (version 1.1, D1)

- A second provider, CatalogueFolders, adds one root folder, Browse catalogue, with sub-folders such as By country, By language, By tag and Most voted. Its Ids start with rb:, and stations use the catalogue's station UUID, so their item IDs stay stable.
- All catalogue folders sit under that one root folder on purpose. The Latest row makes ChannelManager re-read the root and one level of folders on each Home load; keeping the catalogue one level down means Home never triggers a catalogue request.
- A CatalogueClient picks a server from the catalogue's published server list, sends a descriptive user agent as the catalogue asks, caches answers (folders for a day, station pages for an hour), and pages with the channel query's StartIndex and Limit.
- Moved into version 1 by D18 (project owner, Dec 12) and built before stage 2: the settings page gains a Find a station search, by name, country or tag, through a new admin endpoint, GET /InternetRadio/Catalogue/Search, which the server answers with CatalogueClient. Each result shows the name, logo, country, codec and bitrate, and marks HLS stations and ones whose last catalogue check failed. Add fills in the station form with the name, url\_resolved as the stream address, favicon as the logo, the homepage, and the tags as genre tags; the admin picks the folder and saves, and the stream check (D17) runs. The station is kept with Source = RadioBrowser and SourceRef = its UUID, so it behaves like any other station and survives the catalogue going away. The catalogue folders stay in version 1.1.
- How test build 0.5.0.0 (Dec 12) does the search: CatalogueClient finds the catalogue's servers by looking up all.api.radio-browser.info and naming each address it gives, as the catalogue asks, with de1, de2 and fi1 as fallbacks. It tries up to three servers, 10 seconds each, and names itself as Jellyfin-InternetRadio/\<version>. A search asks for 50 stations, most-voted first, broken ones included; answers are kept for an hour, and the country list (GET /InternetRadio/Catalogue/Countries) for a day.
- What a result carries: addresses that aren't http or https are dropped, url stands in when url\_resolved is empty, and the first five tags become genres. The codec gives the stream format (MP3; AAC or AAC+; Ogg Vorbis; Opus), and the form leaves the format on its guess when the address shows the same one. Other codecs, such as FLAC, say why and can't be added. From 0.8.0.0 HLS results can be added; from 0.8.1.0 one is refused only when its codec names audio the plugin can't play (FLAC, Opus, Vorbis, AC-3, ALAC, DTS), so the MP4 that Radio Browser gives SomaFM's AAC HLS streams passes and the check on save decides. From 0.8.3.0 FLAC is no longer refused (D22). A result already in the list is marked, and stations added from it show From Radio Browser in the list.
- Logos in the search results load straight from each station's site in the admin's browser; logos in the apps come from Jellyfin's stored copy (IM-1). The click count isn't sent yet. For testing, the INTERNETRADIO\_CATALOGUE\_URL environment variable points the plugin at a stand-in catalogue (tools/fakecatalogue.py in the repo).
- The play-time callback can send the catalogue's click count for catalogue stations, which the catalogue asks clients to do.

### HLS stations (stage 3, D19)

- Moved from version 2 into stage 3 of version 1 by D19 (project owner, Dec 12). Built in test build 0.8.0.0 (Dec 13).
- Stage 3 adds Format = Hls. The settings page offers it, and the address guess picks it for addresses ending in .m3u8. ChannelItemFactory then builds a source with Container hls, SupportsDirectPlay false, SupportsDirectStream false (remux off) and SupportsTranscoding true, so Jellyfin's own ffmpeg converts every play: AAC to the web and Android apps, FLAC to Sonos S1. Remux has to be off too, or Jellyfin offers Sonos a remux that breaks (the playlist text, or MP3 in MPEG-TS). No stored data changes.
- The stream check treats a playlist with #EXT-X tags as HLS. For a multi-variant (master) playlist it reads the variants and their codecs and keeps the address of the highest-bitrate audio variant in the check results, while the station keeps its own address; otherwise ffmpeg plays the first variant listed, which may be the lowest. It refuses HLS that isn't AAC, MP3 or FLAC audio (FLAC from 0.8.3.0, D22), or that is DRM-protected. The settings page ticks and greys out Play through server for an HLS station (D23). The media source path is the best variant's address (ResolvedUrl), so for a station whose variant addresses carry an expiring token, the daily and play-time checks fetch a fresh one.
- Radio Browser search lets results marked HLS be added, with the format set to HLS. The playback filter already keeps the apps on plain HTTP AAC and works for HLS stations unchanged.
- Cost: one ffmpeg per listener, as for any Play through server station; about 7% of one CPU core for AAC and under 1% for FLAC on the test server. HLS stations run about 20 to 30 seconds behind live, as is usual for HLS.
- A Phase 2 relay endpoint that re-encodes for Sonos fits the same seam: the factory would point the source at the plugin's endpoint instead of the station.

### Now-playing artist and song (D16, D24, test build 0.8.4.1)

The project owner decided on Dec 12 to show the current artist and song in the Jellyfin apps (Android app and web) and on Sonos, after version 1 (D16). Nothing in Jellyfin 12 does this on its own: the apps' plain request to a station drops ICY titles, and ffmpeg drops them on the through-server path. On Dec 14 the project owner asked for the song display in the main plugin (D24), after the test plugin Internet Radio Now Playing 0.3.0.0 worked at home on Android and web, also while casting to Sonos.

- **Where the song comes from:** the server reads it, never the app. Radio France stations (FIP and its sister stations, France Inter, France Info) use Radio France's now-playing address; SomaFM stations use SomaFM's song list; every other station has its ICY titles read from the stream over one extra connection, whether the station plays direct, through the server or as HLS with an ICY source. Stations that send no song (speech stations, a show name only) keep showing their name.
- **Web and Android apps:** the web player script asks GET /InternetRadio/NowPlaying/Current?itemId= (signed-in users) every 15 seconds while the app's own player plays a station, and sets the player's title to the song, the artist line to "Artist · Station" and the album to the station. The script finds the web client's playback manager by watching its events, so it needs no change to jellyfin-web; if a later web client changes those events, the player shows the station's name as before.
- **While an app controls a Sonos:** the app shows what the server says the speaker's session is playing. The session song updater writes the song into that session's now-playing item every few seconds; Jellyfin keeps that item while the station stays the same, and the apps redraw when it changes. The library item is never changed.
- **On the Sonos app itself:** still the station's stream address (DLNA issue list, items 2 and 3). That needs a change in the DLNA plugin, which Jellyfin's maintainers would have to accept.
- **Cost:** one connection per playing station, about the station's own bitrate, and one small request per player every 15 seconds.

## Build, packaging and testing

The repository is a copy of jellyfin-plugin-template renamed to Jellyfin.Plugin.InternetRadio, with a test project beside it; dotnet build produces the one DLL that is installed.

```
Jellyfin.Plugin.InternetRadio.slnx
build.yaml                      name Internet Radio, new GUID, targetAbi 12.1.0.0, framework net10.0
Jellyfin.Plugin.InternetRadio/
  Plugin.cs, PluginServiceRegistrator.cs
  Configuration/                PluginConfiguration, StationConfig, GroupConfig, configPage.html, configPage.js
  Channel/                      InternetRadioChannel, ChannelItemFactory, IFolderProvider, StationListFolders
  Streams/                      StreamProbe, StreamPlaylist, HlsPlaylist, SegmentAudio, AudioFrameReader, StationCheckQueue
  Storage/                      StationStore, StationRules
  NowPlaying/                   IcyReader, RadioFranceReader, SomaFmReader, TitleParser, SongReader, SongTracker,
                                SessionSongUpdater, StationResolver, WebScriptFilter, now-playing.js (embedded)
  Sync/                         ChannelSyncService
  Tasks/                        RefreshStationsTask
  Api/                          InternetRadioController, InternetRadioImagesController, StationStreamFilter,
                                CastResumeFilter, ClientCompatFilter, DTOs
  Images/                       channel.png, station.png, folder.png (embedded)
Jellyfin.Plugin.InternetRadio.Tests/
  Resolving/, Import/, Channel/ (xunit, MockHttp)
```

- Project settings follow the template, moved to Jellyfin 12: net10.0, nullable on, warnings as errors, analyzers on, Jellyfin.Controller and Jellyfin.Model at 12.1.0 with ExcludeAssets runtime (NF-C1).
- Install for testing: add the plugin repository (manifest.json on main, D27) under Dashboard > Plugins > Repositories and install Internet Radio from the catalogue, or unpack a release zip into its own folder under plugins/ on the Docker test server, and restart (AT-1). The release workflow (.github/workflows/release.yaml) builds the zip with tools/package.sh, attaches it to the GitHub Release and adds the version, with its MD5 checksum, to manifest.json.
- Unit tests (NF-G3, AT-19): PLS, M3U and M3U8 parsing, HLS detection, the redirect loop and scheme refusal against MockHttp, MP3, ADTS and Ogg header parsing from small byte fixtures, the malformed-file report, duplicate detection, the station file reader (unknown fields, a higher version, missing names, bad schemes, unknown folders), Add and Replace matching, and ChannelItemFactory output (item Ids, media source fields) for given stores.
- Integration tests: the acceptance tests AT-1 to AT-18 run by hand on the Docker test server from the MVP test plan. Two scripted checks are worth adding: one that calls the server's PlaybackInfo endpoint for a station and checks the media source fields (AT-8), and one that renames a station and checks the item ID, favourite and name (AT-18).
- CI: the template's GitHub workflows (build, test, CodeQL) run unchanged on pull requests.

### Build stages

Version 1 is built in three stages, each ending in a test build (D15 in the MVP spec).

| Stage | What it adds | Test build |
| --- | --- | --- |
| 1 Station list | Settings page with add, edit, reorder, hide and remove; station store; GET and PUT /InternetRadio/Stations; station items with IDs s:{stationId}; sync worker; Format and Play through server fields; Homepage link; playback filter | 0.4.0.0, Dec 11; 0.4.1.0 and 0.4.2.0, Dec 12, fix Play through server in the apps; 0.4.3.0, Dec 12, plugin card picture; 0.4.4.0, Dec 12, stream check on save |
| 1b Radio Browser search | Find a station on the settings page; GET /InternetRadio/Catalogue/Search and CatalogueClient; Add fills in the station form (D18) | 0.5.0.0, Dec 12, built and checked against a stand-in catalogue; the project owner's at-home try worked (stations added from the search played); on main Dec 12 |
| 2 Groups | Groups and group folders, All stations and its setting, Latest row; folder editing and the Show folder filter on the settings page (called groups until 0.6.2.0); the sync worker's startup run, missing-item re-read and second look | 0.6.0.0, Dec 12, built and checked on a 12.4 test server; 0.6.1.0, Dec 12, adds the cast resume filter (Sonos pause fix, 0.5.1.0); the project owner's try at home worked (folders right in both builds, pause fix works on the Sonos in 0.5.1.0 and 0.6.1.0, hiding All stations works in 0.6.1.0); 0.6.2.0, Dec 12, calls groups folders on the settings page (D20); the project owner's try worked and it went to main, Dec 12 |
| 4 Now playing | Song readers, song tracker, web player script and session song updater; Show the song in the Jellyfin apps setting (D24) | 0.8.4.1, Dec 14: built from the test plugin Internet Radio Now Playing 0.3.0.0, which worked on the project owner's Android app and web player and while casting to Sonos; checked on the 12.4 test server |
| 4b Other Jellyfin apps | Client compatibility filter for the Roku and Android TV apps (D26) | 0.8.4.4, Dec 15: Roku station list and Android TV playback; 0.8.4.5, Dec 15: AAC stations play on the Roku and its player shows the station logo. The project owner's try: every station plays on the Roku; it went to main, Dec 15. Next build 0.8.4.6 |
| 4c Cast player resync | Remote player check in the web player script (NP-8, D28) | 0.8.4.7, Dec 19: checked against a stand-in for the web client's remote player (tools/castsync_script_test.js) and the client library's reconnect against the 12.4 test server; the project owner found the iPad app better with it |
| 3 Finish | Image endpoint and built-in images, resolver, Test button, refresh task, play-time check, HLS flag, HLS stations converted by the server (D19); station files: the starter list, loading a file with a preview, Add or Replace, exports and the check queue (D21) | 0.7.0.0, Dec 13: station files, the starter list, exports and the check queue, checked on a 12.4 test server; 0.8.0.0, Dec 13: HLS, playlist addresses, Test button, refresh task with Hide unavailable stations, play-time check, checked on the 12.4 test server; images were already in place from stages 1 and 2 |

Paste URLs (SL-4) is not in a stage yet. Station files, M3U and PLS import and the exports (SL-5 to SL-7, SL-11 to SL-16) come in stage 3 (D21, Q5 and Q6).

- **Carry-over from the prototype:** on first start, 0.4.0.0 reads a 0.3.0.0 station list from the old XML, gives each station a new GUID, keeps its format, and turns the old via-server setting into Play through server. The stations get new item IDs, so favourites and play counts on the test stations start fresh. A fresh install starts with an empty list.
- **Left for later stages:** Format comes from the admin until the resolver (stage 3) resolves playlists and HLS. Stream check on save (D17, 0.4.4.0): the settings page's PUT checks each new station, each station whose address or user agent changed, and each whose last check failed, at most six at once and for at most 10 seconds each, before the list is saved. StreamProbe opens the stream with the station's user agent and reads up to 128 KB; AudioFrameReader finds eight matching MP3 or ADTS frames, or an Ogg Vorbis or Opus header, and gives codec, sample rate and channels. Bitrate comes from the station's icy-br or ice-audio-info header when sent, otherwise from the frames. The station keeps CheckedFor (address and user agent), CheckedUtc, CheckProblem, CheckedFormat, SampleRate, Bitrate and Channels in the configuration; values the page sends are ignored. ChannelItemFactory puts them on the audio stream only when the check found the format the station is set to. New values move ModifiedUtc, so Jellyfin rewrites the saved stream. A failed check never blocks the save; the list shows the problem and the next save tries again. Saves through Jellyfin's own plugin configuration endpoint keep the last check while the address and user agent stay the same, and run no check.
- **Stage 1 tests:** tools/stationapi\_test.py checks validation, the 409 conflict, add, edit, reorder, hide, remove and playback info, including the web client's universal audio request and a playback info request with HLS first, against a running server; tools/settingspage\_test.js runs the settings page script in jsdom against the same server; tools/dlnatest.sh browses and streams over DLNA as a Sonos does; tools/package.sh builds the zip.
- **Stage 2 tests:** tools/groups\_test.py checks group validation, the folders and their order, the group copies, the Latest row, renaming and reordering groups, hiding and showing All stations with favourites kept, and removing a group; tools/settingspage\_test.js gained the group cases; tools/stationapi\_test.py reads the stations from the All stations folder. An upgrade from 0.5.0.0 kept item IDs and favourites. For 0.6.1.0, tools/castresume\_test.sh with the stand-in Sonos (tools/fakesonos.py) checked play after pause on a group copy played direct and on a Play through server station: both started again and the stand-in received audio.
- **Stage 3 tests (0.7.0.0):** tools/stationfiles\_test.py checks loading the starter file, the 409 on a stale preview, duplicates, M3U and PLS previews, the background check, both exports, an export loaded back with Replace keeping IDs, Add and Replace with folders, and eight kinds of bad file; tools/stationfilespage\_test.js runs the Station files area of the page script in jsdom.
- **Stage 3 tests (0.8.0.0):** tools/make\_hls\_fixtures.sh makes HLS test audio with ffmpeg (AAC at two bitrates, MP3, Opus, fMP4 and packed audio) and tools/hlssrv.py serves it as live sliding HLS, with master, DRM and AES-128 playlists and PLS, M3U, ASX, XSPF, redirect, empty, web page and loop playlists. tools/stage3\_test.py checks the Test endpoint on 19 kinds of address, HLS reaching the apps as AAC and a Sonos-like profile as FLAC, three daily failures hiding a station and a working check bringing it back, Hide unavailable stations off and on, a failure keeping the last good values, and a new address clearing the count; tools/stage3page\_test.js runs the Test button, the HLS hint and the Stream checks area of the page script in jsdom. The play-time check was checked by hand. The DLNA plugin isn't on the test server, so the Sonos-like playback profile stood in for the Sonos. From 0.8.3.0 the fixtures add FLAC in fMP4 and a playlist listing FLAC beside AAC; stage3\_test.py checks that FLAC HLS saves, keeps codec FLAC and reaches the apps as AAC and the Sonos-like profile as FLAC, and stage3page\_test.js checks the greyed-out Play through server box.

## Requirements traceability

Every MVP requirement maps to at least one part; four are met in a different way from the MVP's wording, marked changed, and listed for your decision in the next section.

| Requirements | Parts | Jellyfin contract | Note |
| --- | --- | --- | --- |
| SL-1 | Plugin entry, settings page | IHasWebPages | Under Plugins only (D10) |
| SL-2, SL-3, SL-9 | Settings page, admin API, station store | RequiresElevation policy | Server-side validation |
| SL-4 to SL-7 | Admin API, import and export, resolver | IHttpClientFactory | Two-step import with preview |
| SL-11 to SL-16 | Station files, admin API, station store, check queue, settings page | RequiresElevation policy, embedded resource | Own JSON format (D21); checks run after the save |
| SL-8 | Admin API, resolver |  |  |
| SL-10 | Station store, sync worker | IChannel.DataVersion, IChannelManager |  |
| CH-1 | Channel | IChannel, IRequiresMediaInfoCallback, IHasCacheKey | Also ISupportsLatestMedia (CH-10) |
| CH-2 | Channel | InternalChannelFeatures |  |
| CH-3, CH-4, CH-6 | Channel (StationListFolders) | ChannelItemInfo folders |  |
| CH-5 | Sync worker | BaseItem.ForcedSortName | Changed: order is held by sort names, since clients sort the list themselves |
| CH-7 | Channel, sync worker | ChannelItemInfo, BaseItem | Changed: homepage, renames and new logos are set by the sync worker, since ChannelManager copies them only once or never |
| CH-8 | Channel item IDs | Item ID hash of Id and channel name | Holds; group copies are separate items (Q1) |
| CH-9 | Channel | IsEnabledFor, ParentalRating |  |
| CH-10 | Channel, station store (AddedUtc) | ISupportsLatestMedia | Group copies sort last (Q1) |
| MS-1 to MS-10 | ChannelItemFactory, station check results | MediaSourceInfo, MediaStream |  |
| RS-1 to RS-3, RS-6 | Resolver | IHttpClientFactory |  |
| RS-4, RS-5 | Channel callback, sync worker | IRequiresMediaInfoCallback | Changed: a fresh result reaches the next play, not the current one (Q2) |
| RF-1 to RF-6 | Refresh task, station store (results kept on each station), sync worker | IScheduledTask |  |
| IM-1 | Channel, sync worker | ChannelItemInfo.ImageUrl, BaseItem.SetImagePath | Changed: logo changes are applied by the sync worker |
| IM-2, IM-4 | Image endpoint, channel | IServerApplicationHost | Built-in images served by URL |
| IM-3 | Channel | GetChannelImage, DynamicImageResponse |  |
| NF-C1 to NF-C3 | Whole plugin | Public packages only | DLNA is never referenced |
| NF-C4 | Client compatibility filter | Per-app fixes for Roku and Android TV | Web, Android app and DLNA answers unchanged |
| NF-P1 to NF-P4 | Stores, channel, callback |  | No network on browse or play |
| NF-E1 to NF-E4 | Resolver, refresh task, import, settings page |  |  |
| NF-L1, NF-L2 | All parts, UrlPolicy | ILogger\<T> |  |
| NF-S1 to NF-S6 | UrlPolicy, resolver, admin API, settings page | RequiresElevation policy |  |
| NF-G1, NF-G3 | Build, test project |  | GPL-3.0 |

## Risks and open questions

Q1 to Q6 are decided. The biggest technical risk, whether Sonos S1 plays Jellyfin's relay of an endless stream (R1), was settled on December 11: on Jellyfin 12.4 with DLNA plugin 14, all four prototype stations played on the project owner's Sonos S1, passed on and converted by the server alike.

### Questions

| ID | Question | Options | Recommendation or decision |
| --- | --- | --- | --- |
| Q1 | A station in a group appears in two folders. Jellyfin 10.11 can't keep one item in two folders, so it becomes two items. | A: two items; favourites and play counts are separate per folder; the Latest row lists group copies last. B: All stations lists only stations with no group (no copies, but All stations stops meaning all). C: drop All stations. | Decided Dec 11: A, which keeps decision D4 as you made it |
| Q2 | A new stream URL found when someone presses play can only take effect on the next play, because Jellyfin always plays the saved source first. | A: saved source kept fresh by save, the daily refresh and a background re-check on play. B: the saved source points at a plugin redirect address that resolves on every play, Sonos included; one more hop and an address that works without login. | Decided Dec 11: A for version 1; B if the prototype shows stale URLs on Sonos |
| Q3 | Who makes the three images (channel, station, folder)? | Drawn for the project, or taken from a CC0 source | Decided Dec 11: drawn for the project; channel.png (1280 × 720), station.png and folder.png (512 × 512), with SVG sources, are in the project folder jellyfin-internet-radio/images |
| Q4 | If Jellyfin is opened over https and a station is http only, the browser may block the stream, since the web and Android apps play stations straight from the station. | A: a per-station Play through server option that routes that station through Jellyfin. B: leave it to the admin to choose https station URLs. | Decided Dec 11: A, a small addition to the station form |
| Q5 | How a file load meets the stations already in the list (D21, SL-15) | A: Add only, skipping addresses already in the list. B: Add or Replace, chosen on each load; Replace keeps the IDs of stations whose address is in the file and removes the rest after asking. C: Replace only. | Decided Dec 12: B, with Add as the default |
| Q6 | What else stage 3 includes beyond loading station files (D21) | A: also export as a station file and as M3U, and load M3U and PLS through the same box (SL-5 to SL-7). B: station files only; the rest stays out of the stages. | Decided Dec 12: A |

### Risks

| ID | Risk | Status after reading the 10.11 and 12.4 source | Mitigation |
| --- | --- | --- | --- |
| R1 | Sonos S1 and Jellyfin's relay of an endless stream | Settled for the prototype: the project owner's Sonos test, Dec 11 | Prototype first; Phase 2 relay moves into version 1 if it fails. On 12.4 with DLNA plugin 14, live streams started at once in a cloud test; on Dec 11 all four prototype stations cast to the project owner's Sonos S1 on 12.4 with DLNA plugin 14.0.0.0 |
| R2 | Web client and endless MP3 | Lower: the web client plays a remote http source in the browser, so no server transcoding; see R8 | AT-9 |
| R3 | Favourites and playlists of channel items | Changed: user data is per item, so per folder appearance (Q1) | Accept for version 1 |
| R4 | Stale URLs on Sonos | Lower: sync worker rewrites saved sources; play-time re-check | Q2 option B if needed |
| R5 | Probing delays play | Lower: SupportsProbing false and one audio stream saved, so the server's probe-on-missing-stream path doesn't run | AT-9 timing |
| R6 | Item IDs on rename | Settled: the ID comes from the channel item Id and the channel name, not the station name | Never rename the channel |
| R7 | Upstream audio .strm fix | Unchanged; not needed |  |
| R8 | Mixed content on https servers | New | Q4 |
| R9 | The sync worker depends on how ChannelManager copies fields, which a later 12.x could change | New | Scripted AT-18 rename check on each server update |
| R10 | A station hidden and shown again gets its favourite back only if Jellyfin reattaches user data | New, inferred from source, not tested | ReattachUserDataAsync after re-creation; test in AT-14 |
| R11 | Latest row duplicates with few stations | New, follows from Q1 | Old date added on group copies |

### Sources

- [Jellyfin server, branch release-10.11.z](https://github.com/jellyfin/jellyfin/tree/release-10.11.z): ChannelManager, ChannelDynamicMediaSourceProvider, MediaSourceManager, MediaInfoHelper, UserViewManager, BaseItem, BaseItemManager, UserDataManager, BaseItemRepository, ImageController, the channel interfaces and MediaSourceInfo, read December 11, 2026.
- [Jellyfin server, tag v12.4](https://github.com/jellyfin/jellyfin/tree/v12.4): the same files compared with 10.11.11, plus PluginManager, read December 11, 2026. [DLNA plugin, tag v14](https://github.com/jellyfin/jellyfin-plugin-dlna/tree/v14): build.yaml and the remote stream fix.
- [jellyfin-web, branch release-10.11.z](https://github.com/jellyfin/jellyfin-web/tree/release-10.11.z): playbackmanager.js (direct play of remote sources).
- [jellyfin-plugin-template](https://github.com/jellyfin/jellyfin-plugin-template): project layout, build.yaml, settings page pattern.
