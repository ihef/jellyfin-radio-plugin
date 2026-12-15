using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadioNowPlaying.Songs;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Api;

/// <summary>
/// Test endpoints for the song reader. Administrators only, because they make the server open
/// connections to the addresses given.
/// </summary>
[ApiController]
[Route("InternetRadioNowPlaying")]
[Authorize(Policy = Policies.RequiresElevation)]
public class NowPlayingController : ControllerBase
{
    private const string InternetRadioChannelName = "Internet Radio";
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(60);

    private readonly SongReader _songs;
    private readonly SongTracker _tracker;
    private readonly SessionSongUpdater _updater;
    private readonly ISessionManager _sessions;
    private readonly ILibraryManager _library;
    private readonly IChannelManager _channels;

    /// <summary>
    /// Initializes a new instance of the <see cref="NowPlayingController"/> class.
    /// </summary>
    /// <param name="songs">The song reader.</param>
    /// <param name="tracker">The song tracker, which follows playing stations.</param>
    /// <param name="updater">The session song updater, which knows each session's station name.</param>
    /// <param name="sessions">The session manager.</param>
    /// <param name="library">The library manager.</param>
    /// <param name="channels">The channel manager.</param>
    public NowPlayingController(SongReader songs, SongTracker tracker, SessionSongUpdater updater, ISessionManager sessions, ILibraryManager library, IChannelManager channels)
    {
        _songs = songs;
        _tracker = tracker;
        _updater = updater;
        _sessions = sessions;
        _library = library;
        _channels = channels;
    }

    /// <summary>
    /// Reads what a stream is playing now.
    /// </summary>
    /// <param name="url">The stream address.</param>
    /// <param name="name">The station's name, so a title that only repeats it is ignored.</param>
    /// <param name="userAgent">The station's user agent setting.</param>
    /// <param name="pattern">The title pattern; Auto picks by host.</param>
    /// <param name="fresh">True to read again even if a recent answer is kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The song.</returns>
    [HttpGet("Song")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SongInfo>> GetSong(
        [FromQuery] string url,
        [FromQuery] string? name,
        [FromQuery] string? userAgent,
        [FromQuery] TitlePattern pattern = TitlePattern.Auto,
        [FromQuery] bool fresh = false,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return BadRequest("Give an http or https stream address.");
        }

        return await _songs.GetAsync(url, name, userAgent, pattern, fresh, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Lists every session playing an Internet Radio station now, with the station's song.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sessions.</returns>
    [HttpGet("Playing")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlayingDto>>> GetPlaying(CancellationToken cancellationToken)
    {
        var list = new List<PlayingDto>();
        foreach (var session in _sessions.Sessions.Where(s => s.NowPlayingItem is not null))
        {
            var dto = session.NowPlayingItem;
            if (!string.Equals(dto.ChannelName, InternetRadioChannelName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var quietFor = DateTime.UtcNow - session.LastPlaybackCheckIn;
            var entry = new PlayingDto
            {
                Device = session.DeviceName,
                Client = session.Client,
                User = session.UserName,
                // The session's copy of the item may hold a song by now; this is the station's own name.
                Station = _updater.OriginalName(dto),
                IsPaused = session.PlayState?.IsPaused ?? false,
                SecondsSinceReport = (long)Math.Max(0, quietFor.TotalSeconds),
                // Apps report every few seconds while playing. One that stopped without saying so
                // stays listed by Jellyfin for up to five minutes.
                IsStale = quietFor > StaleAfter,
            };
            var item = session.FullNowPlayingItem ?? _library.GetItemById(dto.Id);
            var source = item is null ? null : _channels.GetStaticMediaSources(item, cancellationToken).FirstOrDefault();
            entry.StreamUrl = source?.Path;
            string? userAgent = null;
            source?.RequiredHttpHeaders?.TryGetValue("User-Agent", out userAgent);
            if (!string.IsNullOrEmpty(entry.StreamUrl) && !entry.IsStale && !entry.IsPaused)
            {
                // The same followed copy the web player's script reads, so a station gets one connection.
                entry.Song = await _tracker.GetAsync(entry.StreamUrl, entry.Station, userAgent, cancellationToken).ConfigureAwait(false);
            }

            list.Add(entry);
        }

        return list;
    }
}

/// <summary>A session playing a station.</summary>
public class PlayingDto
{
    /// <summary>Gets or sets the device name.</summary>
    public string? Device { get; set; }

    /// <summary>Gets or sets the app.</summary>
    public string? Client { get; set; }

    /// <summary>Gets or sets the user.</summary>
    public string? User { get; set; }

    /// <summary>Gets or sets the station's name.</summary>
    public string? Station { get; set; }

    /// <summary>Gets or sets the stream address.</summary>
    public string? StreamUrl { get; set; }

    /// <summary>Gets or sets a value indicating whether the app says it is paused.</summary>
    public bool IsPaused { get; set; }

    /// <summary>Gets or sets how long ago the app last reported playing.</summary>
    public long SecondsSinceReport { get; set; }

    /// <summary>Gets or sets a value indicating whether the app has stopped reporting, so has probably stopped.</summary>
    public bool IsStale { get; set; }

    /// <summary>Gets or sets the song.</summary>
    public SongInfo? Song { get; set; }
}
