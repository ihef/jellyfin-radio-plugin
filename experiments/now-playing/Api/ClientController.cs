using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadioNowPlaying.Songs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Api;

/// <summary>
/// What the web player's script asks for: the script itself, and the current song of the station
/// being played. Any signed-in user may ask; the stream address always comes from the station.
/// </summary>
[ApiController]
[Route("InternetRadioNowPlaying")]
public class ClientController : ControllerBase
{
    private readonly SongTracker _tracker;
    private readonly StationResolver _stations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientController"/> class.
    /// </summary>
    /// <param name="tracker">The song tracker.</param>
    /// <param name="stations">The station resolver.</param>
    public ClientController(SongTracker tracker, StationResolver stations)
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
    public ActionResult GetClientScript()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".Web.now-playing.js");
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
        var station = _stations.Resolve(itemId, cancellationToken);
        if (station is null)
        {
            return new CurrentSongDto();
        }

        if (station.StreamUrl is null)
        {
            return new CurrentSongDto { IsStation = true, Station = station.Name };
        }

        var song = await _tracker.GetAsync(station.StreamUrl, station.Name, station.UserAgent, cancellationToken).ConfigureAwait(false);
        return new CurrentSongDto { IsStation = true, Station = station.Name, Song = song };
    }
}

/// <summary>The answer to the web player's script.</summary>
public class CurrentSongDto
{
    /// <summary>Gets or sets a value indicating whether the item is an Internet Radio station.</summary>
    public bool IsStation { get; set; }

    /// <summary>Gets or sets the station's name.</summary>
    public string? Station { get; set; }

    /// <summary>Gets or sets the song, if any.</summary>
    public SongInfo? Song { get; set; }
}
