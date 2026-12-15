using System.Collections.Generic;

namespace Jellyfin.Plugin.InternetRadio.Catalogue;

/// <summary>
/// One Radio Browser station as the settings page's Find a station search shows it (D18).
/// Every address in it has been checked to be an absolute http or https address, or is empty.
/// </summary>
public class CatalogueStation
{
    /// <summary>
    /// Gets or sets the catalogue's ID for the station (its stationuuid). Kept as the station's
    /// SourceRef when it is added.
    /// </summary>
    public string Uuid { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the station's name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stream address: the catalogue's resolved address (url_resolved), which
    /// points at the stream itself rather than at a playlist file.
    /// </summary>
    public string StreamUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the logo address, or empty.
    /// </summary>
    public string LogoUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the homepage address, or empty.
    /// </summary>
    public string HomepageUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the catalogue's tags, tidied, for the station's genres.
    /// </summary>
    public IReadOnlyList<string> Tags { get; set; } = [];

    /// <summary>
    /// Gets or sets the country's name.
    /// </summary>
    public string Country { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the two-letter country code.
    /// </summary>
    public string CountryCode { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the codec as the catalogue names it, such as MP3, AAC+ or UNKNOWN.
    /// </summary>
    public string Codec { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the plugin's stream format for the codec (mp3, aac, vorbis, opus), or empty
    /// when the catalogue doesn't say or names a codec the plugin can't play.
    /// </summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the bitrate in kbps, or 0 when not known.
    /// </summary>
    public int Bitrate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the stream is HLS, which version 1 can't play (D3).
    /// </summary>
    public bool Hls { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the catalogue's own last check of the stream worked.
    /// </summary>
    public bool LastCheckOk { get; set; }

    /// <summary>
    /// Gets or sets why the plugin can't play the station, or empty when it can be added.
    /// </summary>
    public string NotPlayable { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how many votes the station has in the catalogue.
    /// </summary>
    public int Votes { get; set; }
}
