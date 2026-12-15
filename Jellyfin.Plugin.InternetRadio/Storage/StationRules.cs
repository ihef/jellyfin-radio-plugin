using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Streams;

namespace Jellyfin.Plugin.InternetRadio.Storage;

/// <summary>
/// Checks and tidies the station list before it is saved.
/// </summary>
public static class StationRules
{
    /// <summary>Longest station name.</summary>
    public const int MaxNameLength = 200;

    /// <summary>
    /// How many daily checks in a row a station can fail before it counts as unavailable (RF-4).
    /// </summary>
    public const int FailuresBeforeUnavailable = 3;

    /// <summary>Longest description.</summary>
    public const int MaxDescriptionLength = 4000;

    /// <summary>Longest address.</summary>
    public const int MaxUrlLength = 2048;

    /// <summary>Longest user agent.</summary>
    public const int MaxUserAgentLength = 300;

    /// <summary>Most genres on one station.</summary>
    public const int MaxGenres = 20;

    /// <summary>Longest genre.</summary>
    public const int MaxGenreLength = 100;

    /// <summary>Most stations in the list.</summary>
    public const int MaxStations = 2000;

    /// <summary>Longest group name.</summary>
    public const int MaxGroupNameLength = 100;

    /// <summary>Most groups.</summary>
    public const int MaxGroups = 200;

    /// <summary>
    /// The message for a station whose stream format is unknown: not set, not shown by the
    /// address, and not found by a stream check.
    /// </summary>
    public const string UnknownFormatMessage = "Neither the address nor a check of the stream shows the stream format, so pick it here.";

    /// <summary>
    /// Gets a value indicating whether an address is an absolute http or https address (NF-S1).
    /// </summary>
    /// <param name="value">The address.</param>
    /// <returns>True if it is.</returns>
    public static bool IsWebUrl(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrEmpty(uri.Host);
    }

    /// <summary>
    /// Checks a station list. Returns every problem, each tied to a station and a field.
    /// </summary>
    /// <param name="stations">The stations, in order.</param>
    /// <param name="groupIds">The IDs of the groups being saved with the stations, or null to
    /// skip the group check.</param>
    /// <returns>The problems; empty when the list can be saved.</returns>
    public static IReadOnlyList<StationError> Validate(IReadOnlyList<StationConfig?> stations, IReadOnlyCollection<string>? groupIds = null)
    {
        ArgumentNullException.ThrowIfNull(stations);
        var knownGroups = groupIds is null ? null : new HashSet<string>(groupIds, StringComparer.OrdinalIgnoreCase);

        var errors = new List<StationError>();
        if (stations.Count > MaxStations)
        {
            errors.Add(new StationError(-1, string.Empty, $"The list can hold at most {MaxStations} stations."));
            return errors;
        }

        for (var i = 0; i < stations.Count; i++)
        {
            var s = stations[i];
            if (s is null)
            {
                errors.Add(new StationError(i, string.Empty, "This station is empty."));
                continue;
            }

            var name = s.Name?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                errors.Add(new StationError(i, nameof(StationConfig.Name), "Enter a name."));
            }
            else if (name.Length > MaxNameLength)
            {
                errors.Add(new StationError(i, nameof(StationConfig.Name), $"Use at most {MaxNameLength} characters."));
            }

            var url = s.StreamUrl?.Trim() ?? string.Empty;
            if (url.Length == 0)
            {
                errors.Add(new StationError(i, nameof(StationConfig.StreamUrl), "Enter the stream address."));
            }
            else if (url.Length > MaxUrlLength || !IsWebUrl(url))
            {
                errors.Add(new StationError(i, nameof(StationConfig.StreamUrl), "Use a full address that starts with http:// or https://."));
            }

            if (!StationFormats.IsAllowed(s.Format))
            {
                errors.Add(new StationError(i, nameof(StationConfig.Format), "Pick a format from the list."));
            }

            CheckOptionalUrl(errors, i, nameof(StationConfig.LogoUrl), s.LogoUrl);
            CheckOptionalUrl(errors, i, nameof(StationConfig.HomepageUrl), s.HomepageUrl);

            if ((s.Description?.Length ?? 0) > MaxDescriptionLength)
            {
                errors.Add(new StationError(i, nameof(StationConfig.Description), $"Use at most {MaxDescriptionLength} characters."));
            }

            var genres = CleanGenres(s.Genres);
            if (genres.Length > MaxGenres || genres.Any(g => g.Length > MaxGenreLength))
            {
                errors.Add(new StationError(i, nameof(StationConfig.Genres), $"Use at most {MaxGenres} genres of up to {MaxGenreLength} characters each."));
            }

            var agent = s.UserAgent?.Trim() ?? string.Empty;
            if (agent.Length > MaxUserAgentLength || agent.Any(char.IsControl))
            {
                errors.Add(new StationError(i, nameof(StationConfig.UserAgent), $"Use one line of at most {MaxUserAgentLength} characters."));
            }

            var groupId = s.GroupId?.Trim() ?? string.Empty;
            if (knownGroups is not null && groupId.Length > 0 && !knownGroups.Contains(groupId))
            {
                errors.Add(new StationError(i, nameof(StationConfig.GroupId), "Pick a folder from the list."));
            }
        }

