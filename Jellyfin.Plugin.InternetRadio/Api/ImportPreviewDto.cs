using System.Collections.Generic;
using Jellyfin.Plugin.InternetRadio.Import;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// What a load would do (SL-14). Nothing is saved until the administrator confirms.
/// </summary>
public class ImportPreviewDto
{
    /// <summary>Gets or sets the list revision to send back with Apply.</summary>
    public long Revision { get; set; }

    /// <summary>Gets or sets the kind of file: Station file, M3U playlist or PLS playlist.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the name the file gives itself, or empty.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the mode: add or replace.</summary>
    public string Mode { get; set; } = "add";

    /// <summary>Gets or sets the stations the load adds.</summary>
    public IReadOnlyList<PlannedStation> Added { get; set; } = [];

    /// <summary>Gets or sets the stations Replace keeps and gives the file's values to.</summary>
    public IReadOnlyList<PlannedStation> Changed { get; set; } = [];

    /// <summary>Gets or sets how many stations Replace keeps as they are.</summary>
    public int Unchanged { get; set; }

    /// <summary>Gets or sets the entries left out as duplicates.</summary>
    public IReadOnlyList<SkippedEntry> Duplicates { get; set; } = [];

    /// <summary>Gets or sets the folders the load adds.</summary>
    public IReadOnlyList<string> NewFolders { get; set; } = [];

    /// <summary>Gets or sets the folders Replace removes.</summary>
    public IReadOnlyList<string> RemovedFolders { get; set; } = [];

    /// <summary>Gets or sets the stations Replace removes.</summary>
    public IReadOnlyList<PlannedStation> Removed { get; set; } = [];

    /// <summary>Gets or sets the All stations setting the load sets, or null when it stays.</summary>
    public bool? ShowAllStationsFolder { get; set; }

    /// <summary>Gets or sets the entries the load skips, with the reason and place.</summary>
    public IReadOnlyList<SkippedEntry> Skipped { get; set; } = [];
}
