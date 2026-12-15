using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// Reads text a load was given: an Internet Radio station file (SL-11), or an M3U or PLS
/// playlist (SL-5), told apart by content. Nothing touches the network.
/// </summary>
public static class StationFileReader
{
    /// <summary>The value of a station file's format field.</summary>
    public const string FormatName = "jellyfin-internet-radio-stations";

    /// <summary>The highest station file version this build reads.</summary>
    public const int Version = 1;

    /// <summary>The largest file a load takes, in characters (NF-S5).</summary>
    public const int MaxLength = 1024 * 1024;

    /// <summary>The most stations a file may hold.</summary>
    public const int MaxStations = 1000;

    /// <summary>
    /// Reads a file's text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>What the file holds.</returns>
    /// <exception cref="ImportException">The file can't be read at all.</exception>
    public static ImportFile Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ImportException("The file is empty.");
        }

        if (text.Length > MaxLength)
        {
            throw new ImportException("The file is larger than 1 MB.");
        }

        var trimmed = text.TrimStart('﻿', ' ', '\t', '\r', '\n');
        if (trimmed.StartsWith('{') || (trimmed.StartsWith('[') && !trimmed.StartsWith("[playlist]", StringComparison.OrdinalIgnoreCase)))
        {
            return ReadStationFile(trimmed);
        }

        return PlaylistParser.Read(trimmed);
    }

    private static ImportFile ReadStationFile(string text)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 16 });
        }
        catch (JsonException ex)
        {
            var line = ex.LineNumber.HasValue ? string.Format(CultureInfo.InvariantCulture, " near line {0}", ex.LineNumber.Value + 1) : string.Empty;
            throw new ImportException("The file isn't valid JSON" + line + ".", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !string.Equals(Text(root, "format"), FormatName, StringComparison.Ordinal))
            {
                throw new ImportException("This JSON file isn't an Internet Radio station file.");
            }

            if (!root.TryGetProperty("version", out var versionEl) || versionEl.ValueKind != JsonValueKind.Number
                || !versionEl.TryGetInt32(out var version) || version < 1)
            {
                throw new ImportException("The station file has no version number.");
            }

            if (version > Version)
            {
                throw new ImportException(string.Format(CultureInfo.InvariantCulture, "The station file is version {0}, and this plugin reads version {1}. Update the plugin to load it.", version, Version));
            }

            var file = new ImportFile { Kind = ImportFile.StationFileKind, Name = Text(root, "name").Trim() };
            if (root.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Object
                && settings.TryGetProperty("showAllStationsFolder", out var showAll)
                && showAll.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                file.ShowAllStationsFolder = showAll.GetBoolean();
            }

            if (root.TryGetProperty("folders", out var folders) && folders.ValueKind == JsonValueKind.Array)
            {
                foreach (var f in folders.EnumerateArray())
                {
                    var name = (f.ValueKind == JsonValueKind.String ? f.GetString() : Text(f, "name"))?.Trim() ?? string.Empty;
                    if (name.Length > 0 && !file.Folders.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        file.Folders.Add(name);
                    }
                }
            }

            if (!root.TryGetProperty("stations", out var stations) || stations.ValueKind != JsonValueKind.Array)
            {
                throw new ImportException("The station file has no list of stations.");
            }

            var n = 0;
            foreach (var s in stations.EnumerateArray())
            {
                n++;
                var place = string.Format(CultureInfo.InvariantCulture, "station {0}", n);
                if (n > MaxStations)
                {
                    file.Skipped.Add(new SkippedEntry(place, Text(s, "name"), string.Format(CultureInfo.InvariantCulture, "A file can hold at most {0} stations.", MaxStations)));
                    continue;
                }

                if (s.ValueKind != JsonValueKind.Object)
                {
                    file.Skipped.Add(new SkippedEntry(place, string.Empty, "This entry isn't a station."));
                    continue;
                }

                var entry = new ImportEntry
                {
                    Place = place,
                    Name = Text(s, "name").Trim(),
                    StreamUrl = Text(s, "streamUrl").Trim(),
                    Folder = Text(s, "folder").Trim(),
                    Format = Text(s, "format").Trim().ToLowerInvariant(),
                    LogoUrl = Text(s, "logoUrl").Trim(),
                    HomepageUrl = Text(s, "homepageUrl").Trim(),
                    Description = Text(s, "description").Trim(),
                    UserAgent = Text(s, "userAgent").Trim(),
                    RadioBrowserId = Text(s, "radioBrowserId").Trim(),
                    Enabled = Flag(s, "enabled", true),
                    PlayThroughServer = Flag(s, "playThroughServer", false)
                };

                if (s.TryGetProperty("genres", out var genres))
                {
                    entry.Genres = genres.ValueKind switch
                    {
                        JsonValueKind.Array => genres.EnumerateArray().Where(g => g.ValueKind == JsonValueKind.String).Select(g => g.GetString()!.Trim()).Where(g => g.Length > 0).ToArray(),
                        JsonValueKind.String => genres.GetString()!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                        _ => []
                    };
                }

                // A folder a station names that the folder list doesn't is added after the others.
                if (entry.Folder.Length > 0 && !file.Folders.Contains(entry.Folder, StringComparer.OrdinalIgnoreCase))
                {
                    file.Folders.Add(entry.Folder);
                }

                file.Stations.Add(entry);
            }

            return file;
        }
    }

    private static string Text(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? string.Empty
                : string.Empty;
    }

    private static bool Flag(JsonElement element, string name, bool fallback)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;
    }
}
