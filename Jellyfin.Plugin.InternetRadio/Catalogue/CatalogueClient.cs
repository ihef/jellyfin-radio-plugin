using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.Catalogue;

/// <summary>
/// Talks to the Radio Browser catalogue (radio-browser.info) for the settings page's Find a
/// station search (D18). It finds the catalogue's servers the way the catalogue asks clients to,
/// sends a user agent that names the plugin, and keeps answers for a while so repeated searches
/// don't reach the catalogue again.
/// </summary>
public class CatalogueClient
{
    /// <summary>
    /// The most stations one search returns.
    /// </summary>
    public const int MaxResults = 50;

    /// <summary>
    /// The most genres taken from a station's catalogue tags.
    /// </summary>
    public const int MaxTags = 5;

    /// <summary>
    /// Environment variable that points the plugin at one catalogue address instead of the
    /// real servers. Only for testing against a stand-in.
    /// </summary>
    public const string TestUrlVariable = "INTERNETRADIO_CATALOGUE_URL";

    private const string DiscoveryHost = "all.api.radio-browser.info";
    private const int MaxCachedSearches = 200;
    private const int MaxServersTried = 3;

    private static readonly string[] _fallbackHosts = ["de1.api.radio-browser.info", "de2.api.radio-browser.info", "fi1.api.radio-browser.info", DiscoveryHost];

    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _serverListLife = TimeSpan.FromHours(1);
    private static readonly TimeSpan _searchLife = TimeSpan.FromHours(1);
    private static readonly TimeSpan _countryLife = TimeSpan.FromDays(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<CatalogueClient> _logger;
    private readonly ConcurrentDictionary<string, (DateTime Expires, IReadOnlyList<CatalogueStation> Stations)> _searches = new(StringComparer.Ordinal);
    private (DateTime Expires, IReadOnlyList<CatalogueCountry> Countries)? _countries;
    private (DateTime Expires, IReadOnlyList<string> Hosts)? _servers;

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogueClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="logger">The logger.</param>
    public CatalogueClient(IHttpClientFactory httpClientFactory, ILogger<CatalogueClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Gets the user agent sent to the catalogue, which asks each app to name itself.
    /// </summary>
    public static string UserAgent { get; } = "Jellyfin-InternetRadio/"
        + (typeof(CatalogueClient).Assembly.GetName().Version?.ToString() ?? "0");

    /// <summary>
    /// Searches the catalogue. Stations come most-voted first.
    /// </summary>
    /// <param name="name">Part of the station's name, or empty.</param>
    /// <param name="countryCode">A two-letter country code, or empty.</param>
    /// <param name="tag">Part of a tag, or empty.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Up to <see cref="MaxResults"/> stations.</returns>
    /// <exception cref="CatalogueUnavailableException">No catalogue server answered.</exception>
    public async Task<IReadOnlyList<CatalogueStation>> SearchAsync(string name, string countryCode, string tag, CancellationToken cancellationToken)
    {
        var key = string.Join('\n', name, countryCode, tag).ToLowerInvariant();
        if (_searches.TryGetValue(key, out var cached) && cached.Expires > DateTime.UtcNow)
        {
            return cached.Stations;
        }

        var query = new StringBuilder("/json/stations/search?limit=")
            .Append(MaxResults.ToString(CultureInfo.InvariantCulture))
            .Append("&order=votes&reverse=true&hidebroken=false");
        AddParameter(query, "name", name);
        AddParameter(query, "countrycode", countryCode);
        AddParameter(query, "tag", tag);

        using var document = await GetJsonAsync(query.ToString(), cancellationToken).ConfigureAwait(false);
        var stations = new List<CatalogueStation>();
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var station = ToStation(element);
                if (station is not null)
                {
                    stations.Add(station);
                }

                if (stations.Count == MaxResults)
                {
                    break;
                }
            }
        }

        if (_searches.Count >= MaxCachedSearches)
        {
            _searches.Clear();
        }

        _searches[key] = (DateTime.UtcNow + _searchLife, stations);
        return stations;
    }

