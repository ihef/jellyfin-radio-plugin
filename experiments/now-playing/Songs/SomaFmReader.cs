using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// Reads the current song of a SomaFM channel from SomaFM's song list
/// (<c>https://somafm.com/songs/{channel}.json</c>). Unlike the ICY title, it isn't cut short, it
/// gives the album, and it works for SomaFM's HLS streams, which carry no ICY titles.
/// </summary>
/// <remarks>Address and field names from the open-source project rrradio (docs/dev-notes/song-data-sources.md).</remarks>
public sealed partial class SomaFmReader
{
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="SomaFmReader"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public SomaFmReader(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// Finds the song list address for a SomaFM stream address.
    /// </summary>
    /// <param name="streamUrl">A stream address such as https://ice5.somafm.com/groovesalad-128-mp3
    /// or https://hls.somafm.com/hls/groovesalad/FLAC/program.m3u8.</param>
    /// <returns>The song list address, or null when the stream isn't SomaFM's.</returns>
    public static string? MetadataUrlFor(string streamUrl)
    {
        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri)
            || !uri.Host.EndsWith("somafm.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? channel = null;
        var hls = Array.FindIndex(segments, s => s.Equals("hls", StringComparison.OrdinalIgnoreCase));
        if (hls >= 0 && hls + 1 < segments.Length)
        {
            channel = segments[hls + 1];
        }
        else if (segments.Length > 0)
        {
            // groovesalad-128-mp3, secretagent130.pls, u80s-256-mp3
            channel = ChannelRegex().Match(segments[^1]).Groups["channel"].Value;
        }

        return string.IsNullOrEmpty(channel) ? null : "https://somafm.com/songs/" + Uri.EscapeDataString(channel.ToLowerInvariant()) + ".json";
    }

    /// <summary>
    /// Reads a song list reply into the answer.
    /// </summary>
    /// <param name="json">The reply.</param>
    /// <param name="song">The answer to fill in.</param>
    public static void Apply(string json, SongInfo song)
    {
        ArgumentNullException.ThrowIfNull(song);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("songs", out var songs) || songs.ValueKind != JsonValueKind.Array || songs.GetArrayLength() == 0)
        {
            song.Problem = "SomaFM's song list is empty";
            return;
        }

        var now = songs[0];
        song.Title = Text(now, "title");
        song.Artist = Text(now, "artist");
        song.Album = Text(now, "album");
        song.CoverUrl = Text(now, "albumArt");
        song.Raw = string.Join(" | ", new[] { song.Artist, song.Title, song.Album }.Where(s => s is not null));
        if (song.Title is null)
        {
            song.Problem = "SomaFM's song list has no title";
        }
    }

    /// <summary>
    /// Fetches and reads the current song.
    /// </summary>
    /// <param name="metadataUrl">The song list address.</param>
    /// <param name="song">The answer to fill in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when a title was found.</returns>
    public async Task<bool> ReadAsync(string metadataUrl, SongInfo song, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(song);
        song.Source = "SomaFM song list";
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
                song.Problem = string.Format(CultureInfo.InvariantCulture, "SomaFM answered {0} {1}", (int)response.StatusCode, response.ReasonPhrase);
                return false;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            Apply(json, song);
            return song.Title is not null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            song.Problem = "Couldn't read SomaFM's song list: " + ex.Message;
            return false;
        }
    }

    private static string? Text(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var s = v.GetString();
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    [GeneratedRegex(@"^(?<channel>[a-z0-9]+?)(?:-?\d+)?(?:-[a-z0-9]+)*(?:\.[a-z0-9]+)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ChannelRegex();
}
