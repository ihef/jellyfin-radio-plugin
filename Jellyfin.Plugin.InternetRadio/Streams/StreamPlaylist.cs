using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// Reads a station's playlist address: PLS, M3U, ASX or XSPF, which name the stream, and
/// tells an HLS playlist apart (RS-1, RS-2).
/// </summary>
public static partial class StreamPlaylist
{
    /// <summary>
    /// Gets a value indicating whether the start of a response looks like a playlist rather
    /// than audio.
    /// </summary>
    /// <param name="head">The first bytes of the response.</param>
    /// <param name="contentType">The response's media type, in lower case.</param>
    /// <returns>True for a playlist or other text.</returns>
    public static bool LooksLikeText(ReadOnlySpan<byte> head, string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        if (contentType.Contains("mpegurl", StringComparison.Ordinal)
            || contentType.Contains("scpls", StringComparison.Ordinal)
            || contentType.Contains("xspf", StringComparison.Ordinal)
            || contentType.Contains("x-ms-asf", StringComparison.Ordinal)
            || contentType.Contains("x-ms-asx", StringComparison.Ordinal)
            || contentType.StartsWith("text/", StringComparison.Ordinal))
        {
            return true;
        }

        var start = 0;
        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF)
        {
            start = 3;
        }

        while (start < head.Length && (head[start] == ' ' || head[start] == '\t' || head[start] == '\r' || head[start] == '\n'))
        {
            start++;
        }

        var text = System.Text.Encoding.ASCII.GetString(head[start..Math.Min(head.Length, start + 16)]).ToLowerInvariant();
        return text.StartsWith("#extm3u", StringComparison.Ordinal)
            || text.StartsWith("[playlist]", StringComparison.Ordinal)
            || text.StartsWith("<asx", StringComparison.Ordinal)
            || text.StartsWith("<?xml", StringComparison.Ordinal)
            || text.StartsWith("<playlist", StringComparison.Ordinal)
            || text.StartsWith("http://", StringComparison.Ordinal)
            || text.StartsWith("https://", StringComparison.Ordinal);
    }

    /// <summary>
    /// Gets a value indicating whether a playlist is HLS: it has #EXT-X tags.
    /// </summary>
    /// <param name="text">The playlist text.</param>
    /// <returns>True for HLS.</returns>
    public static bool IsHls(string text) =>
        text is not null && text.Contains("#EXT-X-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the stream addresses a PLS, M3U, ASX or XSPF playlist names, in order, made
    /// absolute against the playlist's own address. Only http and https addresses count.
    /// </summary>
    /// <param name="text">The playlist text.</param>
    /// <param name="baseUri">The playlist's address.</param>
    /// <returns>The addresses; empty when the text names none.</returns>
    public static IReadOnlyList<string> Entries(string text, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(baseUri);
        var found = new List<string>();
        var trimmed = text.TrimStart('﻿', ' ', '\t', '\r', '\n');

        if (trimmed.StartsWith('<'))
        {
            // ASX: <ref href="..."/>; XSPF: <location>...</location>.
            foreach (Match m in AsxRef().Matches(trimmed))
            {
                Add(found, System.Net.WebUtility.HtmlDecode(m.Groups["u"].Value), baseUri);
            }

            foreach (Match m in XspfLocation().Matches(trimmed))
            {
                Add(found, System.Net.WebUtility.HtmlDecode(m.Groups["u"].Value), baseUri);
            }

            return found;
        }

        var isPls = trimmed.StartsWith("[playlist]", StringComparison.OrdinalIgnoreCase);
        var plsEntries = new SortedDictionary<int, string>();
        foreach (var raw in trimmed.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (isPls)
            {
                var m = PlsFile().Match(line);
                if (m.Success && int.TryParse(m.Groups["n"].Value, out var n))
                {
                    plsEntries[n] = m.Groups["u"].Value.Trim();
                }

                continue;
            }

            if (!line.StartsWith('#'))
            {
                Add(found, line, baseUri);
            }
        }

        foreach (var url in plsEntries.Values)
        {
            Add(found, url, baseUri);
        }

        return found;
    }

    /// <summary>
    /// Makes an address absolute against a base and keeps it only if it is http or https.
    /// </summary>
    /// <param name="value">The address as written.</param>
    /// <param name="baseUri">The address of the text it was written in.</param>
    /// <returns>The absolute address, or null.</returns>
    public static Uri? Absolute(string value, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(baseUri, value.Trim(), out var uri))
        {
            return null;
        }

        return uri.Scheme is "http" or "https" ? uri : null;
    }

    private static void Add(List<string> found, string value, Uri baseUri)
    {
        var uri = Absolute(value, baseUri);
        if (uri is not null)
        {
            found.Add(uri.AbsoluteUri);
        }
    }

    [GeneratedRegex(@"<ref\s+href\s*=\s*[""'](?<u>[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex AsxRef();

    [GeneratedRegex(@"<location>\s*(?<u>[^<\s]+)\s*</location>", RegexOptions.IgnoreCase)]
    private static partial Regex XspfLocation();

    [GeneratedRegex(@"^File(?<n>\d+)\s*=\s*(?<u>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex PlsFile();
}