    /// <summary>
    /// Gets the countries the catalogue has stations for, by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The countries.</returns>
    /// <exception cref="CatalogueUnavailableException">No catalogue server answered.</exception>
    public async Task<IReadOnlyList<CatalogueCountry>> GetCountriesAsync(CancellationToken cancellationToken)
    {
        var cached = _countries;
        if (cached is not null && cached.Value.Expires > DateTime.UtcNow)
        {
            return cached.Value.Countries;
        }

        var byCode = new Dictionary<string, CatalogueCountry>(StringComparer.Ordinal);
        using (var document = await GetJsonAsync("/json/countries", cancellationToken).ConfigureAwait(false))
        {
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in document.RootElement.EnumerateArray())
                {
                    var code = CountryCode(Text(element, "iso_3166_1"));
                    var countryName = Text(element, "name").Trim();
                    if (code.Length == 0 || countryName.Length == 0)
                    {
                        continue;
                    }

                    // The catalogue can list a country twice under two spellings; the counts add up.
                    var count = Number(element, "stationcount");
                    if (byCode.TryGetValue(code, out var known))
                    {
                        known.StationCount += count;
                        if (count > known.StationCount - count)
                        {
                            known.Name = countryName;
                        }
                    }
                    else
                    {
                        byCode[code] = new CatalogueCountry { Code = code, Name = countryName, StationCount = count };
                    }
                }
            }
        }

        // Older catalogue servers don't give codes with country names; their code list does.
        if (byCode.Count == 0)
        {
            using var codes = await GetJsonAsync("/json/countrycodes", cancellationToken).ConfigureAwait(false);
            if (codes.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in codes.RootElement.EnumerateArray())
                {
                    var code = CountryCode(Text(element, "name"));
                    if (code.Length > 0 && !byCode.ContainsKey(code))
                    {
                        byCode[code] = new CatalogueCountry { Code = code, Name = code, StationCount = Number(element, "stationcount") };
                    }
                }
            }
        }

        var countries = byCode.Values
            .Where(c => c.StationCount > 0)
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        _countries = (DateTime.UtcNow + _countryLife, countries);
        return countries;
    }

    /// <summary>
    /// Turns a catalogue code into a two-letter upper-case country code, or empty.
    /// </summary>
    /// <param name="value">The code.</param>
    /// <returns>The code, or empty when it isn't two letters.</returns>
    public static string CountryCode(string? value)
    {
        var code = value?.Trim().ToUpperInvariant() ?? string.Empty;
        return code.Length == 2 && code.All(c => c is >= 'A' and <= 'Z') ? code : string.Empty;
    }

    /// <summary>
    /// Gets the plugin's stream format for a catalogue codec, or null when the catalogue doesn't
    /// say. Returns an empty string for a codec the plugin can't play.
    /// </summary>
    /// <param name="codec">The catalogue's codec, such as MP3 or AAC+.</param>
    /// <param name="streamUrl">The stream address, to tell Ogg Opus from Ogg Vorbis.</param>
    /// <returns>The format, empty, or null.</returns>
    public static string? FormatFor(string? codec, string? streamUrl)
    {
        var c = codec?.Trim().ToUpperInvariant() ?? string.Empty;
        switch (c)
        {
            case "":
            case "UNKNOWN":
                return null;
            case "MP3":
                return StationFormats.Mp3;
            case "AAC":
            case "AAC+":
            case "AACP":
            case "HE-AAC":
                return StationFormats.Aac;
            case "OPUS":
                return StationFormats.Opus;
            case "OGG":
            case "VORBIS":
                return StationFormats.GuessFromUrl(streamUrl) == StationFormats.Opus ? StationFormats.Opus : StationFormats.Vorbis;
            default:
                return string.Empty;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the catalogue's codec for an HLS station names audio the
    /// plugin can't play, such as Opus or AC-3. FLAC plays (the server converts it, as it does
    /// all HLS); MP4, AAC, MP3, UNKNOWN and anything unfamiliar are left to the check on save.
    /// </summary>
    /// <param name="codec">The catalogue's codec.</param>
    /// <returns>True when the codec can't be played.</returns>
    public static bool IsUnplayableHlsCodec(string? codec)
    {
        var parts = (codec ?? string.Empty).ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var audio = parts.Where(p => !p.StartsWith("H.26", StringComparison.Ordinal) && p is not ("H264" or "H265" or "HEVC" or "AVC" or "MP4" or "M4A" or "UNKNOWN")).ToList();
        return audio.Count > 0
            && audio.All(p => p.Contains("OPUS", StringComparison.Ordinal)
                || p.Contains("VORBIS", StringComparison.Ordinal) || p.Contains("OGG", StringComparison.Ordinal)
                || p.Contains("AC3", StringComparison.Ordinal) || p.Contains("AC-3", StringComparison.Ordinal)
                || p.Contains("ALAC", StringComparison.Ordinal) || p.Contains("DTS", StringComparison.Ordinal));
    }

    /// <summary>
    /// Turns a catalogue station into what the search shows, or null when it has no usable
    /// name or stream address.
    /// </summary>
    /// <param name="element">The catalogue's station.</param>
    /// <returns>The station, or null.</returns>
    public static CatalogueStation? ToStation(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = OneLine(Text(element, "name"));
        if (name.Length > StationRules.MaxNameLength)
        {
            name = name[..StationRules.MaxNameLength].TrimEnd();
        }

        var streamUrl = WebUrl(Text(element, "url_resolved"));
        if (streamUrl.Length == 0)
        {
            streamUrl = WebUrl(Text(element, "url"));
        }

        if (name.Length == 0 || streamUrl.Length == 0)
        {
            return null;
        }

        var codec = OneLine(Text(element, "codec"));
        var hls = Number(element, "hls") == 1;
        var format = hls ? StationFormats.Hls : FormatFor(codec, streamUrl);
        var notPlayable = string.Empty;
        if (hls)
        {
            // The catalogue's resolved address for an HLS station can carry a token that
            // expires, so keep the station's own address; the check finds the best variant.
            var own = WebUrl(Text(element, "url"));
            streamUrl = own.Length > 0 ? own : streamUrl;
            // The catalogue often gives the container (MP4) or nothing for HLS, so refuse only
            // a codec the plugin can't play; the check on save reads the stream itself.
            if (IsUnplayableHlsCodec(codec))
            {
                notPlayable = $"HLS stream with {codec} audio, which the plugin can't play.";
            }
        }
        else if (format is { Length: 0 })
        {
            notPlayable = $"{codec} stream, which the plugin can't play.";
        }

        return new CatalogueStation
        {
            Uuid = OneLine(Text(element, "stationuuid")),
            Name = name,
            StreamUrl = streamUrl,
            LogoUrl = WebUrl(Text(element, "favicon")),
            HomepageUrl = WebUrl(Text(element, "homepage")),
            Tags = Tags(Text(element, "tags")),
            Country = OneLine(Text(element, "country")),
            CountryCode = CountryCode(Text(element, "countrycode")),
            Codec = codec,
            Format = format ?? string.Empty,
            Bitrate = Math.Max(0, Number(element, "bitrate")),
            Hls = hls,
            LastCheckOk = Number(element, "lastcheckok") == 1,
            NotPlayable = notPlayable,
            Votes = Math.Max(0, Number(element, "votes"))
        };
    }

    private static List<string> Tags(string tags)
    {
        var result = new List<string>();
        foreach (var raw in tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tag = OneLine(raw);
            if (tag.Length == 0 || tag.Length > StationRules.MaxGenreLength || result.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(tag);
            if (result.Count == MaxTags)
            {
                break;
            }
        }

        return result;
    }

    private static string WebUrl(string value)
    {
        var url = value.Trim();
        return url.Length <= StationRules.MaxUrlLength && StationRules.IsWebUrl(url) ? url : string.Empty;
    }

    private static string OneLine(string value) =>
        new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int Number(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n))
        {
            return n;
        }

        if (value.ValueKind == JsonValueKind.True)
        {
            return 1;
        }

        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
    }

    private static void AddParameter(StringBuilder query, string name, string value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            query.Append('&').Append(name).Append('=').Append(Uri.EscapeDataString(value));
        }
    }

    private async Task<JsonDocument> GetJsonAsync(string pathAndQuery, CancellationToken cancellationToken)
    {
        var bases = await GetServersAsync(cancellationToken).ConfigureAwait(false);
        var client = _httpClientFactory.CreateClient(NamedClient.Default);
        Exception? last = null;
        foreach (var baseUrl in bases.Take(MaxServersTried))
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_requestTimeout);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + pathAndQuery);
                request.Headers.UserAgent.Clear();
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                request.Headers.Accept.ParseAdd("application/json");
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    return await JsonDocument.ParseAsync(stream, default, timeout.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                last = ex;
            }
            catch (HttpRequestException ex)
            {
                last = ex;
            }
            catch (JsonException ex)
            {
                last = ex;
            }

            _logger.LogInformation("Radio Browser server {Server} didn't answer: {Message}", baseUrl, last.Message);
        }

        // Look the servers up again next time, in case the list went stale.
        _servers = null;
        throw new CatalogueUnavailableException("No Radio Browser server answered.", last ?? new HttpRequestException("No servers."));
    }

    // The catalogue asks clients to find its servers by looking up all.api.radio-browser.info
    // and naming each address it gives, then to pick one at random.
    private async Task<IReadOnlyList<string>> GetServersAsync(CancellationToken cancellationToken)
    {
        var testUrl = Environment.GetEnvironmentVariable(TestUrlVariable);
        if (!string.IsNullOrWhiteSpace(testUrl) && StationRules.IsWebUrl(testUrl))
        {
            return [testUrl.Trim().TrimEnd('/')];
        }

        var cached = _servers;
        if (cached is not null && cached.Value.Expires > DateTime.UtcNow)
        {
            return cached.Value.Hosts;
        }

        // Two searches at once may both look the servers up; that does no harm.
        var hosts = new List<string>();
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(DiscoveryHost, cancellationToken).ConfigureAwait(false);
            foreach (var address in addresses)
            {
                try
                {
                    var entry = await Dns.GetHostEntryAsync(address.ToString(), cancellationToken).ConfigureAwait(false);
                    var host = entry.HostName.TrimEnd('.').ToLowerInvariant();
                    if (host.EndsWith(".api.radio-browser.info", StringComparison.Ordinal) && !hosts.Contains(host))
                    {
                        hosts.Add(host);
                    }
                }
                catch (System.Net.Sockets.SocketException)
                {
                    // No name for this address; the others may have one.
                }
            }
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            _logger.LogInformation("Radio Browser server lookup failed: {Message}", ex.Message);
        }

        var shuffled = hosts.OrderBy(_ => Random.Shared.Next()).ToList();
        foreach (var fallback in _fallbackHosts)
        {
            if (!shuffled.Contains(fallback))
            {
                shuffled.Add(fallback);
            }
        }

        IReadOnlyList<string> bases = shuffled.Select(h => "https://" + h).ToList();
        _servers = (DateTime.UtcNow + _serverListLife, bases);
        return bases;
    }
}
