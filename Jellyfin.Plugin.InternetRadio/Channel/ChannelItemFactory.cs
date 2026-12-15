using System;
using System.Collections.Generic;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.InternetRadio.Channel;

/// <summary>
/// Builds channel items and their saved streams from the station list.
/// </summary>
public static class ChannelItemFactory
{
    /// <summary>
    /// The provider ID key that records which image the plugin last gave an item:
    /// the logo address, or <see cref="DefaultImageSource"/>.
    /// </summary>
    public const string ImageSourceKey = "InternetRadioImage";

    /// <summary>
    /// The image source value for the built-in station image.
    /// </summary>
    public const string DefaultImageSource = "default";

    /// <summary>
    /// The start of every station item's channel item ID.
    /// </summary>
    public const string StationItemIdPrefix = "s:";

    /// <summary>
    /// The channel item ID of the All stations folder.
    /// </summary>
    public const string AllStationsFolderId = "all";

    /// <summary>
    /// The start of every group folder's channel item ID; a station's copy in a group folder
    /// carries it after its own ID ("s:{stationId}:g:{groupId}").
    /// </summary>
    public const string GroupFolderIdPrefix = "g:";

    /// <summary>
    /// The All stations folder's name in the apps.
    /// </summary>
    public const string AllStationsFolderName = "All stations";

