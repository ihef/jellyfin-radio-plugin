using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// Checks a station's stream when it is saved: opens it, reads the first few kilobytes and
/// learns the codec, sample rate, bitrate and channels. Players such as Sonos only take a
/// stream as it is when these are known (MS-5).
/// </summary>
public class StreamProbe
{
    /// <summary>
    /// The most bytes a check reads before it gives up looking for frames.
    /// </summary>
    public const int MaxBytes = 128 * 1024;

    /// <summary>
    /// The most bytes read of a playlist.
    /// </summary>
    public const int MaxPlaylistBytes = 256 * 1024;

    /// <summary>
    /// How many playlists a station's address may lead through before its stream.
    /// </summary>
    public const int MaxPlaylistHops = 3;

    /// <summary>
    /// The longest one check may take.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<StreamProbe> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamProbe"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="logger">The logger.</param>
    public StreamProbe(IHttpClientFactory httpClientFactory, ILogger<StreamProbe> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Checks a station's stream. A playlist address (PLS, M3U, ASX, XSPF) is followed to the
    /// stream it names, and an HLS playlist is checked as HLS (RS-1 to RS-3, D19).
    /// </summary>
    /// <param name="station">The station, with its address trimmed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the check found. Never throws for a stream problem.</returns>
    public async Task<StreamCheck> CheckAsync(StationConfig station, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(station);
        var key = StreamCheck.KeyFor(station);
        var url = station.StreamUrl.Trim();
        var agent = station.UserAgent;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var resolved = string.Empty;
            for (var hop = 0; hop <= MaxPlaylistHops; hop++)
            {
                using var response = await SendAsync(url, agent, timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return Failed(key, string.Format(CultureInfo.InvariantCulture, "The station answered with error {0}.", (int)response.StatusCode));
                }

                var finalUri = response.RequestMessage?.RequestUri ?? new Uri(url);
                var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? string.Empty;
                var buffer = new byte[MaxBytes];
                var filled = 0;
                var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    filled = await FillAsync(stream, buffer, 0, 16, timeout.Token).ConfigureAwait(false);
                    if (StreamPlaylist.LooksLikeText(buffer.AsSpan(0, filled), mediaType))
                    {
                        var text = await ReadTextAsync(stream, buffer, filled, timeout.Token).ConfigureAwait(false);
                        if (StreamPlaylist.IsHls(text))
                        {
                            return await CheckHlsAsync(key, text, finalUri, resolved, agent, mediaType, timeout.Token).ConfigureAwait(false);
                        }

                        if (mediaType.Contains("html", StringComparison.Ordinal) || text.TrimStart().StartsWith("<!", StringComparison.Ordinal)
                            || text.TrimStart().StartsWith("<html", StringComparison.OrdinalIgnoreCase))
                        {
                            return Failed(key, "The address leads to a web page, not to a stream or a playlist.");
                        }

                        var entries = StreamPlaylist.Entries(text, finalUri);
                        var next = entries.Count > 0 ? entries[0] : null;
                        if (next is null)
                        {
                            return Failed(key, "The address leads to a playlist with no stream address in it.");
                        }

                        url = next;
                        resolved = next;
                        continue;
                    }

                    while (true)
                    {
                        var found = AudioFrameReader.Read(buffer.AsSpan(0, filled));
                        if (found is not null)
                        {
                            return Succeeded(key, found.Value, response.Headers, resolved, finalUri.AbsoluteUri, mediaType);
                        }

                        if (filled >= buffer.Length)
                        {
                            break;
                        }

                        var read = await stream.ReadAsync(buffer.AsMemory(filled), timeout.Token).ConfigureAwait(false);
                        if (read == 0)
                        {
                            break;
                        }

                        filled += read;
                    }
                }

                return Failed(key, filled == 0
                    ? "The station sent no sound."
                    : "The stream isn't MP3, AAC, Ogg Vorbis or Ogg Opus that the plugin can read.");
            }

            return Failed(key, "The address leads from one playlist to another too many times.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed(key, "The station didn't send enough sound within 10 seconds.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogInformation("Stream check for {Station} failed: {Message}", station.Name, ex.Message);
            return Failed(key, "The station couldn't be reached from the Jellyfin server.");
        }
        catch (UriFormatException)
        {
            return Failed(key, "The address isn't a full address that starts with http:// or https://.");
        }
    }

    private static async Task<int> FillAsync(System.IO.Stream stream, byte[] buffer, int filled, int atLeast, CancellationToken cancellationToken)
    {
        while (filled < atLeast)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(filled), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            filled += read;
        }

