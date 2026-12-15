using System;
using Jellyfin.Plugin.InternetRadio.Configuration;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// What a stream check found: the codec, sample rate, bitrate and channels read from the
/// station's stream, or the problem that stopped the check.
/// </summary>
public sealed class StreamCheck
{
    /// <summary>
    /// Gets the stream address and user agent the check used.
    /// </summary>
    public string For { get; init; } = string.Empty;

    /// <summary>
    /// Gets when the check ran (UTC).
    /// </summary>
    public DateTime CheckedUtc { get; init; }

    /// <summary>
    /// Gets a value indicating whether the stream is one the plugin can never play: HLS that is
    /// DRM-protected or isn't AAC, MP3 or FLAC audio (RS-2). A save refuses such an address.
    /// </summary>
    public bool Refused { get; init; }

    /// <summary>
    /// Gets the problem, or empty when the stream was read.
    /// </summary>
    public string Problem { get; init; } = string.Empty;

    /// <summary>
    /// Gets the codec found (one of <see cref="StationFormats"/>), or empty.
    /// </summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>
    /// Gets the audio codec inside an HLS stream ("aac", "mp3" or "flac"), or empty.
    /// </summary>
    public string HlsCodec { get; init; } = string.Empty;

    /// <summary>
    /// Gets the sample rate in Hz, or 0.
    /// </summary>
    public int SampleRate { get; init; }

    /// <summary>
    /// Gets the bitrate in bits per second, or 0.
    /// </summary>
    public int Bitrate { get; init; }

    /// <summary>
    /// Gets the channel count, or 0.
    /// </summary>
    public int Channels { get; init; }

    /// <summary>
    /// Gets the address the station plays from when its own address is a playlist, or empty.
    /// </summary>
    public string ResolvedUrl { get; init; } = string.Empty;

    /// <summary>
    /// Gets the last address the check read, after redirects and playlists, for the Test button.
    /// </summary>
    public string FinalUrl { get; init; } = string.Empty;

    /// <summary>
    /// Gets the content type the station sent for the stream, for the Test button.
    /// </summary>
    public string ContentType { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the check passed.
    /// </summary>
    public bool Ok => string.IsNullOrEmpty(Problem) && !string.IsNullOrEmpty(Format);

    /// <summary>
    /// Gets the key that says which stream a check belongs to: its address and user agent.
    /// A station whose key changed needs a new check.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The key.</returns>
    public static string KeyFor(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        return (station.StreamUrl ?? string.Empty).Trim() + "\n" + (station.UserAgent ?? string.Empty).Trim();
    }

    /// <summary>
    /// Gets a value indicating whether a station needs its stream checked when it is saved:
    /// it was never checked, its address or user agent changed, or the last check failed.
    /// </summary>
    /// <param name="station">The station as saved before, or null for a new station.</param>
    /// <param name="key">The key of the station being saved.</param>
    /// <returns>True if it needs a check.</returns>
    public static bool IsNeeded(StationConfig? station, string key)
    {
        return station is null
            || !string.Equals(station.CheckedFor, key, StringComparison.Ordinal)
            || station.CheckedUtc == default
            || !string.IsNullOrEmpty(station.CheckProblem);
    }

    /// <summary>
    /// Copies the check onto a station.
    /// </summary>
    /// <param name="station">The station.</param>
    public void ApplyTo(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        var sameStream = string.Equals(station.CheckedFor, For, StringComparison.Ordinal);
        station.CheckedFor = For;
        station.CheckedUtc = CheckedUtc;
        station.CheckProblem = Problem;
        if (!string.IsNullOrEmpty(Problem) && sameStream && !string.IsNullOrEmpty(station.CheckedFormat))
        {
            // A station that played before keeps playing the stream the last good check
            // found, so one failed check doesn't take it off the channel (RS-5, RF-4).
            return;
        }

        station.CheckedFormat = Format;
        station.HlsCodec = HlsCodec;
        station.SampleRate = SampleRate;
        station.Bitrate = Bitrate;
        station.Channels = Channels;
        station.ResolvedUrl = ResolvedUrl;
        if (string.IsNullOrEmpty(Problem))
        {
            station.FailedChecks = 0;
        }
    }

    /// <summary>
    /// Copies the check fields from one station to another.
    /// </summary>
    /// <param name="from">The station to copy from.</param>
    /// <param name="to">The station to copy to.</param>
    public static void CopyFields(StationConfig from, StationConfig to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        to.CheckedFor = from.CheckedFor ?? string.Empty;
        to.CheckedUtc = from.CheckedUtc;
        to.CheckProblem = from.CheckProblem ?? string.Empty;
        to.CheckedFormat = from.CheckedFormat ?? string.Empty;
        to.HlsCodec = from.HlsCodec ?? string.Empty;
        to.SampleRate = from.SampleRate;
        to.Bitrate = from.Bitrate;
        to.Channels = from.Channels;
        to.ResolvedUrl = from.ResolvedUrl ?? string.Empty;
        to.FailedChecks = from.FailedChecks;
    }

    /// <summary>
    /// Clears a station's check fields.
    /// </summary>
    /// <param name="station">The station.</param>
    public static void Clear(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        station.CheckedFor = string.Empty;
        station.CheckedUtc = default;
        station.CheckProblem = string.Empty;
        station.CheckedFormat = string.Empty;
        station.HlsCodec = string.Empty;
        station.SampleRate = 0;
        station.Bitrate = 0;
        station.Channels = 0;
        station.ResolvedUrl = string.Empty;
        station.FailedChecks = 0;
    }

    /// <summary>
    /// Gets a value indicating whether two stations hold the same stream values, so a new
    /// check needs no rewrite of the saved stream.
    /// </summary>
    /// <param name="a">One station.</param>
    /// <param name="b">The other.</param>
    /// <returns>True if the values match.</returns>
    public static bool SameValues(StationConfig a, StationConfig b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return string.Equals(a.CheckedFormat ?? string.Empty, b.CheckedFormat ?? string.Empty, StringComparison.Ordinal)
            && string.Equals(a.HlsCodec ?? string.Empty, b.HlsCodec ?? string.Empty, StringComparison.Ordinal)
            && a.SampleRate == b.SampleRate
            && a.Bitrate == b.Bitrate
            && a.Channels == b.Channels
            && string.Equals(a.ResolvedUrl ?? string.Empty, b.ResolvedUrl ?? string.Empty, StringComparison.Ordinal);
    }
}
