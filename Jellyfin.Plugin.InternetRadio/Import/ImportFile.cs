using System.Collections.Generic;

#pragma warning disable CA1002 // Plain data lists, filled in one place.

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// What a station file, M3U or PLS file holds, read without touching the network.
/// </summary>
public sealed class ImportFile
{
    /// <summary>The kind for an Internet Radio station file.</summary>
    public const string StationFileKind = "Station file";

    /// <summary>The kind for an M3U playlist.</summary>
    public const string M3uKind = "M3U playlist";

    /// <summary>The kind for a PLS playlist.</summary>
    public const string PlsKind = "PLS playlist";

    /// <summary>Gets or sets the kind of file.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the name the file gives itself, or empty.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the All stations setting the file carries, or null when it carries none.</summary>
    public bool? ShowAllStationsFolder { get; set; }

    /// <summary>Gets the folder names in the file's order.</summary>
    public List<string> Folders { get; } = [];

    /// <summary>Gets the stations in the file's order.</summary>
    public List<ImportEntry> Stations { get; } = [];

    /// <summary>Gets the entries left out while reading.</summary>
    public List<SkippedEntry> Skipped { get; } = [];
}
