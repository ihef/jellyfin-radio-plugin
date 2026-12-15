using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// Reads the current song of a Radio France station (FIP and its web radios, France Inter, France
/// Info) from Radio France's livemeta address. Their Icecast streams carry no ICY titles.
/// </summary>
/// <remarks>
/// Station numbers and address forms come from the open-source projects rrradio and cliamp
/// (docs/dev-notes/song-data-sources.md). Not checked against Radio France's terms of use yet.
/// </remarks>
public sealed partial class RadioFranceReader
{
    private static readonly Dictionary<string, string> _stations = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fip"] = "7/fip_extended",
        ["fiprock"] = "64/fip_extended",
        ["fipjazz"] = "65/fip_extended",
        ["fipgroove"] = "66/fip_extended",
        ["fipworld"] = "69/fip_extended",
        ["fipnouveautes"] = "70/fip_extended",
        ["fipreggae"] = "71/fip_extended",
        ["fipelectro"] = "74/fip_extended",
        ["fipmetal"] = "77/fip_extended",
        ["franceinter"] = "1/inter_player",
        ["franceinfo"] = "2/info_player",
        ["francemusique"] = "4/musique_player",
        ["franceculture"] = "5/culture_player",
        ["mouv"] = "6/mouv_player",
    };

    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="RadioFranceReader"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public RadioFranceReader(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// Finds the livemeta address for a Radio France stream address.
    /// </summary>
    /// <param name="streamUrl">The stream address, such as https://icecast.radiofrance.fr/fip-hifi.aac.</param>
    /// <returns>The livemeta address, or null when the stream isn't a known Radio France station.</returns>
    public static string? MetadataUrlFor(string streamUrl)
    {
        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri)
            || !(uri.Host.EndsWith("radiofrance.fr", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("fipradio.fr", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        // icecast.radiofrance.fr/fip-hifi.aac, /fipjazz-midfi.mp3, stream.radiofrance.fr/fip/fip_hifi.m3u8
        var m = StreamNameRegex().Match(uri.AbsolutePath);
        if (!m.Success)
        {
            return null;
        }

        return _stations.TryGetValue(m.Groups["name"].Value, out var id)
            ? "https://api.radiofrance.fr/livemeta/live/" + id
            : null;
    }

    /// <summary>
    /// Reads the song from a livemeta reply.
    /// </summary>
    /// <param name="json">The reply.</param>
    /// <param name="song">The answer to fill in.</param>
    public static void Apply(string json, SongInfo song)
    {
        ArgumentNullException.ThrowIfNull(song);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("now", out var now) || now.ValueKind != JsonValueKind.Object)
        {
            song.Problem = "Radio France's reply has no current item";
            return;
        }

        var title = Text(now, "title");
        var artist = Text(now, "interpreters") ?? Text(now, "authors");
        var cover = Text(now, "cover");
        if (cover is not null && !cover.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            cover = "https://www.radiofrance.fr/pikapi/images/" + cover + "/400x400";
        }

        song.CoverUrl = cover;
        song.Raw = string.Join(" | ", new[] { Text(now, "firstLine"), Text(now, "secondLine"), title, artist }.Where(s => s is not null));
        if (title is not null && artist is not null)
        {
            song.Title = title;
            song.Artist = artist;
            return;
        }

        // Talk and news: firstLine names the programme.
        song.Show = Text(now, "firstLine") ?? title;
    }

    /// <summary>
    /// Fetches and reads the current song.
    /// </summary>
    /// <param name="metadataUrl">The livemeta address.</param>
    /// <param name="song">The answer to fill in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReadAsync(string metadataUrl, SongInfo song, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(song);
        song.Source = "Radio France API";
        using var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);
        using var request = new HttpRequestMessage(HttpMethod.Get, metadataUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", "Jellyfin-InternetRadio-NowPlaying/0.1");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        try
        {
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                song.Problem = string.Format(CultureInfo.InvariantCulture, "Radio France answered {0} {1}", (int)response.StatusCode, response.ReasonPhrase);
                return;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            Apply(json, song);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            song.Problem = "Couldn't read Radio France's address: " + ex.Message;
        }
    }

    private static string? Text(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var v))
        {
            return null;
        }

        string? s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString())),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    [GeneratedRegex(@"/(?<name>[a-z]+)(?:[-_/](?:hifi|midfi|lofi|[a-z]+_hifi)|\.)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StreamNameRegex();
}
