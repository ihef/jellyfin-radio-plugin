namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// An entry a load leaves out, with the reason (SL-14, NF-E3).
/// </summary>
/// <param name="Place">Where it is in the file, such as "station 4" or "line 12".</param>
/// <param name="Name">The entry's name, or empty.</param>
/// <param name="Reason">Why it was left out.</param>
public sealed record SkippedEntry(string Place, string Name, string Reason);