        return filled;
    }

    private static async Task<string> ReadTextAsync(System.IO.Stream stream, byte[] head, int filled, CancellationToken cancellationToken)
    {
        using var text = new System.IO.MemoryStream();
        await text.WriteAsync(head.AsMemory(0, filled), cancellationToken).ConfigureAwait(false);
        var chunk = new byte[16 * 1024];
        while (text.Length < MaxPlaylistBytes)
        {
            var read = await stream.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, MaxPlaylistBytes - text.Length)), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            await text.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    private async Task<HttpResponseMessage> SendAsync(string url, string? agent, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (StationRules.IsSendableUserAgent(agent))
        {
            request.Headers.UserAgent.Clear();
            request.Headers.TryAddWithoutValidation("User-Agent", agent!.Trim());
        }

        var client = _httpClientFactory.CreateClient(NamedClient.Default);
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(byte[] Data, Uri FinalUri)> GetAsync(Uri uri, string? agent, int maxBytes, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(uri.AbsoluteUri, agent, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var buffer = new byte[maxBytes];
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var filled = await FillAsync(stream, buffer, 0, maxBytes, cancellationToken).ConfigureAwait(false);
            return (buffer[..filled], response.RequestMessage?.RequestUri ?? uri);
        }
    }

    // An HLS station: pick the best audio variant, refuse DRM and audio the plugin can't
    // play, and find the codec from CODECS or from a segment (RS-2, D19).
    private async Task<StreamCheck> CheckHlsAsync(string key, string text, Uri playlistUri, string resolved, string? agent, string mediaType, CancellationToken cancellationToken)
    {
        const string NotPlayable = "This HLS stream isn't AAC, MP3 or FLAC audio, which the plugin can play.";
        const string Drm = "This HLS stream is DRM-protected, so it can't be played.";
        if (HlsPlaylist.IsDrmProtected(text))
        {
            return Refuse(key, Drm);
        }

        var media = text;
        var mediaUri = playlistUri;
        var bandwidth = 0;
        var audio = HlsAudio.Unknown;
        if (HlsPlaylist.IsMultiVariant(text))
        {
            var best = HlsPlaylist.BestVariant(text, playlistUri);
            if (best is null)
            {
                return HlsPlaylist.HasOnlyOtherAudio(text) ? Refuse(key, NotPlayable) : Failed(key, "The HLS playlist lists no stream the plugin can play.");
            }

            resolved = best.Url;
            bandwidth = best.Bandwidth;
            audio = best.Audio;
            (var bytes, mediaUri) = await GetAsync(new Uri(best.Url), agent, MaxPlaylistBytes, cancellationToken).ConfigureAwait(false);
            media = Encoding.UTF8.GetString(bytes);
            if (HlsPlaylist.IsDrmProtected(media))
            {
                return Refuse(key, Drm);
            }
        }

        var segment = HlsPlaylist.LastSegment(media, mediaUri);
        if (segment is null)
        {
            return Failed(key, "The HLS playlist lists no audio segments.");
        }

        AudioFound? found = null;
        if (!HlsPlaylist.IsEncrypted(media))
        {
            var init = HlsPlaylist.InitSection(media, mediaUri);
            var (data, _) = await GetAsync(init ?? segment, agent, MaxBytes, cancellationToken).ConfigureAwait(false);
            found = SegmentAudio.Read(data, out var other);
            if (other)
            {
                return Refuse(key, NotPlayable);
            }
        }

        if (found is null && audio == HlsAudio.Unknown && !HlsPlaylist.IsEncrypted(media))
        {
            return Refuse(key, "The plugin couldn't find AAC, MP3 or FLAC audio in this HLS stream.");
        }

        var bitrate = bandwidth > 0 ? bandwidth : found?.Bitrate ?? 0;
        return new StreamCheck
        {
            For = key,
            CheckedUtc = DateTime.UtcNow,
            Format = StationFormats.Hls,
            HlsCodec = found?.Format ?? audio switch { HlsAudio.Aac => "aac", HlsAudio.Mp3 => "mp3", HlsAudio.Flac => "flac", _ => string.Empty },
            SampleRate = found?.SampleRate ?? 0,
            Bitrate = bitrate,
            Channels = found?.Channels ?? 0,
            ResolvedUrl = resolved,
            FinalUrl = mediaUri.AbsoluteUri,
            ContentType = mediaType
        };
    }

    private static StreamCheck Failed(string key, string problem) => new()
    {
        For = key,
        CheckedUtc = DateTime.UtcNow,
        Problem = problem
    };

    private static StreamCheck Refuse(string key, string problem) => new()
    {
        For = key,
        CheckedUtc = DateTime.UtcNow,
        Problem = problem,
        Refused = true
    };

    private static StreamCheck Succeeded(string key, AudioFound found, HttpResponseHeaders headers, string resolved, string finalUrl, string contentType)
    {
        // The station's own header, when it sends one, says the bitrate it means to send.
        // The frames give only an estimate for AAC and a varying rate for some MP3 streams,
        // and nothing for Opus.
        var header = HeaderKbps(headers);
        var bitrate = header > 0 ? header * 1000 : found.Bitrate;

        return new StreamCheck
        {
            For = key,
            CheckedUtc = DateTime.UtcNow,
            Format = found.Format,
            SampleRate = found.SampleRate,
            Bitrate = bitrate,
            Channels = found.Channels,
            ResolvedUrl = resolved,
            FinalUrl = finalUrl,
            ContentType = contentType
        };
    }

    // icy-br: "128" or "128,128"; ice-audio-info: "ice-bitrate=128;ice-samplerate=44100;...".
    private static int HeaderKbps(HttpResponseHeaders headers)
    {
        if (headers.TryGetValues("icy-br", out var values))
        {
            var first = values.FirstOrDefault()?.Split(',')[0].Trim();
            if (int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var kbps) && kbps is >= 8 and <= 640)
            {
                return kbps;
            }
        }

        if (headers.TryGetValues("ice-audio-info", out var info))
        {
            foreach (var part in string.Join(';', info).Split(';'))
            {
                var pair = part.Split('=', 2);
                if (pair.Length == 2
                    && pair[0].Trim().Equals("ice-bitrate", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(pair[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var kbps)
                    && kbps is >= 8 and <= 640)
                {
                    return kbps;
                }
            }
        }

        return 0;
    }
}
