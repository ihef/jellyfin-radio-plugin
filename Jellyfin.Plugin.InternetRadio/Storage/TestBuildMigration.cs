using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Jellyfin.Plugin.InternetRadio.Configuration;

namespace Jellyfin.Plugin.InternetRadio.Storage;

/// <summary>
/// Converts the station list saved by test builds 0.1.0.0 to 0.3.0.0, which had fixed
/// fields (Overview, Container, Codec, ConvertOnServer) and text IDs, into the version 1 list.
/// </summary>
public static class TestBuildMigration
{
    /// <summary>
    /// Reads the old file and returns the converted list. Old stations keep their names,
    /// addresses and descriptions, get new IDs, and keep their "via server" setting as
    /// Play through server.
    /// </summary>
    /// <param name="xmlPath">The plugin's configuration file.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>The converted configuration.</returns>
    public static PluginConfiguration Convert(string? xmlPath, DateTime nowUtc)
    {
        var old = ReadOldStations(xmlPath);
        if (IsFipList(old))
        {
            old = TestBuildStations();
        }

        var stations = old
            .Where(o => !string.IsNullOrWhiteSpace(o.StreamUrl))
            .Select((o, i) => new StationConfig
            {
                Id = Guid.NewGuid().ToString("D"),
                Name = string.IsNullOrWhiteSpace(o.Name) ? o.Id : o.Name.Trim(),
                StreamUrl = o.StreamUrl.Trim(),
                Description = TidyDescription(o.Overview),
                Format = ToFormat(o.Codec, o.Container),
                PlayThroughServer = o.ConvertOnServer,
                Enabled = true,
                SortIndex = i,
                AddedUtc = nowUtc,
                ModifiedUtc = nowUtc,
                Source = "Manual"
            })
            .ToArray();

        return new PluginConfiguration
        {
            SchemaVersion = PluginConfiguration.CurrentSchemaVersion,
            Revision = 1,
            Stations = stations
        };
    }

    private static List<OldStation> ReadOldStations(string? xmlPath)
    {
        var list = new List<OldStation>();
        if (string.IsNullOrEmpty(xmlPath) || !File.Exists(xmlPath))
        {
            return list;
        }

        try
        {
            var doc = XDocument.Load(xmlPath);
            foreach (var e in doc.Descendants("Stations").Elements("StationConfig"))
            {
                list.Add(new OldStation(
                    Text(e, "Id"),
                    Text(e, "Name"),
                    Text(e, "Overview"),
                    Text(e, "StreamUrl"),
                    Text(e, "Container"),
                    Text(e, "Codec"),
                    string.Equals(Text(e, "ConvertOnServer"), "true", StringComparison.OrdinalIgnoreCase)));
            }
        }
        catch (XmlException)
        {
            list.Clear();
        }
        catch (IOException)
        {
            list.Clear();
        }

        return list;
    }

    // The test stations' descriptions said "always converted by the server"; Play through
    // server passes the stream on without converting it, so the wording changes with it.
    private static string TidyDescription(string overview) =>
        overview.Trim().Replace("always converted by the server", "played through the server", StringComparison.Ordinal);

    private static string Text(XElement e, string name) => e.Element(name)?.Value ?? string.Empty;

    private static string ToFormat(string codec, string container)
    {
        var value = string.IsNullOrWhiteSpace(codec) ? container : codec;
        return value.Trim().ToLowerInvariant() switch
        {
            "mp3" => StationFormats.Mp3,
            "aac" => StationFormats.Aac,
            "vorbis" or "ogg" => StationFormats.Vorbis,
            "opus" => StationFormats.Opus,
            _ => string.Empty
        };
    }

    // 0.1.0.0 and 0.2.0.0 saved four FIP stations. If that list is still there unchanged,
    // use the four different stations that 0.3.0.0 has instead, as 0.3.0.0 did.
    private static bool IsFipList(List<OldStation> stations)
    {
        string[] ids = ["fip-aac", "fip-mp3", "fip-aac-server", "fip-mp3-server"];
        return stations.Count == 4 && stations.Select(s => s.Id).SequenceEqual(ids, StringComparer.Ordinal);
    }

    private static List<OldStation> TestBuildStations() =>
    [
        new("fip-aac", "FIP (AAC)", "FIP from Radio France, high-quality AAC stream, passed on as it is.", "https://icecast.radiofrance.fr/fip-hifi.aac", "aac", "aac", false),
        new("somafm-secretagent-mp3", "SomaFM Secret Agent (MP3)", "SomaFM Secret Agent, spy-film lounge music, MP3 stream, passed on as it is.", "https://ice5.somafm.com/secretagent-128-mp3", "mp3", "mp3", false),
        new("kexp-aac-server", "KEXP (AAC, via server)", "KEXP Seattle, DJ-hosted music radio, AAC stream, played through the server.", "https://kexp.streamguys1.com/kexp160.aac", "aac", "aac", true),
        new("somafm-groovesalad-mp3-server", "SomaFM Groove Salad (MP3, via server)", "SomaFM Groove Salad, ambient and downtempo electronica, MP3 stream, played through the server.", "https://ice5.somafm.com/groovesalad-128-mp3", "mp3", "mp3", true)
    ];

    private sealed record OldStation(string Id, string Name, string Overview, string StreamUrl, string Container, string Codec, bool ConvertOnServer);
}
