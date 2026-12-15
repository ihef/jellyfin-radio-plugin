namespace Jellyfin.Plugin.InternetRadio.Configuration;

/// <summary>
/// One station group. Each group with stations in it becomes a folder in the channel (CH-3).
/// </summary>
public class GroupConfig
{
    /// <summary>
    /// Gets or sets the group's ID, a GUID made when the group is added. It never changes, so
    /// renaming a group keeps its folder's item ID. The settings page may send a temporary ID
    /// for a new group; the server swaps it for a GUID when it saves.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the folder name shown in Jellyfin (required, up to 100 characters).
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the group's place in the folder order, from 0.
    /// </summary>
    public int SortIndex { get; set; }
}
