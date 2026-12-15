using System;
using System.Diagnostics.CodeAnalysis;

namespace Jellyfin.Plugin.InternetRadio.Configuration;

/// <summary>
/// One radio station in the administrator's list.
/// </summary>
public class StationConfig
{
    /// <summary>
    /// Gets or sets the station's ID, a GUID made when the station is added. It never changes,
    /// because the Jellyfin item ID, favourites and play counts hang on it (CH-8).
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name shown in Jellyfin (required, up to 200 characters).
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stream address as entered (absolute http or https).
    /// </summary>
    public string StreamUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stream format: empty to guess it from the address, or one of
    /// <see cref="StationFormats"/>. Until the plugin checks streams itself (stage 3), this is
    /// how it knows what the station sends.
    /// </summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the group's ID, or empty for no group. A station with no group shows only
    /// in All stations (CH-4).
    /// </summary>
    public string GroupId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the genres shown in Jellyfin.
    /// </summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "XML serialization.")]
    public string[] Genres { get; set; } = [];

    /// <summary>
    /// Gets or sets the station logo's address, or empty.
    /// </summary>
    public string LogoUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the station's homepage address, or empty.
    /// </summary>
    public string HomepageUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the description shown as the item's overview.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the station shows in the channel.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether players get the stream through the Jellyfin
    /// server instead of straight from the station. Jellyfin passes the stream on without
    /// converting it. Useful when Jellyfin is opened over https and the station is http only.
    /// </summary>
    public bool PlayThroughServer { get; set; }

    /// <summary>
    /// Gets or sets the user agent sent to the station, or empty for the default (MS-9).
    /// </summary>
    public string UserAgent { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the station's place in the list, from 0.
    /// </summary>
    public int SortIndex { get; set; }

    /// <summary>
    /// Gets or sets when the station was added (UTC). Becomes the item's date added.
    /// </summary>
    public DateTime AddedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the station was last edited (UTC). Moves the item's DateModified,
    /// which makes Jellyfin rewrite the saved stream.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets where the station came from: Manual, Import or, in version 1.1, RadioBrowser.
    /// </summary>
    public string Source { get; set; } = "Manual";

    /// <summary>
    /// Gets or sets the source's own reference for the station, such as a catalogue ID.
    /// </summary>
    public string SourceRef { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what the last stream check was for: the stream address and user agent it
    /// used (see <see cref="Streams.StreamCheck.KeyFor"/>). Empty when the stream was never
    /// checked. The server fills this and the check fields below; values sent by the settings
    /// page are ignored.
    /// </summary>
    public string CheckedFor { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the stream was last checked (UTC).
    /// </summary>
    public DateTime CheckedUtc { get; set; }

    /// <summary>
    /// Gets or sets the problem the last check found, or empty when it read the stream.
    /// </summary>
    public string CheckProblem { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the codec the last check found in the stream (one of
    /// <see cref="StationFormats"/>), or empty.
    /// </summary>
    public string CheckedFormat { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the audio codec inside an HLS stream ("aac", "mp3" or "flac"), as the
    /// last check found it, or empty when not known or not HLS.
    /// </summary>
    public string HlsCodec { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stream's sample rate in Hz, or 0 when not known.
    /// </summary>
    public int SampleRate { get; set; }

    /// <summary>
    /// Gets or sets the stream's bitrate in bits per second, or 0 when not known.
    /// </summary>
    public int Bitrate { get; set; }

    /// <summary>
    /// Gets or sets the stream's channel count, or 0 when not known.
    /// </summary>
    public int Channels { get; set; }

    /// <summary>
    /// Gets or sets the address the station plays from, when its own address is a playlist:
    /// the first stream in a PLS, M3U, ASX or XSPF playlist, or an HLS stream's best audio
    /// variant (RS-1, RS-2). Empty when the station's own address plays. Kept from the last
    /// good check.
    /// </summary>
    public string ResolvedUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how many daily checks in a row have failed (RF-4). A good check sets it
    /// back to 0.
    /// </summary>
    public int FailedChecks { get; set; }

    /// <summary>
    /// Makes a copy of the station. The genre list is shared, since nothing changes it in place.
    /// </summary>
    /// <returns>The copy.</returns>
    public StationConfig Copy() => (StationConfig)MemberwiseClone();
}
