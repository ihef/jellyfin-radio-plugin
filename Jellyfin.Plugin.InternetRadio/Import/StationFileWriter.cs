using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Jellyfin.Plugin.InternetRadio.Configuration;

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// Writes the station list as a station file (SL-11), which loads back with nothing lost,
/// or as an M3U playlist for other apps (SL-7).
/// </summary>
public static class StationFileWriter
{
    /// <summary>
    /// Writes the list as a station file. Folders keep their order; stations are written
    /// folder by folder in channel order, then those in no folder. Settings left at their
    /// default are left out, as the format allows.
    /// </summary>
    /// <param name="config">The station list.</param>
    /// <param name="name">The name to give the file.</param>
    /// <returns>The JSON text.</returns>
    public static string WriteStationFile(PluginConfiguration config, string name)
    {
        ArgumentNullException.ThrowIfNull(config);
        var groups = Groups(config);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteString("format", StationFileReader.FormatName);
            w.WriteNumber("version", StationFileReader.Version);
            if (!string.IsNullOrEmpty(name))
            {
                w.WriteString("name", name);
            }

            w.WriteStartObject("settings");
            w.WriteBoolean("showAllStationsFolder", config.ShowAllStationsFolder);
            w.WriteEndObject();

            w.WriteStartArray("folders");
            foreach (var g in groups)
            {
                w.WriteStartObject();
                w.WriteString("name", g.Name);
                w.WriteEndObject();
            }

            w.WriteEndArray();

            w.WriteStartArray("stations");
            foreach (var (s, folder) in Ordered(config, groups))
            {
                w.WriteStartObject();
                w.WriteString("name", s.Name);
                w.WriteString("streamUrl", s.StreamUrl);
                WriteIfSet(w, "folder", folder);
                WriteIfSet(w, "format", s.Format);
                if (s.Genres is { Length: > 0 })
                {
                    w.WriteStartArray("genres");
                    foreach (var genre in s.Genres)
                    {
                        w.WriteStringValue(genre);
                    }

                    w.WriteEndArray();
                }

                WriteIfSet(w, "logoUrl", s.LogoUrl);
                WriteIfSet(w, "homepageUrl", s.HomepageUrl);
                WriteIfSet(w, "description", s.Description);
                if (!s.Enabled)
                {
                    w.WriteBoolean("enabled", false);
                }

                if (s.PlayThroughServer)
                {
                    w.WriteBoolean("playThroughServer", true);
                }

                WriteIfSet(w, "userAgent", s.UserAgent);
                if (string.Equals(s.Source, "RadioBrowser", StringComparison.Ordinal))
                {
                    WriteIfSet(w, "radioBrowserId", s.SourceRef);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    /// Writes the list as an extended M3U playlist with #EXTINF titles, tvg-logo and
    /// group-title, in channel order.
    /// </summary>
    /// <param name="config">The station list.</param>
    /// <returns>The playlist text.</returns>
    public static string WriteM3u(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var groups = Groups(config);
        var sb = new StringBuilder("#EXTM3U\n");
        foreach (var (s, folder) in Ordered(config, groups))
        {
            sb.Append("#EXTINF:-1");
            if (!string.IsNullOrEmpty(s.LogoUrl))
            {
                sb.Append(" tvg-logo=\"").Append(Attribute(s.LogoUrl)).Append('"');
            }

            if (folder.Length > 0)
            {
                sb.Append(" group-title=\"").Append(Attribute(folder)).Append('"');
            }

            sb.Append(',').Append(OneLine(s.Name)).Append('\n');
            sb.Append(OneLine(s.StreamUrl)).Append('\n');
        }

        return sb.ToString();
    }

    private static List<GroupConfig> Groups(PluginConfiguration config) =>
        (config.Groups ?? []).Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Name)).OrderBy(g => g.SortIndex).ToList();

    private static IEnumerable<(StationConfig Station, string Folder)> Ordered(PluginConfiguration config, List<GroupConfig> groups)
    {
        var stations = (config.Stations ?? []).Where(s => s is not null).OrderBy(s => s.SortIndex).ToList();
        var known = new HashSet<string>(groups.Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var g in groups)
        {
            foreach (var s in stations.Where(s => string.Equals(s.GroupId, g.Id, StringComparison.OrdinalIgnoreCase)))
            {
                yield return (s, g.Name);
            }
        }

        foreach (var s in stations.Where(s => !known.Contains(s.GroupId ?? string.Empty)))
        {
            yield return (s, string.Empty);
        }
    }

    private static void WriteIfSet(Utf8JsonWriter w, string field, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            w.WriteString(field, value);
        }
    }

    private static string OneLine(string? value) =>
        (value ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string Attribute(string value) => OneLine(value).Replace('"', '\'');
}
