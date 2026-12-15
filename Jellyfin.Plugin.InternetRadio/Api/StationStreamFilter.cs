using System;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.InternetRadio.Channel;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dlna;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// Keeps HLS out of the requests that start a station playing.
/// </summary>
/// <remarks>
/// When a player can't take a station straight from the station (Play through server, a
/// user agent, a format it can't play), Jellyfin converts it the way the player asks. The
/// web client, which the Android app runs, asks for HLS first for audio. For a stream with
/// no end, Jellyfin 12.4 then hands the player a playlist that points at
/// Audio/{id}/live.m3u8, a route that exists only for video, so playback fails with a fatal
/// player error. For station items this filter turns that ask into a plain HTTP stream,
/// the same kind the DLNA plugin streams to Sonos. It covers both ways players start audio:
/// <list type="bullet">
/// <item><description>GET Audio/{id}/universal, which the web client uses for audio: an
/// HLS transcoding protocol becomes HTTP, with a matching AAC or MP3 container.</description></item>
/// <item><description>POST Items/{id}/PlaybackInfo: the player's HLS audio transcoding
/// profiles are dropped, so Jellyfin uses its next one.</description></item>
/// </list>
/// </remarks>
public sealed class StationStreamFilter : IAsyncActionFilter
{
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="StationStreamFilter"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    public StationStreamFilter(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        try
        {
            var path = context.HttpContext.Request.Path.Value ?? string.Empty;
            if (path.EndsWith("/universal", StringComparison.OrdinalIgnoreCase))
            {
                ApplyToUniversalAudio(context);
            }
            else if (path.EndsWith("/PlaybackInfo", StringComparison.OrdinalIgnoreCase)
                && HttpMethods.IsPost(context.HttpContext.Request.Method))
            {
                ApplyToPlaybackInfo(context);
            }
        }
#pragma warning disable CA1031 // A failure here must never stop playback; the request goes on unchanged.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        await next().ConfigureAwait(false);
    }

    /// <summary>
    /// Removes HLS audio transcoding profiles, unless that would leave no audio streaming profile.
    /// </summary>
    /// <param name="profiles">The player's transcoding profiles.</param>
    /// <returns>The profiles to use.</returns>
    public static TranscodingProfile[] WithoutHlsAudio(TranscodingProfile[] profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        var kept = profiles
            .Where(p => !(p.Type == DlnaProfileType.Audio && p.Protocol == MediaStreamProtocol.hls))
            .ToArray();
        return kept.Any(p => p.Type == DlnaProfileType.Audio && p.Context == EncodingContext.Streaming)
            ? kept
            : profiles;
    }

    private bool IsStationRequest(ActionExecutingContext context)
    {
        return context.ActionArguments.TryGetValue("itemId", out var idValue)
            && idValue is Guid itemId
            && ChannelItemFactory.GetStationId(_libraryManager.GetItemById(itemId)) is not null;
    }

    private void ApplyToUniversalAudio(ActionExecutingContext context)
    {
        var args = context.ActionArguments;
        if (!args.TryGetValue("transcodingProtocol", out var protocol)
            || protocol is not MediaStreamProtocol.hls
            || !IsStationRequest(context))
        {
            return;
        }

        // AAC stays AAC, so an AAC station is passed on without converting; anything else becomes MP3.
        var codec = args.TryGetValue("audioCodec", out var askedCodec)
            && askedCodec is string asked
            && string.Equals(asked, "aac", StringComparison.OrdinalIgnoreCase)
            ? "aac"
            : "mp3";
        args["transcodingProtocol"] = MediaStreamProtocol.http;
        args["transcodingContainer"] = codec;
        args["audioCodec"] = codec;
    }

    private void ApplyToPlaybackInfo(ActionExecutingContext context)
    {
        if (!context.ActionArguments.TryGetValue("playbackInfoDto", out var dto)
            || dto is null
            || dto.GetType().GetProperty("DeviceProfile")?.GetValue(dto) is not DeviceProfile profile
            || profile.TranscodingProfiles is null
            || !IsStationRequest(context))
        {
            return;
        }

        profile.TranscodingProfiles = WithoutHlsAudio(profile.TranscodingProfiles);
    }
}
