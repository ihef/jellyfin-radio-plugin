using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// Matches what a file holds against the station list and works out the list a load saves:
/// Add or Replace (SL-15), duplicates by normalised address (SL-6), folders by name.
/// </summary>
public static class StationImporter
{
    /// <summary>
    /// Works out what a load does.
    /// </summary>
    /// <param name="file">What the file holds.</param>
    /// <param name="current">The station list as saved.</param>
    /// <param name="replace">True for Replace, false for Add.</param>
    /// <returns>The plan.</returns>
    public static ImportPlan Plan(ImportFile file, PluginConfiguration current, bool replace)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(current);

        var plan = new ImportPlan { Kind = file.Kind, Name = file.Name, Replace = replace };
        plan.Skipped.AddRange(file.Skipped);

        var existing = (current.Stations ?? []).Where(s => s is not null).ToList();
        var existingGroups = (current.Groups ?? []).Where(g => g is not null).OrderBy(g => g.SortIndex).ToList();
        var groupName = existingGroups.ToDictionary(g => g.Id, g => g.Name, StringComparer.OrdinalIgnoreCase);

        // Folders: Add keeps the list's folders and adds the file's new ones after them;
        // Replace takes the file's folders in its order, reusing the IDs of folders with the same name.
        var groups = new List<GroupConfig>();
        if (!replace)
        {
            groups.AddRange(existingGroups.Select(g => new GroupConfig { Id = g.Id, Name = g.Name }));
        }

        foreach (var name in file.Folders)
        {
            if (groups.Any(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var same = existingGroups.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
            groups.Add(new GroupConfig { Id = same?.Id ?? Guid.NewGuid().ToString("D"), Name = same?.Name ?? name });
            if (same is null)
            {
                plan.NewFolders.Add(name);
            }
        }

        if (replace)
        {
            plan.RemovedFolders.AddRange(existingGroups.Where(g => !groups.Any(n => string.Equals(n.Id, g.Id, StringComparison.OrdinalIgnoreCase))).Select(g => g.Name));
        }

        var groupErrors = StationRules.ValidateGroups(groups);
        if (groupErrors.Count > 0)
        {
            throw new ImportException(groupErrors[0].Message);
        }

        var groupByName = groups.ToDictionary(g => g.Name, g => g.Id, StringComparer.OrdinalIgnoreCase);

        // Stations already in the list, by normalised address; Replace takes each once.
        var byAddress = new Dictionary<string, StationConfig>(StringComparer.Ordinal);
        foreach (var s in existing)
        {
            byAddress.TryAdd(NormaliseUrl(s.StreamUrl), s);
        }

        var stations = replace ? new List<StationConfig>() : existing.Select(s => s.Copy()).ToList();
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenInFile = new HashSet<string>(StringComparer.Ordinal);
        var now = DateTime.UtcNow;

        foreach (var entry in file.Stations)
        {
            var reason = EntryProblem(entry);
            if (reason is not null)
            {
                plan.Skipped.Add(new SkippedEntry(entry.Place, entry.Name, reason));
                continue;
            }

            var address = NormaliseUrl(entry.StreamUrl);
            if (!seenInFile.Add(address))
            {
                plan.Duplicates.Add(new SkippedEntry(entry.Place, entry.Name, "The same address is earlier in the file."));
                continue;
            }

            byAddress.TryGetValue(address, out var match);
            if (match is not null && !replace)
            {
                plan.Duplicates.Add(new SkippedEntry(entry.Place, entry.Name, string.Format(CultureInfo.InvariantCulture, "The address is already in the list as {0}.", match.Name)));
                continue;
            }

            if (stations.Count >= StationRules.MaxStations)
            {
                plan.Skipped.Add(new SkippedEntry(entry.Place, entry.Name, string.Format(CultureInfo.InvariantCulture, "The list can hold at most {0} stations.", StationRules.MaxStations)));
                continue;
            }

            var station = match?.Copy() ?? new StationConfig
            {
                Id = Guid.NewGuid().ToString("D"),
                AddedUtc = now,
                ModifiedUtc = now,
                Source = "Import"
            };
            var before = match?.Copy();
            Apply(entry, station, entry.Folder.Length > 0 ? groupByName[entry.Folder] : string.Empty);
            if (entry.RadioBrowserId.Length > 0)
            {
                station.Source = "RadioBrowser";
                station.SourceRef = entry.RadioBrowserId;
            }

            var planned = new PlannedStation(station.Name, entry.Folder.Length > 0 ? groups.First(g => g.Id == station.GroupId).Name : string.Empty);
            if (before is null)
            {
                plan.Added.Add(planned);
            }
            else
            {
                kept.Add(before.Id);
                if (SameSettings(before, station))
                {
                    plan.Unchanged++;
                }
                else
                {
                    plan.Changed.Add(planned);
                }
            }

            stations.Add(station);
        }

        if (replace)
        {
            plan.Removed.AddRange(existing
                .Where(s => !kept.Contains(s.Id))
                .Select(s => new PlannedStation(s.Name, groupName.GetValueOrDefault(s.GroupId ?? string.Empty) ?? string.Empty)));
        }

        // Add keeps the All stations setting, except on an empty list; Replace takes the file's.
        var showAll = current.ShowAllStationsFolder;
        if (file.ShowAllStationsFolder.HasValue && (replace || existing.Count == 0))
        {
            showAll = file.ShowAllStationsFolder.Value;
        }

        if (showAll != current.ShowAllStationsFolder)
        {
            plan.ShowAllStationsFolder = showAll;
        }

        // Stations keep the file's order within each folder; the channel sorts by folder.
        plan.Next = new PluginConfiguration
        {
            SchemaVersion = PluginConfiguration.CurrentSchemaVersion,
            Revision = current.Revision,
            Stations = [.. stations],
            Groups = [.. groups],
            ShowAllStationsFolder = showAll,
            HideUnavailableStations = current.HideUnavailableStations,
            ShowNowPlaying = current.ShowNowPlaying
        };
        return plan;
    }

    /// <summary>
    /// Normalises a stream address for finding duplicates (SL-6): scheme and host in lower
    /// case, the default port and a trailing slash dropped.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <returns>The normalised address.</returns>
    public static string NormaliseUrl(string? url)
    {
        var text = url?.Trim() ?? string.Empty;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            return text;
        }

        var port = uri.IsDefaultPort ? string.Empty : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        var path = uri.AbsolutePath.TrimEnd('/');
        return uri.Scheme.ToLowerInvariant() + "://" + uri.Host.ToLowerInvariant() + port + path + uri.Query;
    }

