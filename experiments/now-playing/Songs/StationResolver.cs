using System;
using System.Linq;
using System.Threading;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>A station as the server has it: name, stream address and user agent.</summary>
/// <param name="Name">The station's name.</param>
/// <param name="StreamUrl">The stream address, from the station's own settings.</param>
/// <param name="UserAgent">The station's user agent setting, if any.</param>
public sealed record StationRef(string Name, string? StreamUrl, string? UserAgent);

/// <summary>
/// Finds out whether an item is an Internet Radio station, and its stream address.
/// </summary>
public sealed class StationResolver
{
    /// <summary>The name of the main plugin's channel.</summary>
    public const string InternetRadioChannelName = "Internet Radio";

    private readonly ILibraryManager _library;
    private readonly IChannelManager _channels;

    /// <summary>
    /// Initializes a new instance of the <see cref="StationResolver"/> class.
    /// </summary>
    /// <param name="library">The library manager.</param>
    /// <param name="channels">The channel manager.</param>
    public StationResolver(ILibraryManager library, IChannelManager channels)
    {
        _library = library;
        _channels = channels;
    }

    /// <summary>
    /// Gets the station for an item ID, or null when the item isn't an Internet Radio station.
    /// </summary>
    /// <param name="itemId">The item ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The station, or null.</returns>
    public StationRef? Resolve(Guid itemId, CancellationToken cancellationToken)
        => itemId == Guid.Empty ? null : Resolve(_library.GetItemById(itemId), cancellationToken);

    /// <summary>
    /// Gets the station for an item, or null when the item isn't an Internet Radio station.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The station, or null.</returns>
    public StationRef? Resolve(BaseItem? item, CancellationToken cancellationToken)
    {
        if (item is null || item.IsFolder || item.ChannelId == Guid.Empty
            || !string.Equals(_library.GetItemById(item.ChannelId)?.Name, InternetRadioChannelName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var source = _channels.GetStaticMediaSources(item, cancellationToken).FirstOrDefault();
        string? userAgent = null;
        source?.RequiredHttpHeaders?.TryGetValue("User-Agent", out userAgent);
        return new StationRef(item.Name, string.IsNullOrEmpty(source?.Path) ? null : source.Path, userAgent);
    }
}
