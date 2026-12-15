using System;
using System.Diagnostics.CodeAnalysis;

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// One station read from a station file, an M3U or a PLS file, before it is matched against
/// the station list.
/// </summary>
public sealed class ImportEntry
{
    /// <summary>Gets or sets where the entry is in the file, such as "station 4" or "line 12".</summary>
    public string Place { get; set; } = string.Empty;

    /// <summary>Gets or sets the station's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the stream address.</summary>
    public string StreamUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the folder's name, or empty for no folder.</summary>
    public string Folder { get; set; } = string.Empty;

    /// <summary>Gets or sets the stream format, or empty to guess it and then check it.</summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>Gets or sets the genres.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Plain data.")]
    public string[] Genres { get; set; } = [];

    /// <summary>Gets or sets the logo's address.</summary>
    public string LogoUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the homepage's address.</summary>
    public string HomepageUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the station shows in the channel.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether players get the station through the server.</summary>
    public bool PlayThroughServer { get; set; }

    /// <summary>Gets or sets the user agent, or empty.</summary>
    public string UserAgent { get; set; } = string.Empty;

    /// <summary>Gets or sets the Radio Browser station UUID, or empty.</summary>
    public string RadioBrowserId { get; set; } = string.Empty;
}
