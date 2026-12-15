using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.NowPlaying;

/// <summary>
/// Writes the current song into the server's record of each session that plays an Internet
/// Radio station. Apps that show another device's playback, such as the web or Android app
/// controlling a Sonos speaker over DLNA, read that record, so they show the song too. Only the
/// session's own copy of the item changes, never the library.
/// </summary>
/// <remarks>
/// Jellyfin keeps the same copy of the item through a session's progress reports while the item
/// stays the same, so a change made here lasts until the next song or until playback stops.
/// </remarks>
public sealed class SessionSongUpdater : IHostedService, IDisposable
{
    /// <summary>How often playing sessions are looked at.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(60);

    private readonly ConditionalWeakTable<BaseItemDto, Original> _originals = new();
    private readonly ISessionManager _sessions;
    private readonly StationResolver _stations;
    private readonly SongTracker _tracker;
    private readonly ILogger<SessionSongUpdater> _logger;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionSongUpdater"/> class.
    /// </summary>
    /// <param name="sessions">The session manager.</param>
    /// <param name="stations">The station resolver.</param>
    /// <param name="tracker">The song tracker.</param>
    /// <param name="logger">The logger.</param>
    public SessionSongUpdater(ISessionManager sessions, StationResolver stations, SongTracker tracker, ILogger<SessionSongUpdater> logger)
    {
        _sessions = sessions;
        _stations = stations;
        _tracker = tracker;
        _logger = logger;
    }

    /// <summary>
    /// Gets the station's own name for a session's item, even after a song was written into it.
    /// </summary>
    /// <param name="dto">The session's copy of the item.</param>
    /// <returns>The name the item had before any song was written, or its name now.</returns>
    public string? OriginalName(BaseItemDto dto) => _originals.TryGetValue(dto, out var o) ? o.Name : dto.Name;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _loop = Task.Run(() => LoopAsync(_stop.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await Task.WhenAny(_loop, Task.Delay(Timeout.Infinite, cancellationToken)).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _stop.Dispose();

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Every);
        do
        {
            try
            {
                await UpdateAllAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not write songs into playing sessions");
            }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    private async Task UpdateAllAsync(CancellationToken ct)
    {
        var on = Plugin.Instance?.Configuration.ShowNowPlaying != false;
        foreach (var session in _sessions.Sessions)
        {
            var dto = session.NowPlayingItem;
            if (!on)
            {
                // Turned off on the settings page: give back the station names written earlier.
                if (dto is not null && _originals.TryGetValue(dto, out var original))
                {
                    Restore(dto, original);
                }

                continue;
            }

            if (dto is null || !string.Equals(dto.ChannelName, "Internet Radio", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // An app that stopped reporting, or a paused one, isn't asked about: no need to keep the station open.
            if (session.PlayState?.IsPaused == true || DateTime.UtcNow - session.LastPlaybackCheckIn > StaleAfter)
            {
                continue;
            }

            var station = StationResolver.Resolve(session.FullNowPlayingItem) ?? _stations.Resolve(dto.Id);
            if (station is null)
            {
                continue;
            }

            var song = await _tracker.GetAsync(station.StreamUrl, station.Name, station.UserAgent, ct).ConfigureAwait(false);
            Apply(dto, station.Name, song);
        }
    }

    private void Apply(BaseItemDto dto, string station, SongInfo song)
    {
        var original = _originals.GetValue(dto, d => new Original(d.Name, d.Artists, d.ArtistItems, d.Album));
        string? line1 = null;
        string? line2 = null;
        if (!string.IsNullOrEmpty(song.Title))
        {
            line1 = song.Title;
            line2 = string.IsNullOrEmpty(song.Artist) ? station : song.Artist + " · " + station;
        }
        else if (!string.IsNullOrEmpty(song.Show))
        {
            line1 = song.Show;
            line2 = station;
        }

        if (line1 is null)
        {
            Restore(dto, original);
            return;
        }

        if (dto.Name == line1 && dto.Artists is { Count: 1 } a && a[0] == line2)
        {
            return;
        }

        dto.Name = line1;
        dto.Artists = new List<string> { line2! };
        dto.ArtistItems = [];
        dto.Album = string.IsNullOrEmpty(song.Album) ? station : song.Album;
    }

    private static void Restore(BaseItemDto dto, Original original)
    {
        dto.Name = original.Name;
        dto.Artists = original.Artists;
        dto.ArtistItems = original.ArtistItems;
        dto.Album = original.Album;
    }

    private sealed record Original(string? Name, IReadOnlyList<string>? Artists, NameGuidPair[]? ArtistItems, string? Album);
}