    // Why an entry can't become a station, or null when it can (SL-14).
    private static string? EntryProblem(ImportEntry entry)
    {
        var format = entry.Format;
        if (!StationFormats.IsAllowed(format))
        {
            return string.Format(CultureInfo.InvariantCulture, "The plugin doesn't know the stream format {0}.", format);
        }

        if (entry.Name.Length == 0)
        {
            return "The station has no name.";
        }

        if (!StationRules.IsWebUrl(entry.StreamUrl))
        {
            return "The stream address isn't a full address that starts with http:// or https://.";
        }

        var probe = new StationConfig();
        Apply(entry, probe, string.Empty);
        var errors = StationRules.Validate([probe]);
        if (errors.Count > 0)
        {
            var e = errors[0];
            var field = e.Field switch
            {
                nameof(StationConfig.Name) => "Name",
                nameof(StationConfig.StreamUrl) => "Stream address",
                nameof(StationConfig.LogoUrl) => "Logo address",
                nameof(StationConfig.HomepageUrl) => "Homepage address",
                nameof(StationConfig.Description) => "Description",
                nameof(StationConfig.Genres) => "Genres",
                nameof(StationConfig.UserAgent) => "User agent",
                _ => string.Empty
            };
            return field.Length > 0 ? field + ": " + e.Message : e.Message;
        }

        return null;
    }

    private static void Apply(ImportEntry entry, StationConfig station, string groupId)
    {
        station.Name = entry.Name;
        station.StreamUrl = entry.StreamUrl;
        station.Format = entry.Format;
        station.GroupId = groupId;
        station.Genres = entry.Genres;
        station.LogoUrl = entry.LogoUrl;
        station.HomepageUrl = entry.HomepageUrl;
        station.Description = entry.Description;
        station.Enabled = entry.Enabled;
        station.PlayThroughServer = entry.PlayThroughServer;
        station.UserAgent = entry.UserAgent;
    }

    private static bool SameSettings(StationConfig a, StationConfig b) =>
        string.Equals(a.Name, b.Name, StringComparison.Ordinal)
        && string.Equals(a.StreamUrl, b.StreamUrl, StringComparison.Ordinal)
        && string.Equals(a.Format ?? string.Empty, b.Format, StringComparison.Ordinal)
        && string.Equals(a.GroupId ?? string.Empty, b.GroupId, StringComparison.OrdinalIgnoreCase)
        && (a.Genres ?? []).SequenceEqual(b.Genres, StringComparer.Ordinal)
        && string.Equals(a.LogoUrl ?? string.Empty, b.LogoUrl, StringComparison.Ordinal)
        && string.Equals(a.HomepageUrl ?? string.Empty, b.HomepageUrl, StringComparison.Ordinal)
        && string.Equals(a.Description ?? string.Empty, b.Description, StringComparison.Ordinal)
        && a.Enabled == b.Enabled
        && a.PlayThroughServer == b.PlayThroughServer
        && string.Equals(a.UserAgent ?? string.Empty, b.UserAgent, StringComparison.Ordinal);
}
