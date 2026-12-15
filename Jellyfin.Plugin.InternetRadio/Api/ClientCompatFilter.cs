using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Channel;
using Jellyfin.Plugin.InternetRadio.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// Works around two Jellyfin apps that browse or play the channel in ways the web and Android
/// apps don't.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The Roku app opens a channel by asking for all its items at every level
/// (Recursive=true, with no type or other filter). Jellyfin then answers with every folder and
/// every station, and a station in a folder comes twice. For that one request on this
/// channel's top level, this filter asks for the top level only (All stations and the
/// folders), which is what the other apps show.</description></item>
/// <item><description>The Android TV app (also the Fire TV app) plays audio only from a
/// stream it takes to be a file on the server, and skips any stream marked remote, so no
/// station plays. For that app's playback info on a station, this filter marks the station's
/// stream as the server's own. The app then plays it through the server, which reads the
/// station as before; nothing else in the answer changes.</description></item>
/// <item><description>The Roku app plays a direct station by naming its format to the Roku
/// player, and the player doesn't take "aac" as a format name, so direct AAC stations didn't
/// play. For the Roku app's playback info on a station that isn't MP3, this filter turns off
/// direct play, so the server sends the stream as AAC the way it does for through-server
/// stations, which the Roku plays.</description></item>
/// <item><description>The Roku app's player shows a song's album or parent picture before the
/// song's own, so a station showed its folder's picture. For the Roku app's request for one
/// station, this filter leaves out the station's parent, so the player shows the station's
/// own logo.</description></item>
/// </list>
/// Any other request goes on unchanged.
/// </remarks>
public sealed class ClientCompatFilter : IAsyncActionFilter
{
    /// <summary>
    /// The start of the client name the Android TV and Fire TV app sends.
    /// </summary>
    public const string AndroidTvClient = "Jellyfin for Android TV";

    /// <summary>
    /// The start of the client name the Roku app sends.
    /// </summary>
    public const string RokuClient = "Jellyfin Roku";

    private const string ClientClaim = "Jellyfin-Client";

    // A request for one item: /Items/{id} or /Users/{userId}/Items/{id}.
    private static readonly Regex _singleItemPath = new(
        "/Items/[0-9a-fA-F-]{32,36}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Item filters that mean the app wants matching items from every level, not a folder view.
    private static readonly string[] _narrowingArguments =
    [
        "searchTerm", "includeItemTypes", "excludeItemTypes", "mediaTypes", "filters", "isFavorite",
        "isPlayed", "ids", "genres", "genreIds", "studios", "studioIds", "tags", "years", "artists",
        "artistIds", "albumIds", "personIds", "person"
    ];

    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientCompatFilter"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    public ClientCompatFilter(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Tells whether a client name is the Android TV (or Fire TV) app's.
    /// </summary>
    /// <param name="client">The client name from the request's sign-in.</param>
    /// <returns>True for the Android TV app.</returns>
    public static bool IsAndroidTv(string? client) =>
        client is not null && client.StartsWith(AndroidTvClient, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells whether a client name is the Roku app's.
    /// </summary>
    /// <param name="client">The client name from the request's sign-in.</param>
    /// <returns>True for the Roku app.</returns>
    public static bool IsRoku(string? client) =>
        client is not null && client.StartsWith(RokuClient, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells whether the Roku app can play a station's stream as it is: only MP3, the one
    /// station format the Roku player takes by name.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>True when the Roku app may play the station directly.</returns>
    public static bool RokuPlaysDirectly(StationConfig station) =>
        string.Equals(ChannelItemFactory.ToMediaSource(station).Container, "mp3", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells whether an item query argument is empty: null, an empty string or an empty list.
    /// </summary>
    /// <param name="value">The argument's value.</param>
    /// <returns>True when the argument asks for nothing.</returns>
    public static bool IsEmptyArgument(object? value) => value switch
    {
        null => true,
        string s => string.IsNullOrWhiteSpace(s),
        ICollection c => c.Count == 0,
        _ => false
    };

    /// <summary>
    /// Marks a playback info answer's streams as the server's own, so the Android TV app plays
    /// them through the server.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The number of streams changed.</returns>
    public static int MarkAsServerStreams(PlaybackInfoResponse? response)
    {
        var changed = 0;
        foreach (var source in response?.MediaSources ?? [])
        {
            if (source is null)
            {
                continue;
            }

            source.Protocol = MediaProtocol.File;
            source.IsRemote = false;
            changed++;
        }

        return changed;
    }

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var androidTvPlayback = false;
        var rokuStation = false;
        try
        {
            var request = context.HttpContext.Request;
            var path = request.Path.Value ?? string.Empty;
            var client = context.HttpContext.User.FindFirst(ClientClaim)?.Value;
            if (HttpMethods.IsGet(request.Method) && path.EndsWith("/Items", StringComparison.OrdinalIgnoreCase))
            {
                ApplyToChannelTopLevel(context);
            }
            else if (path.EndsWith("/PlaybackInfo", StringComparison.OrdinalIgnoreCase))
            {
                if (IsAndroidTv(client) && RequestedStation(context) is not null)
                {
                    androidTvPlayback = true;
                }
                else if (IsRoku(client) && RequestedStation(context) is { } station && !RokuPlaysDirectly(station))
                {
                    context.ActionArguments["enableDirectPlay"] = false;
                }
            }
            else if (HttpMethods.IsGet(request.Method) && IsRoku(client) && _singleItemPath.IsMatch(path))
            {
                rokuStation = true;
            }
        }
#pragma warning disable CA1031 // A failure here must never stop browsing or playback; the request goes on unchanged.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        var executed = await next().ConfigureAwait(false);

        if (androidTvPlayback && executed.Exception is null && executed.Result is ObjectResult result)
        {
            MarkAsServerStreams(result.Value as PlaybackInfoResponse);
        }

        if (rokuStation && executed.Exception is null && executed.Result is ObjectResult itemResult
            && itemResult.Value is BaseItemDto dto
            && ChannelItemFactory.GetStationId(_libraryManager.GetItemById(dto.Id)) is not null)
        {
            dto.ParentId = null;
        }
    }

    private StationConfig? RequestedStation(ActionExecutingContext context)
    {
        if (!context.ActionArguments.TryGetValue("itemId", out var idValue) || idValue is not Guid itemId)
        {
            return null;
        }

        var stationId = ChannelItemFactory.GetStationId(_libraryManager.GetItemById(itemId));
        return stationId is null
            ? null
            : (Plugin.Instance?.Configuration.Stations ?? []).FirstOrDefault(
                s => s is not null && string.Equals(s.Id, stationId, StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyToChannelTopLevel(ActionExecutingContext context)
    {
        var args = context.ActionArguments;
        if (!args.TryGetValue("recursive", out var recursive)
            || recursive is not true
            || !args.TryGetValue("parentId", out var parent)
            || parent is not Guid parentId
            || _narrowingArguments.Any(name => args.TryGetValue(name, out var value) && !IsEmptyArgument(value)))
        {
            return;
        }

        var channelId = _libraryManager.GetNewItemId(
            "Channel " + InternetRadioChannel.ChannelName,
            typeof(MediaBrowser.Controller.Channels.Channel));
        if (parentId.Equals(channelId))
        {
            args["recursive"] = false;
        }
    }
}
