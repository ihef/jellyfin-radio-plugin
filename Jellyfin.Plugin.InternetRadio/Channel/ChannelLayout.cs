using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;

namespace Jellyfin.Plugin.InternetRadio.Channel;

/// <summary>
/// Works out what each folder of the channel holds (CH-3 to CH-6). The channel answers
/// Jellyfin from it, and the sync worker uses it to find the items Jellyfin saved.
/// </summary>
/// <remarks>
/// With the All stations folder shown, the channel's top holds All stations and then one
/// folder per group that has stations. Every station's main item sits in All stations, and a
/// station in a group also has a copy in its group's folder. With All stations hidden, each
/// station's main item sits in its group's folder, or at the top after the folders when it has
/// no group, and there are no copies; turning the setting back on moves the main items back,
/// so favourites and play counts on them stay.
/// </remarks>
public static class ChannelLayout
{
    /// <summary>
    /// Gets the stations that go in the channel: enabled and complete, and not unavailable
    /// when Hide unavailable stations is on (RF-4), in the list's order.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <returns>The stations.</returns>
    public static IReadOnlyList<StationConfig> VisibleStations(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return (config.Stations ?? [])
            .Where(s => s is not null && s.Enabled && StationRules.IsPlayable(s)
                && !(config.HideUnavailableStations && StationRules.IsUnavailable(s)))
            .ToList();
    }

    /// <summary>
    /// Gets what one folder holds, in display order.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <param name="folderId">The folder's channel item ID, or null or empty for the channel's top.</param>
    /// <returns>The folder's entries.</returns>
    public static IReadOnlyList<LayoutEntry> Children(PluginConfiguration config, string? folderId)
    {
        ArgumentNullException.ThrowIfNull(config);

        var stations = VisibleStations(config);
        var groups = (config.Groups ?? []).Where(g => g is not null && !string.IsNullOrEmpty(g.Id)).ToList();
        var groupIds = groups.Select(g => g.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool InGroup(StationConfig s, string groupId) => string.Equals(s.GroupId, groupId, StringComparison.OrdinalIgnoreCase);
        bool HasGroup(StationConfig s) => !string.IsNullOrEmpty(s.GroupId) && groupIds.Contains(s.GroupId);
        var showAll = config.ShowAllStationsFolder;

        if (string.IsNullOrEmpty(folderId))
        {
            var top = new List<LayoutEntry>();
            if (showAll)
            {
                top.Add(LayoutEntry.ForFolder(ChannelItemFactory.AllStationsFolderId, ChannelItemFactory.AllStationsFolderName, "0", null));
            }

            // A group with no stations to show has no folder: an empty folder only confuses.
            foreach (var g in groups.Where(g => stations.Any(s => InGroup(s, g.Id))))
            {
                top.Add(LayoutEntry.ForFolder(ChannelItemFactory.GroupFolderId(g), g.Name, "1" + Number(g.SortIndex), g));
            }

            if (!showAll)
            {
                top.AddRange(stations.Where(s => !HasGroup(s)).Select(s => LayoutEntry.ForStation(s, false)));
            }

            return top;
        }

        if (string.Equals(folderId, ChannelItemFactory.AllStationsFolderId, StringComparison.Ordinal))
        {
            return showAll ? stations.Select(s => LayoutEntry.ForStation(s, false)).ToList() : [];
        }

        if (folderId.StartsWith(ChannelItemFactory.GroupFolderIdPrefix, StringComparison.Ordinal))
        {
            var groupId = folderId[ChannelItemFactory.GroupFolderIdPrefix.Length..];
            if (!groupIds.Contains(groupId))
            {
                return [];
            }

            return stations.Where(s => InGroup(s, groupId)).Select(s => LayoutEntry.ForStation(s, showAll)).ToList();
        }

        return [];
    }

    /// <summary>
    /// Gets every folder and station item the channel shows, the channel's top first and then
    /// each folder in order, with the folder each sits in.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <returns>The entries and their folders (null for the channel's top).</returns>
    public static IReadOnlyList<(string? FolderId, LayoutEntry Entry)> All(PluginConfiguration config)
    {
        var result = new List<(string?, LayoutEntry)>();
        var top = Children(config, null);
        result.AddRange(top.Select(e => ((string?)null, e)));
        foreach (var folder in top.Where(e => e.IsFolder))
        {
            result.AddRange(Children(config, folder.ItemId).Select(e => ((string?)folder.ItemId, e)));
        }

        return result;
    }

    /// <summary>
    /// Gets the sort name for a station: its place in the list. Clients sort the channel by
    /// name, so the sort name keeps the list's order whatever sort the client asks for (CH-5).
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The sort name.</returns>
    public static string StationSortName(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        return "2" + Number(station.SortIndex);
    }

    private static string Number(int value) => value.ToString("D5", CultureInfo.InvariantCulture);
}
