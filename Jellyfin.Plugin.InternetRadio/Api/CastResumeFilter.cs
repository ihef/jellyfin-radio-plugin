using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Channel;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// Starts a paused station again from now when play is pressed for a DLNA speaker.
/// </summary>
/// <remarks>
/// A DLNA speaker such as a Sonos treats a station like a song: on Pause it stops reading the
/// stream, and on Play it tries to carry on where it stopped. A live stream has nothing to
/// carry on from, so the Sonos gives up, reports that it stopped, and the app's player bar
/// goes away. Starting the station again (what the Play button on the station's page does)
/// works. So when an app sends Unpause, or PlayPause while paused, to a DLNA session that is
/// playing a station, this filter sends that session a fresh Play of the same station
/// instead, which is also what pressing play on a radio usually means: back to now.
/// Anything else goes on to Jellyfin unchanged.
/// </remarks>
public sealed class CastResumeFilter : IAsyncActionFilter
{
    /// <summary>
    /// The client name the DLNA plugin gives the sessions of the speakers it casts to.
    /// </summary>
    public const string DlnaClient = "DLNA";

    private const string UserIdClaim = "Jellyfin-UserId";

    private readonly ISessionManager _sessionManager;
    private readonly ILibraryManager _libraryManager;
    private readonly ITranscodeManager _transcodeManager;
    private readonly ILogger<CastResumeFilter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CastResumeFilter"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="transcodeManager">The transcode manager.</param>
    /// <param name="logger">The logger.</param>
    public CastResumeFilter(ISessionManager sessionManager, ILibraryManager libraryManager, ITranscodeManager transcodeManager, ILogger<CastResumeFilter> logger)
    {
        _sessionManager = sessionManager;
        _libraryManager = libraryManager;
        _transcodeManager = transcodeManager;
        _logger = logger;
    }

    /// <summary>
    /// Tells whether a playstate command would resume a paused session.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="isPaused">Whether the session is paused.</param>
    /// <returns>True for Unpause, or PlayPause while paused.</returns>
    public static bool IsResume(PlaystateCommand command, bool isPaused)
        => isPaused && (command is PlaystateCommand.Unpause or PlaystateCommand.PlayPause);

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        PlayRequest? restart = null;
        SessionInfo? session = null;
        try
        {
            (session, restart) = GetRestart(context);
        }
#pragma warning disable CA1031 // A failure here must never stop the command; it goes on unchanged.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.LogDebug(ex, "Could not check a playstate command for a station");
        }

        if (restart is null || session is null)
        {
            await next().ConfigureAwait(false);
            return;
        }

        _logger.LogInformation("Starting the station again on {DeviceName} in place of resuming a paused live stream", session.DeviceName);

        // A station played through the server is converted for the speaker while it plays, and
        // the speaker asks for the same address again. Left running, that conversion would be
        // handed over from its start, minutes behind; ending it makes the station start from now.
        if (!string.IsNullOrEmpty(session.DeviceId))
        {
            await _transcodeManager.KillTranscodingJobs(session.DeviceId, null, _ => true).ConfigureAwait(false);
        }

        await _sessionManager.SendPlayCommand(string.Empty, session.Id, restart, CancellationToken.None).ConfigureAwait(false);
        context.Result = new NoContentResult();
    }

    private (SessionInfo? Session, PlayRequest? Restart) GetRestart(ActionExecutingContext context)
    {
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsPost(request.Method)
            || !(request.Path.Value ?? string.Empty).Contains("/Playing/", StringComparison.OrdinalIgnoreCase)
            || !context.ActionArguments.TryGetValue("sessionId", out var idValue)
            || idValue is not string sessionId
            || !context.ActionArguments.TryGetValue("command", out var commandValue)
            || commandValue is not PlaystateCommand command)
        {
            return (null, null);
        }

        var session = _sessionManager.Sessions.FirstOrDefault(s => string.Equals(s.Id, sessionId, StringComparison.Ordinal));
        if (session is null
            || !string.Equals(session.Client, DlnaClient, StringComparison.Ordinal)
            || session.NowPlayingItem is null
            || !IsResume(command, session.PlayState?.IsPaused == true))
        {
            return (null, null);
        }

        // Only where Jellyfin would let this caller control the session anyway; otherwise
        // the command goes on to Jellyfin, which checks and answers as usual.
        if (!MayControl(context.HttpContext.User, session))
        {
            return (null, null);
        }

        var item = _libraryManager.GetItemById(session.NowPlayingItem.Id);
        if (ChannelItemFactory.GetStationId(item) is null)
        {
            return (null, null);
        }

        return (session, new PlayRequest
        {
            ItemIds = [session.NowPlayingItem.Id],
            PlayCommand = PlayCommand.PlayNow,
            MediaSourceId = session.PlayState?.MediaSourceId
        });
    }

    private static bool MayControl(ClaimsPrincipal user, SessionInfo session)
    {
        var claim = user.FindFirst(UserIdClaim)?.Value;
        if (string.IsNullOrEmpty(claim) || !Guid.TryParse(claim, out var userId) || userId == Guid.Empty)
        {
            // An API key, which may control any session.
            return true;
        }

        return session.UserId == Guid.Empty || session.ContainsUser(userId);
    }
}
