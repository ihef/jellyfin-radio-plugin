namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// A station in a preview.
/// </summary>
/// <param name="Name">The station's name.</param>
/// <param name="Folder">The folder's name, or empty.</param>
public sealed record PlannedStation(string Name, string Folder);