    /// <summary>
    /// The date added given to a station's copy in a group folder, so the Latest row lists
    /// every main station item before any copy (R11).
    /// </summary>
    public static readonly DateTime GroupCopyDateAddedUtc = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The earliest DateModified any item gets. Raise it when a plugin update changes the
    /// shape of the saved streams, so Jellyfin rewrites them for every station.
    /// </summary>
    public static readonly DateTime SavedStreamFloorUtc = new(2026, 12, 12, 16, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Gets the station ID of a station item this plugin made, main item or copy in a group
    /// folder, or null for any other item. Only the plugin's station items carry its image
    /// key and an "s:" channel item ID.
    /// </summary>
    /// <param name="item">A library item.</param>
    /// <returns>The station ID, or null.</returns>
    public static string? GetStationId(BaseItem? item)
    {
        var externalId = item?.ExternalId;
        if (item?.ProviderIds is null
            || !item.ProviderIds.ContainsKey(ImageSourceKey)
            || externalId is null
            || !externalId.StartsWith(StationItemIdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        return StationIdFromItemId(externalId);
    }

    /// <summary>
    /// Gets the station ID from a station's channel item ID, main item or copy in a group
    /// folder, or null when the ID isn't a station's.
    /// </summary>
    /// <param name="itemId">The channel item ID.</param>
    /// <returns>The station ID, or null.</returns>
    public static string? StationIdFromItemId(string? itemId)
    {
        if (itemId is null || !itemId.StartsWith(StationItemIdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var id = itemId[StationItemIdPrefix.Length..];
        var copy = id.IndexOf(":" + GroupFolderIdPrefix, StringComparison.Ordinal);
        return copy >= 0 ? id[..copy] : id;
    }

    /// <summary>
    /// Gets the channel item ID of a station's main item: "s:" and the station ID. The main
    /// item is the one in All stations; it carries the station's date added, so it is the one
    /// on the Latest row.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The channel item ID.</returns>
    public static string StationItemId(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        return StationItemIdPrefix + station.Id;
    }

    /// <summary>
    /// Gets the channel item ID of a station's copy in its group folder:
    /// "s:{stationId}:g:{groupId}". Jellyfin keeps one parent folder per item, so a station
    /// that shows in both All stations and a group folder is two items (Q1).
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The channel item ID.</returns>
    public static string GroupCopyItemId(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        return StationItemIdPrefix + station.Id + ":" + GroupFolderIdPrefix + station.GroupId;
    }

    /// <summary>
    /// Gets the channel item ID of a group's folder: "g:" and the group ID.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <returns>The channel item ID.</returns>
    public static string GroupFolderId(GroupConfig group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return GroupFolderIdPrefix + group.Id;
    }

    /// <summary>
    /// Builds a folder item: All stations or a group folder.
    /// </summary>
    /// <param name="id">The folder's channel item ID.</param>
    /// <param name="name">The folder's name.</param>
    /// <param name="folderImagePath">The built-in folder image's file, or null.</param>
    /// <returns>The channel item.</returns>
    public static ChannelItemInfo ToFolderItem(string id, string name, string? folderImagePath)
    {
        return new ChannelItemInfo
        {
            Id = id,
            Name = name,

            // Container is the only folder kind whose name Jellyfin updates after a rename.
            Type = ChannelItemType.Folder,
            FolderType = ChannelFolderType.Container,
            ImageUrl = folderImagePath,
            DateModified = SavedStreamFloorUtc
        };
    }

    /// <summary>
    /// Gets the image source a station should show: its logo, or the built-in image.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The logo address or <see cref="DefaultImageSource"/>.</returns>
    public static string ImageSource(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        return StationRules.IsWebUrl(station.LogoUrl) ? station.LogoUrl : DefaultImageSource;
    }

    /// <summary>
    /// Builds the channel item for a station.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <param name="defaultImagePath">The built-in station image's file, or null.</param>
    /// <param name="groupCopy">True for the station's copy in its group folder, false for its
    /// main item.</param>
    /// <returns>The channel item.</returns>
    public static ChannelItemInfo ToChannelItem(StationConfig station, string? defaultImagePath, bool groupCopy = false)
    {
        ArgumentNullException.ThrowIfNull(station);

        var imageSource = ImageSource(station);
        var modified = StationRules.AsUtc(station.ModifiedUtc);
        return new ChannelItemInfo
        {
            Id = groupCopy ? GroupCopyItemId(station) : StationItemId(station),
            Name = station.Name,
            Overview = station.Description,
            Genres = [.. station.Genres ?? []],
            HomePageUrl = station.HomepageUrl,
            Type = ChannelItemType.Media,
            MediaType = ChannelMediaType.Audio,
            ContentType = ChannelMediaContentType.Song,
            IsLiveStream = true,
            ImageUrl = imageSource == DefaultImageSource ? defaultImagePath : imageSource,
            ProviderIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [ImageSourceKey] = imageSource },
            MediaSources = [ToMediaSource(station)],
            DateCreated = groupCopy ? GroupCopyDateAddedUtc : StationRules.AsUtc(station.AddedUtc),
            DateModified = modified > SavedStreamFloorUtc ? modified : SavedStreamFloorUtc
        };
    }

    /// <summary>
    /// Builds a station's one saved stream (MS-1 to MS-10).
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The media source.</returns>
    public static MediaSourceInfo ToMediaSource(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);

        var format = StationFormats.Effective(station) ?? StationFormats.Mp3;
        var (container, codec) = StationFormats.ToContainerAndCodec(format);

        // Stream values from the last check, used only when the check found the format the
        // station is set to. Sonos and other DLNA players take AAC and MP3 as they are only
        // when the sample rate and bitrate are known; without them Jellyfin converts to FLAC.
        // A failed check keeps the last good check's values (StreamCheck.ApplyTo).
        var sameStream = string.Equals(station.CheckedFor, Streams.StreamCheck.KeyFor(station), StringComparison.Ordinal);
        var checkedOk = sameStream && string.Equals(station.CheckedFormat, format, StringComparison.Ordinal);
        var hls = format == StationFormats.Hls;

        // An HLS station names the codec inside it, so the server converts from the right one
        // (FLAC HLS is accepted since 0.8.3.0).
        if (hls && checkedOk && station.HlsCodec is "aac" or "mp3" or "flac")
        {
            codec = station.HlsCodec;
        }

        // A playlist address plays the stream it names, and an HLS address with several
        // variants plays the best one (RS-1, RS-2).
        var path = sameStream && StationRules.IsWebUrl(station.ResolvedUrl) ? station.ResolvedUrl : station.StreamUrl;
        int? sampleRate = checkedOk && station.SampleRate > 0 ? station.SampleRate : null;
        int? bitrate = checkedOk && station.Bitrate > 0 ? station.Bitrate : null;
        var channels = checkedOk && station.Channels > 0 ? station.Channels : 2;

        var source = new MediaSourceInfo
        {
            // Left empty: Jellyfin 12 gives the source the item's own ID (MS-10).
            Name = station.Name,
            Path = path,
            Protocol = MediaProtocol.Http,
            IsRemote = true,
            Type = MediaSourceType.Default,
            Container = container,
            IsInfiniteStream = true,

            // Play through server: players get the stream from Jellyfin, which passes it on
            // without converting it. Otherwise players may take it straight from the station.
            // An HLS station is always converted by the server: AAC to the apps, FLAC to Sonos.
            // Remux has to be off too, or Jellyfin offers Sonos a remux that breaks (D19).
            SupportsDirectPlay = !station.PlayThroughServer && !hls,
            SupportsDirectStream = !hls,
            SupportsTranscoding = true,
            SupportsProbing = false,
            RequiresOpening = false,
            RunTimeTicks = null,
            Bitrate = bitrate,
            MediaStreams =
            [
                new MediaStream
                {
                    Type = MediaStreamType.Audio,
                    Index = 0,
                    Codec = codec,
                    Channels = channels,
                    ChannelLayout = channels switch { 1 => "mono", 2 => "stereo", _ => null },
                    SampleRate = sampleRate,
                    BitRate = bitrate,
                    IsDefault = true
                }
            ]
        };

        if (StationRules.IsSendableUserAgent(station.UserAgent))
        {
            source.RequiredHttpHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["User-Agent"] = station.UserAgent.Trim()
            };
        }

        return source;
    }
}
