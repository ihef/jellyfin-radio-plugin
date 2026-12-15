using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// Reads HLS playlists: the variants of a multi-variant playlist, the segments of a media
/// playlist, and whether the stream is DRM-protected (RS-2, D19).
/// </summary>
public static class HlsPlaylist
{
    /// <summary>
    /// Gets a value indicating whether the playlist lists variants rather than segments.
    /// </summary>
    /// <param name="text">The playlist text.</param>
    /// <returns>True for a multi-variant playlist.</returns>
    public static bool IsMultiVariant(string text) =>
        text is not null && text.Contains("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Picks the variant to play: the highest bandwidth among the variants with AAC, MP3 or
    /// FLAC audio, preferring ones without video, then AAC or MP3 over FLAC (lighter for the
    /// server to convert), then a known codec over an unknown one. Jellyfin's ffmpeg would
    /// otherwise play the first one listed, which is often the lowest.
    /// </summary>
    /// <param name="text">The multi-variant playlist.</param>
    /// <param name="baseUri">The playlist's address.</param>
    /// <returns>The variant, or null when none plays.</returns>
    public static HlsVariant? BestVariant(string text, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(text);
        var variants = new List<HlsVariant>();
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            if (!lines[i].StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var attributes = Attributes(lines[i]["#EXT-X-STREAM-INF:".Length..]);
            var uriLine = lines.Skip(i + 1).FirstOrDefault(l => l.Length > 0 && !l.StartsWith('#'));
            var uri = uriLine is null ? null : StreamPlaylist.Absolute(uriLine, baseUri);
            if (uri is null)
            {
                continue;
            }

            attributes.TryGetValue("CODECS", out var codecs);
            attributes.TryGetValue("BANDWIDTH", out var bandwidthText);
            _ = int.TryParse(bandwidthText, NumberStyles.None, CultureInfo.InvariantCulture, out var bandwidth);
            var (audio, video) = ReadCodecs(codecs);
            variants.Add(new HlsVariant(uri.AbsoluteUri, bandwidth, audio, video));
        }

        return variants
            .Where(v => v.Audio is HlsAudio.Aac or HlsAudio.Mp3 or HlsAudio.Flac or HlsAudio.Unknown)
            .OrderBy(v => v.HasVideo)
            .ThenByDescending(v => v.Audio switch { HlsAudio.Aac or HlsAudio.Mp3 => 2, HlsAudio.Flac => 1, _ => 0 })
            .ThenByDescending(v => v.Bandwidth)
            .FirstOrDefault();
    }

    /// <summary>
    /// Gets a value indicating whether a playlist lists variants and none of them plays.
    /// </summary>
    /// <param name="text">The multi-variant playlist.</param>
    /// <returns>True when every variant has audio the plugin doesn't play.</returns>
    public static bool HasOnlyOtherAudio(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var kinds = text.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            .Select(l => Attributes(l["#EXT-X-STREAM-INF:".Length..]).TryGetValue("CODECS", out var c) ? ReadCodecs(c).Audio : HlsAudio.Unknown)
            .ToList();
        return kinds.Count > 0 && kinds.All(k => k == HlsAudio.Other);
    }

    /// <summary>
    /// Gets a value indicating whether an HLS playlist is DRM-protected. AES-128 encryption is fine, because ffmpeg fetches the key itself; SAMPLE-AES and any
    /// key format other than identity mean DRM.
    /// </summary>
    /// <param name="text">A multi-variant or media playlist.</param>
    /// <returns>True for DRM.</returns>
    public static bool IsDrmProtected(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            string rest;
            if (line.StartsWith("#EXT-X-KEY:", StringComparison.OrdinalIgnoreCase))
            {
                rest = line["#EXT-X-KEY:".Length..];
            }
            else if (line.StartsWith("#EXT-X-SESSION-KEY:", StringComparison.OrdinalIgnoreCase))
            {
                rest = line["#EXT-X-SESSION-KEY:".Length..];
            }
            else
            {
                continue;
            }

            var a = Attributes(rest);
            var method = a.TryGetValue("METHOD", out var m) ? m.ToUpperInvariant() : "NONE";
            if (method.StartsWith("SAMPLE-AES", StringComparison.Ordinal))
            {
                return true;
            }

            if (a.TryGetValue("KEYFORMAT", out var format) && !string.Equals(format, "identity", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets a value indicating whether a media playlist's segments are AES-128 encrypted.
    /// </summary>
    /// <param name="text">The media playlist.</param>
    /// <returns>True if they are.</returns>
    public static bool IsEncrypted(string text) =>
        text is not null && text.Split('\n').Any(l => l.Trim().StartsWith("#EXT-X-KEY:", StringComparison.OrdinalIgnoreCase)
            && !l.Contains("METHOD=NONE", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets the address of a media playlist's last segment, the one nearest live.
    /// </summary>
    /// <param name="text">The media playlist.</param>
    /// <param name="baseUri">The playlist's address.</param>
    /// <returns>The address, or null when the playlist lists no segment.</returns>
    public static Uri? LastSegment(string text, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        string? last = null;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
            {
                last = lines.Skip(i + 1).FirstOrDefault(l => l.Length > 0 && !l.StartsWith('#')) ?? last;
            }
        }

        return last is null ? null : StreamPlaylist.Absolute(last, baseUri);
    }

    /// <summary>
    /// Gets the address of the fMP4 initialisation section, when the playlist has one.
    /// </summary>
    /// <param name="text">The media playlist.</param>
    /// <param name="baseUri">The playlist's address.</param>
    /// <returns>The address, or null.</returns>
    public static Uri? InitSection(string text, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(text);
        var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("#EXT-X-MAP:", StringComparison.OrdinalIgnoreCase));
        return line is not null && Attributes(line["#EXT-X-MAP:".Length..]).TryGetValue("URI", out var uri)
            ? StreamPlaylist.Absolute(uri, baseUri)
            : null;
    }

    /// <summary>
    /// Reads what a CODECS attribute says.
    /// </summary>
    /// <param name="codecs">The attribute's value, or null.</param>
    /// <returns>The audio kind and whether there is video.</returns>
    public static (HlsAudio Audio, bool HasVideo) ReadCodecs(string? codecs)
    {
        if (string.IsNullOrWhiteSpace(codecs))
        {
            return (HlsAudio.Unknown, false);
        }

        var audio = HlsAudio.Unknown;
        var video = false;
        foreach (var raw in codecs.Split(','))
        {
            var c = raw.Trim().ToLowerInvariant();
            if (c is "mp4a.40.34" or "mp4a.69" or "mp4a.6b" or "mp3")
            {
                audio = audio == HlsAudio.Other ? audio : HlsAudio.Mp3;
            }
            else if (c.StartsWith("mp4a.", StringComparison.Ordinal))
            {
                audio = audio == HlsAudio.Other ? audio : HlsAudio.Aac;
            }
            else if (c.StartsWith("avc", StringComparison.Ordinal) || c.StartsWith("hvc", StringComparison.Ordinal)
                || c.StartsWith("hev", StringComparison.Ordinal) || c.StartsWith("vp0", StringComparison.Ordinal)
                || c.StartsWith("av01", StringComparison.Ordinal) || c.StartsWith("dvh", StringComparison.Ordinal))
            {
                video = true;
            }
            else if (c is "aac" or "he-aac" or "aac+")
            {
                // Not the standard spelling, but some servers write it.
                audio = audio == HlsAudio.Other ? audio : HlsAudio.Aac;
            }
            else if (c is "flac" or "fla")
            {
                audio = audio is HlsAudio.Other or HlsAudio.Aac or HlsAudio.Mp3 ? audio : HlsAudio.Flac;
            }
            else if (IsOtherAudio(c))
            {
                audio = HlsAudio.Other;
            }

            // Anything else (an unfamiliar or misspelt code, or a metadata track) says
            // nothing; the check reads a segment to find out.
        }

        return (audio, video);
    }

    // Audio codes the plugin can't play: AC-3, E-AC-3, AC-4, FLAC, Opus, ALAC, Vorbis, DTS.
    private static bool IsOtherAudio(string c) =>
        c is "ac-3" or "ec-3" or "ac-4" or "opus" or "alac" or "vorbis"
        || c.StartsWith("ac-4", StringComparison.Ordinal) || c.StartsWith("dts", StringComparison.Ordinal);

    /// <summary>
    /// Reads an HLS attribute list: NAME=value pairs, values optionally quoted.
    /// </summary>
    /// <param name="text">The text after the tag's colon.</param>
    /// <returns>The attributes, names in upper case.</returns>
    public static Dictionary<string, string> Attributes(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var i = 0;
        text ??= string.Empty;
        while (i < text.Length)
        {
            var eq = text.IndexOf('=', i);
            if (eq < 0)
            {
                break;
            }

            var name = text[i..eq].Trim().TrimStart(',').Trim();
            string value;
            var j = eq + 1;
            if (j < text.Length && text[j] == '"')
            {
                var close = text.IndexOf('"', j + 1);
                close = close < 0 ? text.Length : close;
                value = text[(j + 1)..close];
                i = close + 1;
            }
            else
            {
                var comma = text.IndexOf(',', j);
                comma = comma < 0 ? text.Length : comma;
                value = text[j..comma];
                i = comma;
            }

            if (i < text.Length && text[i] == ',')
            {
                i++;
            }

            if (name.Length > 0)
            {
                result[name.ToUpperInvariant()] = value.Trim();
            }
        }

        return result;
    }
}
