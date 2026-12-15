using System.Diagnostics.CodeAnalysis;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.InternetRadio.Configuration;

/// <summary>
/// Plugin configuration: the administrator's station list, kept by Jellyfin as XML in the
/// plugin configurations folder. Change it through the plugin's settings page.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// The schema version this build writes.
    /// </summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>
    /// Gets or sets the layout version of this file. Test builds 0.1.0.0 to 0.3.0.0 wrote no
    /// version, which reads as 0; their stations are converted when the plugin loads.
    /// </summary>
    public int SchemaVersion { get; set; }

    /// <summary>
    /// Gets or sets a number raised on every save. It feeds the channel's data version, so a
    /// save makes Jellyfin read the channel again (SL-10).
    /// </summary>
    public long Revision { get; set; }

    /// <summary>
    /// Gets or sets the stations, in the order they are shown.
    /// An array, so the XML serializer replaces the default instead of adding to it.
    /// </summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "XML serialization.")]
    public StationConfig[] Stations { get; set; } = [];

    /// <summary>
    /// Gets or sets the station groups, in folder order (stage 2). Test builds before 0.6.0.0
    /// wrote none, which reads as an empty list.
    /// </summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "XML serialization.")]
    public GroupConfig[] Groups { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the channel shows an All stations folder first,
    /// holding every station (CH-3). When off, stations with no group sit at the top of the
    /// channel after the group folders.
    /// </summary>
    public bool ShowAllStationsFolder { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether stations the daily check found unavailable
    /// (three failed checks in a row) stay out of the channel (RF-4). They stay in the
    /// settings list, flagged. Files written before 0.8.0.0 have no value, which reads as on.
    /// </summary>
    public bool HideUnavailableStations { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the Jellyfin apps show the song a station is
    /// playing (Now playing, D24): the web and Android players, also while they control a DLNA
    /// speaker. Files written before 0.8.4.1 have no value, which reads as on.
    /// </summary>
    public bool ShowNowPlaying { get; set; } = true;
}
