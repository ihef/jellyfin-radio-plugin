using System;
using Jellyfin.Plugin.InternetRadio.Configuration;

namespace Jellyfin.Plugin.InternetRadio.Channel;

/// <summary>
/// One folder or station in the channel's layout.
/// </summary>
/// <param name="ItemId">The channel item ID.</param>
/// <param name="Name">The name shown.</param>
/// <param name="SortName">The sort name that keeps the order (All stations, groups, stations).</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="Group">The group, for a group folder.</param>
/// <param name="Station">The station, for a station item.</param>
/// <param name="IsGroupCopy">True for a station's copy in its group folder.</param>
public sealed record LayoutEntry(
    string ItemId,
    string Name,
    string SortName,
    bool IsFolder,
    GroupConfig? Group,
    StationConfig? Station,
    bool IsGroupCopy)
{
    /// <summary>
    /// Makes a folder entry.
    /// </summary>
    /// <param name="itemId">The channel item ID.</param>
    /// <param name="name">The name.</param>
    /// <param name="sortName">The sort name.</param>
    /// <param name="group">The group, or null for All stations.</param>
    /// <returns>The entry.</returns>
    public static LayoutEntry ForFolder(string itemId, string name, string sortName, GroupConfig? group) =>
        new(itemId, name, sortName, true, group, null, false);

    /// <summary>
    /// Makes a station entry.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <param name="groupCopy">True for the station's copy in its group folder.</param>
    /// <returns>The entry.</returns>
    public static LayoutEntry ForStation(StationConfig station, bool groupCopy)
    {
        ArgumentNullException.ThrowIfNull(station);
        return new(
            groupCopy ? ChannelItemFactory.GroupCopyItemId(station) : ChannelItemFactory.StationItemId(station),
            station.Name,
            ChannelLayout.StationSortName(station),
            false,
            null,
            station,
            groupCopy);
    }
}
