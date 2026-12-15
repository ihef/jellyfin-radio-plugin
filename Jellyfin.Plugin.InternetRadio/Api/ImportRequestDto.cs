namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// A file to load: its text, read in the browser, and how it meets the list (SL-13 to SL-15).
/// </summary>
public class ImportRequestDto
{
    /// <summary>Gets or sets the file's text: a station file, M3U or PLS. At most 1 MB.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets the mode: "add" (the default) or "replace".</summary>
    public string Mode { get; set; } = "add";

    /// <summary>Gets or sets the list revision the preview returned; used by Apply.</summary>
    public long Revision { get; set; }
}
