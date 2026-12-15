using System;
using System.Collections.Generic;
using Jellyfin.Plugin.InternetRadio.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;

namespace Jellyfin.Plugin.InternetRadio.Channel;

/// <summary>
/// Shows a station's homepage as a link on its item. Jellyfin 12 no longer stores or sends
/// an item's homepage address, so the plugin offers it as an external link, the way apps
/// show links to other sites. It reads the station list, so a changed address shows at once.
/// </summary>
public class HomepageLinkProvider : IExternalUrlProvider
{
    /// <inheritdoc />
    public string Name => "Homepage";

    /// <inheritdoc />
    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var stationId = ChannelItemFactory.GetStationId(item);
        var stations = Plugin.Instance?.Configuration.Stations;
        if (stationId is null || stations is null)
        {
            yield break;
        }

        foreach (var station in stations)
        {
            if (string.Equals(station.Id, stationId, StringComparison.OrdinalIgnoreCase)
                && StationRules.IsWebUrl(station.HomepageUrl))
            {
                yield return station.HomepageUrl;
                yield break;
            }
        }
    }
}
