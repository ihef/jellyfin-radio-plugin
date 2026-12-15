using System.Collections.Generic;
using Jellyfin.Plugin.InternetRadio.Configuration;

#pragma warning disable CA1002 // Plain data lists, filled in one place.

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// How a load would change the station list: what the preview shows (SL-14), and the list
/// to save when the administrator confirms.
/// </summary>
public sealed class ImportPlan
{
    /// <summary>Gets or sets the kind of file.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the name the file gives itself.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the load replaces the list.</summary>
    public bool Replace { get; set; }

    /// <summary>Gets the stations the load adds.</summary>
    public List<PlannedStation> Added { get; } = [];

    /// <summary>Gets the stations Replace keeps and gives the file's values to.</summary>
    public List<PlannedStation> Changed { get; } = [];

    /// <summary>Gets or sets how many stations Replace keeps as they are.</summary>
    public int Unchanged { get; set; }

    /// <summary>Gets the entries left out because their address is already in the list or earlier in the file (SL-6).</summary>
    public List<SkippedEntry> Duplicates { get; } = [];

    /// <summary>Gets the folders the load adds.</summary>
    public List<string> NewFolders { get; } = [];

    /// <summary>Gets the folders Replace removes.</summary>
    public List<string> RemovedFolders { get; } = [];

    /// <summary>Gets the stations Replace removes.</summary>
    public List<PlannedStation> Removed { get; } = [];

    /// <summary>Gets or sets the All stations setting the load sets, or null when it stays as it is.</summary>
    public bool? ShowAllStationsFolder { get; set; }

    /// <summary>Gets the entries the load skips, with the reason.</summary>
    public List<SkippedEntry> Skipped { get; } = [];

    /// <summary>Gets or sets the list to save.</summary>
    public PluginConfiguration Next { get; set; } = new();
}
