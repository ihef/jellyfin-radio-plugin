using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.NowPlaying;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// What the web player's song script asks for: the script itself, and the current song of the
/// station being played (Now playing, D24). Any signed-in user may ask.
/// </summary>
[ApiController]
[Route("InternetRadio/NowPlaying")]
public class NowPlayingController : ControllerBase
{
    private readonly SongTracker _tracker;
    private readonly StationResolver _stations;

    /// <summary>
    /// Initializes a new instance of the <see cref="NowPlayingController"/> class.
    /// </summary>
    /// <param name="tracker">The song tracker.</param>
    /// <param name="stations">The station resolver.</param>
    public NowPlayingController(SongTracker tracker, StationResolver stations)
    {
        _tracker = tracker;
        _stations = stations;
    }

    /// <summary>
    /// Gets the script that shows the song in the web player.
    /// </summary>
    /// <returns>The script.</returns>
    [HttpGet("ClientScript")]
    [AllowAnonymous]
    [Produces("application/javascript")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult GetClientScript()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".NowPlaying.now-playing.js");
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        return File(stream, "application/javascript; charset=utf-8");
    }

    /// <summary>
    /// Gets the current song of an Internet Radio station.
    /// </summary>
    /// <param name="itemId">The station's item ID, as the player has it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the item is a station, and its song.</returns>
    [HttpGet("Current")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentSongDto>> GetCurrent([FromQuery] Guid itemId, CancellationToken cancellationToken)
    {
        var station = Plugin.Instance?.Configuration.ShowNowPlaying == false ? null : _stations.Resolve(itemId);
        if (station is null)
        {
            return new CurrentSongDto();
        }

        var song = await _tracker.GetAsync(station.StreamUrl, station.Name, station.UserAgent, cancellationToken).ConfigureAwait(false);
        return new CurrentSongDto { IsStation = true, Station = station.Name, Song = song };
    }
}
