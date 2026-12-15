using System;
using System.Linq;
using Jellyfin.Plugin.InternetRadio.Channel;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.InternetRadio.NowPlaying;

/// <summary>
/// Finds the station behind a library item, from the plugin's own station list. The stream
/// address always comes from the station's settings, never from a caller.
/// </summary>
public sealed class StationResolver
{
    private readonly ILibraryManager _library;

    /// <summary>
    /// Initializes a new instance of the <see cref="StationResolver"/> class.
    /// </summary>
    /// <param name="library">The library manager.</param>
    public StationResolver(ILibraryManager library)
    {
        _library = library;
    }

    /// <summary>
    /// Gets the station for an item ID, or null when the item isn't one of the plugin's stations.
    /// </summary>
    /// <param name="itemId">The item ID.</param>
    /// <returns>The station, or null.</returns>
    public StationRef? Resolve(Guid itemId) => itemId == Guid.Empty ? null : Resolve(_library.GetItemById(itemId));

    /// <summary>
    /// Gets the station for an item, or null when the item isn't one of the plugin's stations.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The station, or null.</returns>
    public static StationRef? Resolve(BaseItem? item)
    {
        var stationId = ChannelItemFactory.GetStationId(item);
        var station = stationId is null
            ? null
            : (Plugin.Instance?.Configuration.Stations ?? []).FirstOrDefault(s => s is not null && string.Equals(s.Id, stationId, StringComparison.OrdinalIgnoreCase));
        if (station is null)
        {
            return null;
        }

        // The same address and user agent the players get.
        var source = ChannelItemFactory.ToMediaSource(station);
        if (string.IsNullOrEmpty(source.Path))
        {
            return null;
        }

        string? userAgent = null;
        source.RequiredHttpHeaders?.TryGetValue("User-Agent", out userAgent);
        return new StationRef(station.Name, source.Path, userAgent);
    }
}
