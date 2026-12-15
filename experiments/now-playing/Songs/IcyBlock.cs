using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// One ICY metadata block, such as <c>StreamTitle='Artist - Title';StreamUrl='';</c>, read into its
/// key and value pairs.
/// </summary>
public sealed partial class IcyBlock
{
    private IcyBlock(string text, Dictionary<string, string> values)
    {
        Text = text;
        Values = values;
    }

    /// <summary>Gets the whole block as text.</summary>
    public string Text { get; }

    /// <summary>Gets the block's values by key, such as StreamTitle and StreamUrl.</summary>
    public IReadOnlyDictionary<string, string> Values { get; }

    /// <summary>Gets the StreamTitle value, or an empty string.</summary>
    public string StreamTitle => Values.TryGetValue("StreamTitle", out var v) ? v : string.Empty;

    /// <summary>Gets the StreamUrl value, or an empty string.</summary>
    public string StreamUrl => Values.TryGetValue("StreamUrl", out var v) ? v : string.Empty;

    /// <summary>
    /// Gets a value indicating whether the block marks an advert (adw_ad='true', sent by stations that
    /// insert ads, such as KEXP, KCRW, The Current and WBUR).
    /// </summary>
    /// <remarks>Also true for a title that only says it is an advert, such as WQXR's "Advert - Advert".</remarks>
    public bool IsAdvert => (Values.TryGetValue("adw_ad", out var v) && v.Equals("true", StringComparison.OrdinalIgnoreCase))
        || AdvertTitleRegex().IsMatch(StreamTitle);

    /// <summary>Gets a value indicating whether the block holds a song or show title worth showing.</summary>
    public bool HasTitle => !IsAdvert && StreamTitle.Trim().Length > 0;

    /// <summary>Reads a block from the bytes that follow the length byte.</summary>
    /// <param name="bytes">The block, with or without its trailing zero bytes.</param>
    /// <returns>The block.</returns>
    public static IcyBlock FromBytes(ReadOnlySpan<byte> bytes)
    {
        var zero = bytes.IndexOf((byte)0);
        if (zero >= 0)
        {
            bytes = bytes[..zero];
        }

        // Most stations send UTF-8; older Shoutcast servers send Latin-1.
        var text = Encoding.UTF8.GetString(bytes);
        if (text.Contains('�', StringComparison.Ordinal))
        {
            text = Encoding.Latin1.GetString(bytes);
        }

        return FromText(text);
    }

    /// <summary>Reads a block from its text.</summary>
    /// <param name="text">The block's text.</param>
    /// <returns>The block.</returns>
    public static IcyBlock FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var i = 0;
        while (i < text.Length)
        {
            var eq = text.IndexOf("='", i, StringComparison.Ordinal);
            if (eq < 0)
            {
                break;
            }

            var key = text[i..eq].Trim(' ', ';');
            var start = eq + 2;

            // A value can hold apostrophes (Don't You Want Me), so it ends at "';" or at the last "'".
            var end = text.IndexOf("';", start, StringComparison.Ordinal);
            if (end < 0)
            {
                end = text.LastIndexOf('\'');
                if (end < start)
                {
                    end = text.Length;
                }
            }

            if (key.Length > 0)
            {
                values[key] = text[start..end];
            }

            i = end + 2;
        }

        return new IcyBlock(text, values);
    }

    [GeneratedRegex(@"^\s*(?:advert|advertisement|commercial|ad break)(?:\s*-\s*(?:advert|advertisement|commercial|ad break))?\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AdvertTitleRegex();
}
