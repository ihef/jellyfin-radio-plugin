using System;
using System.Linq;

namespace Jellyfin.Plugin.InternetRadio.Configuration;

/// <summary>
/// The stream formats a station can have, and how a format is guessed from an address.
/// </summary>
public static class StationFormats
{
    /// <summary>MP3 stream.</summary>
    public const string Mp3 = "mp3";

    /// <summary>AAC stream in ADTS frames.</summary>
    public const string Aac = "aac";

    /// <summary>Ogg stream with Vorbis audio.</summary>
    public const string Vorbis = "vorbis";

    /// <summary>Ogg stream with Opus audio.</summary>
    public const string Opus = "opus";

    /// <summary>
    /// HLS: a playlist of short audio segments, which the server always converts (D19).
    /// </summary>
    public const string Hls = "hls";

    /// <summary>
    /// Gets a value indicating whether a value is a known format or empty (guess).
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>True if allowed.</returns>
    public static bool IsAllowed(string? format) =>
        string.IsNullOrEmpty(format) || format is Mp3 or Aac or Vorbis or Opus or Hls;

    /// <summary>
    /// Guesses the format from the words in an address's path, such as "fip-hifi.aac"
    /// or "secretagent-128-mp3".
    /// </summary>
    /// <param name="url">The stream address.</param>
    /// <returns>The format, or null when the address doesn't show it.</returns>
    public static string? GuessFromUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (uri.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
            return Hls;
        }

        var words = uri.AbsolutePath.ToLowerInvariant()
            .Split(['/', '.', '-', '_', ';', ',', '+'], StringSplitOptions.RemoveEmptyEntries);

        // The last word that names a format wins, so ".../mp3/stream.aac" counts as AAC.
        foreach (var word in words.Reverse())
        {
            switch (word)
            {
                case "mp3":
                case "mpeg":
                    return Mp3;
                case "aac":
                case "aacp":
                case "adts":
                    return Aac;
                case "ogg":
                case "oga":
                case "vorbis":
                    return Vorbis;
                case "opus":
                    return Opus;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the format to use for a station: the one set; for a station left on Auto, the one
    /// its last stream check found, or else the one guessed from its address. A station loaded
    /// from a file whose address doesn't show the format plays once its check finds it (SL-16).
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The format, or null when none is known.</returns>
    public static string? Effective(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);
        var found = Found(station);

        // A stream the check found to be HLS plays as HLS whatever format is set, and a station
        // set to HLS plays as the stream the check found, because the two can't play the same way.
        if (found == Hls || (station.Format == Hls && found is not null))
        {
            return found;
        }

        if (!string.IsNullOrEmpty(station.Format))
        {
            return station.Format;
        }

        return found ?? GuessFromUrl(station.StreamUrl);
    }

    /// <summary>
    /// Gets the format the station's last good stream check found, or null when no check has
    /// found one for its address.
    /// </summary>
    /// <param name="station">The station.</param>
    /// <returns>The format, or null.</returns>
    public static string? Found(StationConfig station)
    {
        ArgumentNullException.ThrowIfNull(station);

        // A later failed check keeps what the last good check found (StreamCheck.ApplyTo).
        return IsAllowed(station.CheckedFormat) && !string.IsNullOrEmpty(station.CheckedFormat)
            ? station.CheckedFormat
            : null;
    }

    /// <summary>
    /// Gets the container and codec names Jellyfin uses for a format.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>Container and codec.</returns>
    public static (string Container, string Codec) ToContainerAndCodec(string format) => format switch
    {
        Aac => ("aac", "aac"),
        Vorbis => ("ogg", "vorbis"),
        Opus => ("ogg", "opus"),
        Hls => ("hls", "aac"),
        _ => ("mp3", "mp3")
    };
}
