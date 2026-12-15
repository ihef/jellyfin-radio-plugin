using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;
using Jellyfin.Plugin.InternetRadio.Streams;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.Channel;

/// <summary>
/// The Internet Radio channel: an All stations folder and one folder per group (see
/// <see cref="ChannelLayout"/>). Each enabled station is a live audio item with one saved
/// stream. It answers from the saved list only, with no network calls (NF-P1).
/// </summary>
public class InternetRadioChannel : IChannel, IHasCacheKey, ISupportsLatestMedia, IRequiresMediaInfoCallback
{
    /// <summary>
    /// The channel's name. Jellyfin's item IDs are made from it, so it must never change.
    /// </summary>
    public const string ChannelName = "Internet Radio";

    /// <summary>
    /// How old a station's last stream check can be before pressing play checks it again in
    /// the background (play-time check).
    /// </summary>
    public static readonly TimeSpan RecheckOnPlayAfter = TimeSpan.FromMinutes(30);

    private static int _cacheGeneration;

    private readonly ILogger<InternetRadioChannel> _logger;
    private readonly StationCheckQueue? _checks;

    /// <summary>
    /// Initializes a new instance of the <see cref="InternetRadioChannel"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="checks">The background stream checks, for the play-time check; none when the sync worker reads the channel.</param>
    public InternetRadioChannel(ILogger<InternetRadioChannel> logger, StationCheckQueue? checks = null)
    {
        _logger = logger;
        _checks = checks;
    }

    /// <inheritdoc />
    public string Name => ChannelName;

    /// <inheritdoc />
    public string Description => "Internet radio stations.";

    /// <inheritdoc />
    public string DataVersion => "4-" + ListKey();

    /// <inheritdoc />
    public string HomePageUrl => string.Empty;

    /// <inheritdoc />
    public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>
    /// Gets the stations that go in the channel: enabled and complete, in the list's order.
    /// </summary>
    /// <returns>The stations.</returns>
    public static IReadOnlyList<StationConfig> VisibleStations() => ChannelLayout.VisibleStations(Config);

    /// <inheritdoc />
    public InternalChannelFeatures GetChannelFeatures()
    {
        return new InternalChannelFeatures
        {
            MediaTypes = [ChannelMediaType.Audio],
            ContentTypes = [ChannelMediaContentType.Song],
            DefaultSortFields = [ChannelItemSortField.Name],
            MaxPageSize = 2000
        };
    }

    /// <inheritdoc />
    public bool IsEnabledFor(string userId) => true;

    /// <inheritdoc />
    public string? GetCacheKey(string? userId) => ListKey() + "-" + _cacheGeneration.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Gives Jellyfin's channel cache a new key, so the next read of every folder goes to the
    /// plugin again. The sync worker calls this when an item the channel shows is missing
    /// from the library, which Jellyfin otherwise leaves missing until its cache runs out.
    /// </summary>
    public static void ForgetCachedListings() => Interlocked.Increment(ref _cacheGeneration);

    /// <inheritdoc />
    public Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var entries = ChannelLayout.Children(Config, query.FolderId);
        var stationImage = entries.Any(e => !e.IsFolder) ? GetStationImagePath() : null;
        var folderImage = entries.Any(e => e.IsFolder) ? GetFolderImagePath() : null;
        var items = entries
            .Select(e => e.IsFolder
                ? ChannelItemFactory.ToFolderItem(e.ItemId, e.Name, folderImage)
                : ChannelItemFactory.ToChannelItem(e.Station!, stationImage, e.IsGroupCopy))
            .ToList();

        _logger.LogInformation(
            "Internet Radio: listing {Count} items in {Folder}",
            items.Count,
            string.IsNullOrEmpty(query.FolderId) ? "the channel's top" : query.FolderId);

