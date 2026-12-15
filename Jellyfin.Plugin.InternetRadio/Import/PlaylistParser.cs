using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// Reads M3U, M3U8 and PLS lists of stations (SL-5): each entry becomes a station, with
/// #EXTINF titles and tvg-logo and group-title attributes where present.
/// </summary>
public static partial class PlaylistParser
{
    /// <summary>
    /// Reads a playlist's text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>What the playlist holds.</returns>
    /// <exception cref="ImportException">The text isn't a playlist.</exception>
    public static ImportFile Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var first = lines.Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
        if (first.Equals("[playlist]", StringComparison.OrdinalIgnoreCase))
        {
            return ReadPls(lines);
        }

        if (lines.Any(l => l.TrimStart().StartsWith("#EXT-X-", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ImportException("This file is the playlist of one HLS stream, not a list of stations. Add the station with its stream address instead.");
        }

        var hasHeader = first.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase);
        if (!hasHeader && !lines.Any(l => IsWebAddress(l.Trim())))
        {
            throw new ImportException("The file isn't an Internet Radio station file, an M3U playlist or a PLS playlist.");
        }

        return ReadM3u(lines);
    }

    private static ImportFile ReadM3u(string[] lines)
    {
        var file = new ImportFile { Kind = ImportFile.M3uKind };
        string? title = null, logo = null, group = null, agent = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                ReadExtInf(line, out title, out logo, out var groupTitle);
                if (groupTitle is not null)
                {
                    group = groupTitle;
                }

                continue;
            }

            if (line.StartsWith("#EXTGRP:", StringComparison.OrdinalIgnoreCase))
            {
                group = line[8..].Trim();
                continue;
            }

            if (line.StartsWith("#EXTVLCOPT:http-user-agent=", StringComparison.OrdinalIgnoreCase))
            {
                agent = line[27..].Trim();
                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            var place = string.Format(CultureInfo.InvariantCulture, "line {0}", i + 1);
            Add(file, place, line, title, logo, group, agent);
            title = logo = group = agent = null;
        }

        return file;
    }

    private static ImportFile ReadPls(string[] lines)
    {
        var file = new ImportFile { Kind = ImportFile.PlsKind };
        var files = new SortedDictionary<int, (string Url, int Line)>();
        var titles = new Dictionary<int, string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (key.StartsWith("File", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(key.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var fileNo))
            {
                files.TryAdd(fileNo, (value, i + 1));
            }
            else if (key.StartsWith("Title", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(key.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var titleNo))
            {
                titles.TryAdd(titleNo, value);
            }
        }

        foreach (var (no, (url, line)) in files)
        {
            var place = string.Format(CultureInfo.InvariantCulture, "line {0}", line);
            Add(file, place, url, titles.GetValueOrDefault(no), null, null, null);
        }

        return file;
    }

    private static void Add(ImportFile file, string place, string url, string? title, string? logo, string? group, string? agent)
    {
        var name = title?.Trim() ?? string.Empty;
        if (name.Length == 0 && Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
        {
            name = uri.Host;
        }

        if (file.Stations.Count >= StationFileReader.MaxStations)
        {
            file.Skipped.Add(new SkippedEntry(place, name, string.Format(CultureInfo.InvariantCulture, "A file can hold at most {0} stations.", StationFileReader.MaxStations)));
            return;
        }

        var folder = group?.Trim() ?? string.Empty;
        if (folder.Length > 0 && !file.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
        {
            file.Folders.Add(folder);
        }

        file.Stations.Add(new ImportEntry
        {
            Place = place,
            Name = name,
            StreamUrl = url,
            Folder = folder,
            LogoUrl = logo?.Trim() ?? string.Empty,
            UserAgent = agent ?? string.Empty
        });
    }

    // #EXTINF:-1 tvg-logo="https://..." group-title="Jazz",Station name
    private static void ReadExtInf(string line, out string? title, out string? logo, out string? group)
    {
        var body = line[8..];
        var comma = -1;
        var quoted = false;
        for (var i = 0; i < body.Length; i++)
        {
            if (body[i] == '"')
            {
                quoted = !quoted;
            }
            else if (body[i] == ',' && !quoted)
            {
                comma = i;
                break;
            }
        }

        var attributes = comma >= 0 ? body[..comma] : body;
        title = comma >= 0 ? body[(comma + 1)..].Trim() : null;
        logo = null;
        group = null;
        foreach (Match m in AttributeRegex().Matches(attributes))
        {
            var key = m.Groups[1].Value;
            if (key.Equals("tvg-logo", StringComparison.OrdinalIgnoreCase))
            {
                logo = m.Groups[2].Value;
            }
            else if (key.Equals("group-title", StringComparison.OrdinalIgnoreCase))
            {
                group = m.Groups[2].Value;
            }
        }
    }

    private static bool IsWebAddress(string line) =>
        line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || line.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("([A-Za-z0-9_-]+)=\"([^\"]*)\"")]
    private static partial Regex AttributeRegex();
}
