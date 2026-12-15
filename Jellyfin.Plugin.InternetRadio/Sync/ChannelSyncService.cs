using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Configuration;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ChannelLayout = Jellyfin.Plugin.InternetRadio.Channel.ChannelLayout;
using InternetRadioChannel = Jellyfin.Plugin.InternetRadio.Channel.InternetRadioChannel;
using ItemFactory = Jellyfin.Plugin.InternetRadio.Channel.ChannelItemFactory;
using LayoutEntry = Jellyfin.Plugin.InternetRadio.Channel.LayoutEntry;

namespace Jellyfin.Plugin.InternetRadio.Sync;

/// <summary>
/// Keeps Jellyfin's saved channel items in step with the station list. Jellyfin copies a
/// channel item's name, description, genres and image only when it first creates the item,
/// and never copies the homepage, so after each save this worker reads the channel again
/// and corrects the items itself (SL-10, CH-5, CH-7, IM-1).
/// </summary>
public sealed class ChannelSyncService : BackgroundService
{
    private readonly IChannelManager _channelManager;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<ChannelSyncService> _logger;
    private readonly SemaphoreSlim _signal = new(0);
    private int _pending;
    private int _asked;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelSyncService"/> class.
    /// </summary>
    /// <param name="channelManager">The channel manager.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="logger">The logger.</param>
    public ChannelSyncService(IChannelManager channelManager, ILibraryManager libraryManager, ILogger<ChannelSyncService> logger)
    {
        _channelManager = channelManager;
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <summary>
    /// Asks for a sync run. Requests that arrive while one waits are folded into it.
    /// </summary>
    public void RequestSync()
    {
        Interlocked.Exchange(ref _asked, 1);
        Wake();
    }

    private void Wake()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0)
        {
            _signal.Release();
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _signal.Dispose();
        base.Dispose();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var plugin = Plugin.Instance;
        if (plugin is not null)
        {
            plugin.ConfigurationChanged += OnConfigurationChanged;
        }

        // One run soon after the server starts, so a plugin update that changes the channel's
        // folders (such as stage 2's All stations and group folders) is applied, and the
        // favourites of re-made items are put back, before anyone browses.
        var startup = true;
        RequestSync();

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await _signal.WaitAsync(stoppingToken).ConfigureAwait(false);

                // A short pause folds a burst of saves into one run. The first run waits
                // longer, for the server to finish starting.
                await Task.Delay(TimeSpan.FromSeconds(startup ? 20 : 1), stoppingToken).ConfigureAwait(false);
                startup = false;
                Interlocked.Exchange(ref _pending, 0);
                var checkOnly = Interlocked.Exchange(ref _asked, 0) == 0;

                try
                {
                    var made = await SyncAsync(stoppingToken).ConfigureAwait(false);

                    // Jellyfin queues a metadata refresh for each item it makes, and that
                    // refresh can save the item over the sort name this run just set. Look
                    // again a little later, twice, to put it right. A look-again run that
                    // finds new items doesn't start more of them.
                    if (made && !checkOnly)
                    {
                        LookAgainLater(TimeSpan.FromSeconds(10), stoppingToken);
                        LookAgainLater(TimeSpan.FromSeconds(60), stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
#pragma warning disable CA1031 // A failed run must not stop the worker; the next save tries again.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    _logger.LogError(ex, "Internet Radio: updating the channel after a save failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Server is stopping.
        }
        finally
        {
            if (plugin is not null)
            {
                plugin.ConfigurationChanged -= OnConfigurationChanged;
            }
        }
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration e) => RequestSync();

    private void LookAgainLater(TimeSpan delay, CancellationToken stoppingToken)
    {
        _ = Task.Run(
            async () =>
            {
                try
                {
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                    Wake();
                }
                catch (OperationCanceledException)
                {
                    // Server is stopping.
                }
            },
            stoppingToken);
    }

    /// <returns>Whether Jellyfin made or moved any item in this run.</returns>
    private async Task<bool> SyncAsync(CancellationToken cancellationToken)
    {
        // Make sure Jellyfin has the channel itself, then find its library ID.
        await _channelManager.GetChannelsInternalAsync(new ChannelQuery()).ConfigureAwait(false);
        var channelId = _libraryManager.GetNewItemId("Channel " + InternetRadioChannel.ChannelName, typeof(MediaBrowser.Controller.Channels.Channel));
        if (_libraryManager.GetItemById(channelId) is null)
        {
            _logger.LogWarning("Internet Radio: the channel isn't in the library yet; it updates on the next visit");
            return false;
        }

        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var layout = ChannelLayout.All(config);
        var started = DateTime.UtcNow.AddSeconds(-1);

        await ReadChannelAsync(channelId, layout, cancellationToken).ConfigureAwait(false);

        // An item can go missing while Jellyfin's channel cache still holds its folder's
        // listing, for example after an older build of the plugin read a folder it didn't
        // know. Jellyfin then doesn't make it again until the cache runs out, so read once
        // more with a new cache key.
        var missing = layout.Count(e => _libraryManager.GetItemById(ItemId(e.Entry)) is null);
        if (missing > 0)
        {
            _logger.LogInformation("Internet Radio: {Count} items missing from the library; reading the channel again", missing);
            InternetRadioChannel.ForgetCachedListings();
            await ReadChannelAsync(channelId, layout, cancellationToken).ConfigureAwait(false);
        }

        var stationImage = Plugin.Instance is null ? null : GetImagePath(false);
        var folderImage = Plugin.Instance is null ? null : GetImagePath(true);
        var updated = 0;
        var remade = new List<(BaseItem Item, bool Copy)>();
        var made = false;
        foreach (var (_, entry) in layout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_libraryManager.GetItemById(ItemId(entry)) is not BaseItem item)
            {
                continue;
            }

            var fresh = item.DateLastSaved >= started;
            made |= fresh;
            var changed = entry.IsFolder
                ? ApplyFolder(item, entry, folderImage)
                : ApplyStation(item, entry, stationImage);
            if (changed)
            {
                await item.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
                updated++;
            }

            if (!entry.IsFolder && fresh)
            {
                remade.Add((item, entry.IsGroupCopy));
            }
        }

        // Items Jellyfin made again in this run, such as a station that was hidden and is back,
        // or one that moved folder in this update, get their favourite and play count back if
        // Jellyfin kept them. Main items go first, so they take back their own.
        foreach (var (item, _) in remade.OrderBy(r => r.Copy))
        {
            await item.ReattachUserDataAsync(cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Internet Radio: channel updated; {Count} items, {Updated} corrected",
            layout.Count,
            updated);
        return made;
    }

    private async Task ReadChannelAsync(Guid channelId, IReadOnlyList<(string? FolderId, LayoutEntry Entry)> layout, CancellationToken cancellationToken)
    {
        // The data version moved with the save, so these reads go to the plugin. Jellyfin then
        // adds new folders and stations, deletes ones the channel no longer shows, moves items
        // to their new folder, and rewrites the saved stream of every station whose
        // DateModified moved forward. The top comes first, then each folder in order, so a
        // station's main item reaches All stations before its group folder is read.
        await _channelManager.GetChannelItemsInternal(
            new InternalItemsQuery { ChannelIds = [channelId] },
            new Progress<double>(),
            cancellationToken).ConfigureAwait(false);

        foreach (var (_, folder) in layout.Where(e => e.FolderId is null && e.Entry.IsFolder))
        {
            var folderId = ItemId(folder);
            if (_libraryManager.GetItemById(folderId) is null)
            {
                continue;
            }

            await _channelManager.GetChannelItemsInternal(
                new InternalItemsQuery { ChannelIds = [channelId], ParentId = folderId },
                new Progress<double>(),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private Guid ItemId(LayoutEntry entry) =>
        _libraryManager.GetNewItemId(entry.ItemId + InternetRadioChannel.ChannelName + "16", entry.IsFolder ? typeof(Folder) : typeof(Audio));

    private static string? GetImagePath(bool folder)
    {
        var channel = new InternetRadioChannel(Microsoft.Extensions.Logging.Abstractions.NullLogger<InternetRadioChannel>.Instance);
        return folder ? channel.GetFolderImagePath() : channel.GetStationImagePath();
    }

    private static bool ApplyFolder(BaseItem item, LayoutEntry entry, string? folderImage)
    {
        var changed = false;
        if (!string.Equals(item.Name, entry.Name, StringComparison.Ordinal))
        {
            item.Name = entry.Name;
            changed = true;
        }

        // All stations first, then the groups in the admin's order (CH-3, D11).
        if (!string.Equals(item.ForcedSortName, entry.SortName, StringComparison.Ordinal))
        {
            item.ForcedSortName = entry.SortName;
            changed = true;
        }

        if (!item.HasImage(ImageType.Primary) && !string.IsNullOrEmpty(folderImage))
        {
            item.SetImagePath(ImageType.Primary, folderImage);
            changed = true;
        }

        return changed;
    }

    private static bool ApplyStation(BaseItem item, LayoutEntry entry, string? defaultImage)
    {
        var station = entry.Station!;
        var changed = false;

        if (!string.Equals(item.Name, station.Name, StringComparison.Ordinal))
        {
            item.Name = station.Name;
            changed = true;
        }

        var overview = string.IsNullOrEmpty(station.Description) ? null : station.Description;
        if (!string.Equals(item.Overview ?? string.Empty, overview ?? string.Empty, StringComparison.Ordinal))
        {
            item.Overview = overview;
            changed = true;
        }

        var genres = station.Genres ?? [];
        if (!(item.Genres ?? []).SequenceEqual(genres, StringComparer.Ordinal))
        {
            item.Genres = [.. genres];
            changed = true;
        }

        // The homepage isn't stored on items in Jellyfin 12; HomepageLinkProvider shows it.

        // The list's order holds whatever sort the client asks for, because clients sort
        // the channel by name and the sort name is the station's place in the list (CH-5).
        var sortName = entry.SortName;
        if (!string.Equals(item.ForcedSortName, sortName, StringComparison.Ordinal))
        {
            item.ForcedSortName = sortName;
            changed = true;
        }

        var imageSource = ItemFactory.ImageSource(station);
        item.ProviderIds.TryGetValue(ItemFactory.ImageSourceKey, out var lastSource);
        if (!string.Equals(lastSource, imageSource, StringComparison.Ordinal) || !item.HasImage(ImageType.Primary))
        {
            var path = imageSource == ItemFactory.DefaultImageSource ? defaultImage : imageSource;
            if (!string.IsNullOrEmpty(path))
            {
                item.SetImagePath(ImageType.Primary, path);
                item.ProviderIds[ItemFactory.ImageSourceKey] = imageSource;
                changed = true;
            }
        }

        return changed;
    }
}