        return errors;
    }

    /// <summary>
    /// Checks the station groups. Each needs a name, and no two groups may share one.
    /// </summary>
    /// <param name="groups">The groups, in folder order.</param>
    /// <returns>The problems; empty when the groups can be saved.</returns>
    public static IReadOnlyList<GroupError> ValidateGroups(IReadOnlyList<GroupConfig?> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        var errors = new List<GroupError>();
        if (groups.Count > MaxGroups)
        {
            errors.Add(new GroupError(-1, $"There can be at most {MaxGroups} folders."));
            return errors;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            var name = g?.Name?.Trim() ?? string.Empty;
            if (g is null || name.Length == 0)
            {
                errors.Add(new GroupError(i, "Enter a folder name."));
                continue;
            }

            if (name.Length > MaxGroupNameLength || name.Any(char.IsControl))
            {
                errors.Add(new GroupError(i, $"Use one line of at most {MaxGroupNameLength} characters for the folder name."));
            }
            else if (!names.Add(name))
            {
                errors.Add(new GroupError(i, $"There is already a folder called {name}."));
            }

            var id = g.Id?.Trim() ?? string.Empty;
            if (id.Length > 0 && !ids.Add(id))
            {
                errors.Add(new GroupError(i, "Two folders have the same ID. Reload the page and try again."));
            }
        }

        return errors;
    }

    /// <summary>
    /// Tidies a list that is about to be saved: trims text, gives new stations an ID and dates,
    /// sets the order, and keeps the dates of stations that didn't change.
    /// </summary>
    /// <param name="incoming">The list being saved; changed in place.</param>
    /// <param name="previous">The list saved before, or null.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <param name="checks">Stream checks made for this save, keyed by the station objects in
    /// <paramref name="incoming"/>, or null. Stations without a new check keep their last check
    /// while their address and user agent stay the same; check values sent in are ignored.</param>
    public static void Normalize(PluginConfiguration incoming, PluginConfiguration? previous, DateTime nowUtc, IReadOnlyDictionary<StationConfig, StreamCheck>? checks = null)
    {
        ArgumentNullException.ThrowIfNull(incoming);

        var old = (previous?.Stations ?? [])
            .Where(s => s is not null && !string.IsNullOrEmpty(s.Id))
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var groupIds = NormalizeGroups(incoming);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<StationConfig>();
        foreach (var s in incoming.Stations ?? [])
        {
            if (s is null)
            {
                continue;
            }

            s.Name = s.Name?.Trim() ?? string.Empty;
            s.StreamUrl = s.StreamUrl?.Trim() ?? string.Empty;
            s.Format = s.Format?.Trim().ToLowerInvariant() ?? string.Empty;
            s.GroupId = groupIds.TryGetValue(s.GroupId?.Trim() ?? string.Empty, out var groupId) ? groupId : string.Empty;
            s.Genres = CleanGenres(s.Genres);
            s.LogoUrl = s.LogoUrl?.Trim() ?? string.Empty;
            s.HomepageUrl = s.HomepageUrl?.Trim() ?? string.Empty;
            s.Description = s.Description?.Trim() ?? string.Empty;
            s.UserAgent = s.UserAgent?.Trim() ?? string.Empty;
            s.Source = string.IsNullOrWhiteSpace(s.Source) ? "Manual" : s.Source.Trim();
            s.SourceRef = s.SourceRef?.Trim() ?? string.Empty;

            var id = s.Id?.Trim() ?? string.Empty;
            if (!Guid.TryParse(id, out var guid) || guid == Guid.Empty || seen.Contains(id))
            {
                id = Guid.NewGuid().ToString("D");
            }

            s.Id = id.ToLowerInvariant();
            seen.Add(s.Id);

            var key = StreamCheck.KeyFor(s);
            if (old.TryGetValue(s.Id, out var before))
            {
                s.AddedUtc = AsUtc(before.AddedUtc);
                s.ModifiedUtc = SameContent(before, s) ? AsUtc(before.ModifiedUtc) : nowUtc;
            }
            else
            {
                before = null;
                s.AddedUtc = nowUtc;
                s.ModifiedUtc = nowUtc;
            }

            if (before is not null && string.Equals(before.CheckedFor, key, StringComparison.Ordinal))
            {
                StreamCheck.CopyFields(before, s);
            }
            else
            {
                StreamCheck.Clear(s);
            }

            if (checks is not null && checks.TryGetValue(s, out var check) && string.Equals(check.For, key, StringComparison.Ordinal))
            {
                check.ApplyTo(s);

                // New stream values change the saved stream, so Jellyfin must rewrite it.
                if (before is not null && !StreamCheck.SameValues(before, s))
                {
                    s.ModifiedUtc = nowUtc;
                }
            }

            s.SortIndex = result.Count;
            result.Add(s);
        }

        incoming.Stations = [.. result];
        incoming.SchemaVersion = PluginConfiguration.CurrentSchemaVersion;
        incoming.Revision = (previous?.Revision ?? 0) + 1;
    }

    /// <summary>
    /// Gets a value indicating whether a saved station can go in the channel. Stations saved
    /// through the settings page always can; this guards against hand-edited files.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>True if it can.</returns>
    public static bool IsPlayable(StationConfig? station)
    {
        return station is not null
            && Guid.TryParse(station.Id, out _)
            && !string.IsNullOrWhiteSpace(station.Name)
            && IsWebUrl(station.StreamUrl)
            && StationFormats.IsAllowed(station.Format)
            && StationFormats.Effective(station) is { } format
            && !(format == StationFormats.Hls && IsRefusedHls(station));
    }

    // An HLS station whose check of its current address failed and never found its audio, such
    // as one loaded from a file that turned out DRM-protected (RS-2), can't play.
    private static bool IsRefusedHls(StationConfig station) =>
        string.IsNullOrEmpty(station.CheckedFormat)
        && !string.IsNullOrEmpty(station.CheckProblem)
        && string.Equals(station.CheckedFor, StreamCheck.KeyFor(station), StringComparison.Ordinal);

    /// <summary>
    /// Gets a value indicating whether the daily check found a station unavailable: it
    /// failed that many times in a row (RF-4). A good check, or a new address, clears it.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>True if it is unavailable.</returns>
    public static bool IsUnavailable(StationConfig? station) =>
        station is not null && station.FailedChecks >= FailuresBeforeUnavailable;

    /// <summary>
    /// Gets a value indicating whether a user agent can be sent as a header.
    /// </summary>
    /// <param name="agent">The user agent.</param>
    /// <returns>True if it can.</returns>
    public static bool IsSendableUserAgent(string? agent) =>
        !string.IsNullOrWhiteSpace(agent) && agent.Length <= MaxUserAgentLength && !agent.Any(char.IsControl);

    /// <summary>
    /// Makes sure a date read from the file counts as UTC.
    /// </summary>
    /// <param name="value">The date.</param>
    /// <returns>The date as UTC.</returns>
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    /// <summary>
    /// Tidies the groups: trims names, drops nameless groups, gives new groups a GUID and sets
    /// the order. Returns the IDs the groups came in with, mapped to the IDs they are saved
    /// with, so stations can follow a new group's temporary ID.
    /// </summary>
    private static Dictionary<string, string> NormalizeGroups(PluginConfiguration incoming)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var groups = new List<GroupConfig>();
        foreach (var g in incoming.Groups ?? [])
        {
            var name = g?.Name?.Trim() ?? string.Empty;
            if (g is null || name.Length == 0)
            {
                continue;
            }

            g.Name = name;
            var original = g.Id?.Trim() ?? string.Empty;
            var id = original;
            if (!Guid.TryParse(id, out var guid) || guid == Guid.Empty || seen.Contains(id))
            {
                id = Guid.NewGuid().ToString("D");
            }

            g.Id = id.ToLowerInvariant();
            seen.Add(g.Id);
            if (original.Length > 0)
            {
                map.TryAdd(original, g.Id);
            }

            g.SortIndex = groups.Count;
            groups.Add(g);
        }

        incoming.Groups = [.. groups];
        return map;
    }

    private static void CheckOptionalUrl(List<StationError> errors, int index, string field, string? value)
    {
        var v = value?.Trim() ?? string.Empty;
        if (v.Length > 0 && (v.Length > MaxUrlLength || !IsWebUrl(v)))
        {
            errors.Add(new StationError(index, field, "Use a full address that starts with http:// or https://, or leave it empty."));
        }
    }

    private static string[] CleanGenres(string[]? genres) =>
        (genres ?? [])
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Select(g => g.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static bool SameContent(StationConfig a, StationConfig b) =>
        string.Equals(a.Name, b.Name, StringComparison.Ordinal)
        && string.Equals(a.StreamUrl, b.StreamUrl, StringComparison.Ordinal)
        && string.Equals(a.Format ?? string.Empty, b.Format, StringComparison.Ordinal)
        && string.Equals(a.GroupId ?? string.Empty, b.GroupId, StringComparison.Ordinal)
        && (a.Genres ?? []).SequenceEqual(b.Genres, StringComparer.Ordinal)
        && string.Equals(a.LogoUrl ?? string.Empty, b.LogoUrl, StringComparison.Ordinal)
        && string.Equals(a.HomepageUrl ?? string.Empty, b.HomepageUrl, StringComparison.Ordinal)
        && string.Equals(a.Description ?? string.Empty, b.Description, StringComparison.Ordinal)
        && a.Enabled == b.Enabled
        && a.PlayThroughServer == b.PlayThroughServer
        && string.Equals(a.UserAgent ?? string.Empty, b.UserAgent, StringComparison.Ordinal);
}