        return Task.FromResult(new ChannelItemResult
        {
            Items = items,
            TotalRecordCount = items.Count
        });
    }

    /// <inheritdoc />
    public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
    {
        var stream = typeof(InternetRadioChannel).Assembly
            .GetManifestResourceStream("Jellyfin.Plugin.InternetRadio.Images.channel.png");

        return Task.FromResult(new DynamicImageResponse
        {
            Stream = stream,
            Format = ImageFormat.Png,
            HasImage = stream is not null
        });
    }

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedChannelImages()
    {
        return [ImageType.Primary, ImageType.Thumb];
    }

    /// <summary>
    /// Jellyfin never calls this: its Latest row is a library query over the channel's
    /// station items by date added, made for channels that implement this interface (CH-10).
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An empty list.</returns>
    public Task<IEnumerable<ChannelItemInfo>> GetLatestMedia(ChannelLatestMediaSearch request, CancellationToken cancellationToken)
    {
        return Task.FromResult(Enumerable.Empty<ChannelItemInfo>());
    }

    /// <summary>
    /// Writes the built-in station image to the plugin's data folder once, so stations
    /// without a logo can use it as a local file. Stage 3 serves it by address instead.
    /// </summary>
    /// <returns>The file's path, or null if it couldn't be written.</returns>
    public string? GetStationImagePath() => GetImagePath("station.png");

    /// <summary>
    /// Writes the built-in folder image to the plugin's data folder once, for the All
    /// stations folder and every group folder (IM-4).
    /// </summary>
    /// <returns>The file's path, or null if it couldn't be written.</returns>
    public string? GetFolderImagePath() => GetImagePath("folder.png");

    private string? GetImagePath(string fileName)
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return null;
        }

        try
        {
            var path = Path.Combine(plugin.DataFolderPath, fileName);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(plugin.DataFolderPath);
                using var resource = typeof(InternetRadioChannel).Assembly
                    .GetManifestResourceStream("Jellyfin.Plugin.InternetRadio.Images." + fileName);
                if (resource is null)
                {
                    return null;
                }

                using var file = File.Create(path);
                resource.CopyTo(file);
            }

            return path;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Internet Radio: could not write the built-in image {File}", fileName);
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Internet Radio: could not write the built-in image {File}", fileName);
            return null;
        }
    }

    /// <summary>
    /// Called when a listener presses play. Returns no sources: Jellyfin lists the saved
    /// source first and every client plays the first, so a source from here would only add
    /// a second version. Instead, when the station's last check is older than
    /// <see cref="RecheckOnPlayAfter"/>, it queues a background check and returns at once, so
    /// a station whose stream moved plays from the new address next time. Jellyfin keeps
    /// this answer for 5 minutes per item.
    /// </summary>
    /// <param name="id">The channel item ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>No media sources.</returns>
    public Task<IEnumerable<MediaSourceInfo>> GetChannelItemMediaInfo(string id, CancellationToken cancellationToken)
    {
        var stationId = ChannelItemFactory.StationIdFromItemId(id);
        var station = stationId is null
            ? null
            : (Config.Stations ?? []).FirstOrDefault(s => s is not null && string.Equals(s.Id, stationId, StringComparison.OrdinalIgnoreCase));
        if (_checks is not null
            && station is not null
            && !_checks.IsPending(station.Id)
            && (DateTime.UtcNow - station.CheckedUtc > RecheckOnPlayAfter
                || !string.Equals(station.CheckedFor, StreamCheck.KeyFor(station), StringComparison.Ordinal)))
        {
            _logger.LogDebug("Internet Radio: checking {Station} again at play time", station.Name);
            _checks.Enqueue([station.Id]);
        }

        return Task.FromResult(Enumerable.Empty<MediaSourceInfo>());
    }

    /// <summary>
    /// The list's revision plus a short hash of what the channel shows, so both a save and a
    /// hand edit of the file give Jellyfin's channel cache a new key.
    /// </summary>
    private static string ListKey()
    {
        var config = Config;
        var groups = (config.Groups ?? []).Where(g => g is not null).Select(g => "g|" + g.Id + "|" + g.Name);
        var text = string.Join(
            "\n",
            groups.Append(config.ShowAllStationsFolder ? "all" : "noall").Append(config.HideUnavailableStations ? "hide" : "show").Concat((config.Stations ?? []).Where(s => s is not null).Select(s => string.Join(
                '|',
                s.Id,
                s.GroupId,
                s.Name,
                s.StreamUrl,
                s.Format,
                s.Enabled ? "1" : "0",
                s.PlayThroughServer ? "1" : "0",
                s.UserAgent,
                s.CheckedFormat,
                s.HlsCodec,
                s.ResolvedUrl,
                StationRules.IsUnavailable(s) ? "down" : "up",
                string.IsNullOrEmpty(s.CheckProblem) ? "ok" : "failed",
                s.ModifiedUtc.Ticks.ToString(CultureInfo.InvariantCulture)))));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
        return config.Revision.ToString(CultureInfo.InvariantCulture) + "-" + hash;
    }
}
