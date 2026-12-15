using System.Collections.Generic;
using Jellyfin.Plugin.InternetRadio.Configuration;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// The station list as the settings page reads and saves it.
/// </summary>
public class StationListDto
{
    /// <summary>
    /// Gets or sets the list's revision. A save must send the revision it read; if the list
    /// changed in between, the save is refused so nothing is lost.
    /// </summary>
    public long Revision { get; set; }

    /// <summary>
    /// Gets or sets the stations, in order. New stations have an empty ID.
    /// </summary>
    public IReadOnlyList<StationConfig?> Stations { get; set; } = [];

    /// <summary>
    /// Gets or sets the station groups, in folder order. A new group may carry any temporary
    /// ID, such as "new-1", that its stations use as their GroupId; the server swaps it for a
    /// GUID when it saves. A save that leaves this out (null) keeps the saved groups.
    /// </summary>
    public IReadOnlyList<GroupConfig?>? Groups { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the channel shows the All stations folder.
    /// A save that leaves this out keeps the saved setting.
    /// </summary>
    public bool? ShowAllStationsFolder { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether unavailable stations stay out of the channel
    /// (RF-4). A save that leaves this out keeps the saved setting.
    /// </summary>
    public bool? HideUnavailableStations { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Jellyfin apps show the song a station is
    /// playing (D24). A save that leaves this out keeps the saved setting.
    /// </summary>
    public bool? ShowNowPlaying { get; set; }

    /// <summary>
    /// Gets or sets the IDs of stations whose stream check is still running in the
    /// background (SL-16). Sent by the server only; ignored on save.
    /// </summary>
    public IReadOnlyList<string>? CheckingIds { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the daily check of every station is running
    /// now (RF-1). Sent by the server only; ignored on save.
    /// </summary>
    public bool Refreshing { get; set; }
}
