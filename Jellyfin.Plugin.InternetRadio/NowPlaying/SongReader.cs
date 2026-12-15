using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.NowPlaying;

/// <summary>
/// Reads what a station is playing from a station website's API (Radio France, SomaFM), and keeps
/// each answer for a short time so that many listeners cost one read. Stations without an API are
/// followed through their stream by <see cref="SongTracker"/>.
/// </summary>
public sealed class SongReader
{
    /// <summary>How long an answer is kept.</summary>
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(20);

    private readonly RadioFranceReader _radioFrance;
    private readonly SomaFmReader _somaFm;
    private readonly ILogger<SongReader> _logger;
    private readonly ConcurrentDictionary<string, Lazy<Task<SongInfo>>> _pending = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SongInfo> _cache = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="SongReader"/> class.
    /// </summary>
    /// <param name="radioFrance">The Radio France reader.</param>
    /// <param name="somaFm">The SomaFM reader.</param>
    /// <param name="logger">The logger.</param>
    public SongReader(RadioFranceReader radioFrance, SomaFmReader somaFm, ILogger<SongReader> logger)
    {
        _radioFrance = radioFrance;
        _somaFm = somaFm;
        _logger = logger;
    }

    /// <summary>
    /// Gets what a station with an API is playing. A station without one gets an empty answer.
    /// </summary>
    /// <param name="streamUrl">The station's stream address (resolved from any playlist).</param>
    /// <param name="stationName">The station's name, so a title that only repeats it is ignored.</param>
    /// <param name="userAgent">The station's user agent setting, if any.</param>
    /// <param name="pattern">The title pattern; Auto picks by host.</param>
    /// <param name="fresh">True to skip the cache.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    public async Task<SongInfo> GetAsync(string streamUrl, string? stationName, string? userAgent, TitlePattern pattern, bool fresh, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(streamUrl);
        if (pattern == TitlePattern.Auto)
        {
            pattern = TitleParser.ForHost(streamUrl);
        }

        var key = pattern + "|" + streamUrl;
        if (!fresh && _cache.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.ReadUtc < CacheFor)
        {
            var copy = cached.Copy();
            copy.Cached = true;
            return copy;
        }

        // One read per station at a time, however many callers ask.
        var lazy = _pending.GetOrAdd(key, _ => new Lazy<Task<SongInfo>>(() => ReadAsync(streamUrl, stationName, userAgent, pattern)));
        try
        {
            var song = await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
            _cache[key] = song;
            return song.Copy();
        }
        finally
        {
            _pending.TryRemove(new(key, lazy));
        }
    }

    private async Task<SongInfo> ReadAsync(string streamUrl, string? stationName, string? userAgent, TitlePattern pattern)
    {
        var watch = Stopwatch.StartNew();
        var song = new SongInfo();
        try
        {
            var radioFrance = RadioFranceReader.MetadataUrlFor(streamUrl);
            if (radioFrance is not null)
            {
                await _radioFrance.ReadAsync(radioFrance, song, CancellationToken.None).ConfigureAwait(false);
            }
            else if (SomaFmReader.MetadataUrlFor(streamUrl) is { } somaFm
                && await _somaFm.ReadAsync(somaFm, song, CancellationToken.None).ConfigureAwait(false))
            {
                song.Pattern = string.Empty;
            }
        }
#pragma warning disable CA1031 // A failed read shows as no song; the player keeps the station name.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.LogWarning(ex, "Reading the song for {Url} failed", streamUrl);
            song.Problem = ex.Message;
        }

        song.ReadUtc = DateTime.UtcNow;
        song.ElapsedMs = watch.ElapsedMilliseconds;
        return song;
    }
}
