using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// Keeps the current song of each station that someone is listening to. Stations with an API
/// (Radio France, SomaFM) are asked every 20 seconds through <see cref="SongReader"/>. Other
/// stations get one ICY connection of their own that stays open, so a song change shows within a
/// few seconds and a pre-roll advert plays only once. A station nobody has asked about for
/// <see cref="StopAfter"/> is hung up.
/// </summary>
public sealed class SongTracker : IDisposable
{
    /// <summary>How long a station is followed after the last request for it.</summary>
    public static readonly TimeSpan StopAfter = TimeSpan.FromSeconds(90);

    /// <summary>How long the first request for a station waits for its first title.</summary>
    public static readonly TimeSpan FirstTitleWait = TimeSpan.FromSeconds(6);

    private readonly ConcurrentDictionary<string, Lazy<Watch>> _watches = new(StringComparer.Ordinal);
    private readonly SongReader _reader;
    private readonly IcyReader _icy;
    private readonly ILogger<SongTracker> _logger;
    private readonly Timer _sweep;

    /// <summary>
    /// Initializes a new instance of the <see cref="SongTracker"/> class.
    /// </summary>
    /// <param name="reader">The song reader, for stations with an API.</param>
    /// <param name="icy">The ICY reader.</param>
    /// <param name="logger">The logger.</param>
    public SongTracker(SongReader reader, IcyReader icy, ILogger<SongTracker> logger)
    {
        _reader = reader;
        _icy = icy;
        _logger = logger;
        _sweep = new Timer(_ => Sweep(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    /// <summary>Gets how many stations are followed now.</summary>
    public int Count => _watches.Count;

    /// <summary>
    /// Gets the current song of a station and keeps following it for a while.
    /// </summary>
    /// <param name="streamUrl">The station's stream address.</param>
    /// <param name="stationName">The station's name.</param>
    /// <param name="userAgent">The station's user agent setting, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The song as last read; Problem says "Waiting for the first title" until one arrives.</returns>
    public async Task<SongInfo> GetAsync(string streamUrl, string? stationName, string? userAgent, CancellationToken cancellationToken)
    {
        if (RadioFranceReader.MetadataUrlFor(streamUrl) is not null || SomaFmReader.MetadataUrlFor(streamUrl) is not null)
        {
            var api = await _reader.GetAsync(streamUrl, stationName, userAgent, TitlePattern.Auto, false, cancellationToken).ConfigureAwait(false);
            if (api.Title is not null || api.Show is not null || RadioFranceReader.MetadataUrlFor(streamUrl) is not null)
            {
                return api;
            }

            // SomaFM's list failed: follow the stream's own titles instead.
        }

        // Lazy, so requests that arrive together open one connection between them.
        var watch = _watches.GetOrAdd(streamUrl, url => new Lazy<Watch>(() => Start(url, stationName, userAgent))).Value;
        watch.LastWanted = DateTime.UtcNow;
        if (!watch.FirstResult.Task.IsCompleted)
        {
            // A station just started: wait a moment for its first title, so the player shows it at once.
            await Task.WhenAny(watch.FirstResult.Task, Task.Delay(FirstTitleWait, cancellationToken)).ConfigureAwait(false);
        }

        var song = watch.Latest.Copy();
        song.Cached = true;
        return song;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _sweep.Dispose();
        foreach (var watch in _watches.Values)
        {
            if (watch.IsValueCreated)
            {
                watch.Value.Stop();
            }
        }

        _watches.Clear();
    }

    private Watch Start(string streamUrl, string? stationName, string? userAgent)
    {
        var pattern = TitleParser.ForHost(streamUrl);
        var watch = new Watch
        {
            LastWanted = DateTime.UtcNow,
            Latest = new SongInfo { Source = "ICY, followed", Pattern = pattern.ToString(), Problem = "Waiting for the first title", ReadUtc = DateTime.UtcNow },
        };
        var started = Stopwatch.StartNew();
        var adverts = 0;
        _logger.LogInformation("Following song titles for {Url}", streamUrl);
        watch.Task = Task.Run(() => _icy.WatchAsync(
            streamUrl,
            userAgent,
            result =>
            {
                adverts += result.AdvertsSkipped;
                var song = new SongInfo { Source = "ICY, followed", ReadUtc = DateTime.UtcNow, ElapsedMs = started.ElapsedMilliseconds, AdvertsSkipped = adverts };
                if (result.Block is not null)
                {
                    TitleParser.Apply(result.Block, pattern, [stationName, result.IcyName], song);
                    watch.Latest = song;
                    watch.FirstResult.TrySetResult();
                }
                else if (result.Problem is not null && (watch.Latest.Title is null && watch.Latest.Show is null || result.MetaInt == 0))
                {
                    // Keep showing the last song through a short drop; say what's wrong only when there is none.
                    song.Problem = result.Problem;
                    watch.Latest = song;
                    watch.FirstResult.TrySetResult();
                }
            },
            watch.Cancel.Token));
        return watch;
    }

    private void Sweep()
    {
        var now = DateTime.UtcNow;
        foreach (var (url, lazy) in _watches)
        {
            if (lazy.IsValueCreated && now - lazy.Value.LastWanted > StopAfter && _watches.TryRemove(url, out _))
            {
                _logger.LogInformation("Stopped following song titles for {Url}", url);
                lazy.Value.Stop();
            }
        }
    }

    private sealed class Watch
    {
        public CancellationTokenSource Cancel { get; } = new();

        public TaskCompletionSource FirstResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task? Task { get; set; }

        public DateTime LastWanted { get; set; }

        public SongInfo Latest { get; set; } = new();

        public void Stop()
        {
            Cancel.Cancel();
        }
    }
}
