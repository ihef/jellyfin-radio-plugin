using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// Turns an ICY title into artist, title, album or show, by the station's <see cref="TitlePattern"/>.
/// </summary>
public static partial class TitleParser
{
    /// <summary>
    /// Picks the built-in pattern for a stream address, from the stations in the project owner's home check.
    /// </summary>
    /// <param name="streamUrl">The stream address.</param>
    /// <returns>The pattern; <see cref="TitlePattern.ArtistTitle"/> when the host isn't known.</returns>
    public static TitlePattern ForHost(string streamUrl)
    {
        var host = Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : string.Empty;
        if (host.EndsWith("kcrw.com", StringComparison.Ordinal))
        {
            return TitlePattern.TitleArtistAlbumHyphen;
        }

        if (host.StartsWith("current.", StringComparison.Ordinal) && host.EndsWith("publicradio.org", StringComparison.Ordinal))
        {
            return TitlePattern.TitleArtistHyphen;
        }

        if (host.EndsWith("publicradio.org", StringComparison.Ordinal))
        {
            // YourClassical streams: "Work" - Composer -
            return TitlePattern.TitleArtist;
        }

        if (host.EndsWith("wfmu.org", StringComparison.Ordinal))
        {
            return TitlePattern.QuotedTitleByArtist;
        }

        if (host.EndsWith("walmradio.com", StringComparison.Ordinal))
        {
            return TitlePattern.TitleByArtist;
        }

        if (host.EndsWith("ntslive.net", StringComparison.Ordinal) || host.EndsWith("dlf.de", StringComparison.Ordinal))
        {
            return TitlePattern.ShowName;
        }

        if (host.EndsWith("bbcmedia.co.uk", StringComparison.Ordinal) || host.EndsWith("bbci.co.uk", StringComparison.Ordinal))
        {
            return TitlePattern.Ignore;
        }

        return TitlePattern.ArtistTitle;
    }

    /// <summary>
    /// Reads the song out of an ICY block.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <param name="pattern">The pattern; Auto is not allowed here.</param>
    /// <param name="stationNames">Names the station goes by (its own name, icy-name); a title equal to one of these is not a song.</param>
    /// <param name="song">The answer to fill in.</param>
    public static void Apply(IcyBlock block, TitlePattern pattern, string?[] stationNames, SongInfo song)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(stationNames);
        ArgumentNullException.ThrowIfNull(song);

        var raw = block.StreamTitle.Trim();
        song.Raw = raw;
        song.Pattern = pattern.ToString();
        if (raw.Length == 0 || pattern == TitlePattern.Ignore || IsStationName(raw, stationNames))
        {
            return;
        }

        // Some stations send a promotion instead of a song, such as Dance Wave!'s "Tracklist: https://...".
        if (WebAddressRegex().IsMatch(raw))
        {
            song.Problem = "The station sends a web address instead of a song";
            return;
        }

        // Jazz24 and some other StreamGuys stations put artist and title in StreamUrl as a query string.
        var extra = block.StreamUrl;
        if (extra.StartsWith('&') && extra.Contains("title=", StringComparison.Ordinal))
        {
            var artist = QueryValue(extra, "artist");
            var title = QueryValue(extra, "title");
            if (!string.IsNullOrEmpty(title))
            {
                song.Artist = NullIfEmpty(artist);
                song.Title = title;
                song.Album = NullIfEmpty(QueryValue(extra, "album"));
                return;
            }
        }

        // Radio Paradise sends the album cover's address in StreamUrl.
        if (extra.Contains("radioparadise.com/covers/", StringComparison.OrdinalIgnoreCase))
        {
            song.CoverUrl = extra;
        }

        switch (pattern)
        {
            case TitlePattern.ArtistTitle:
                Split(raw, " - ", out var a1, out var t1);
                song.Artist = a1;
                song.Title = t1 ?? raw;
                break;
            case TitlePattern.TitleArtist:
                SplitParts(raw, " - ", song, titleFirst: true);
                break;
            case TitlePattern.TitleArtistHyphen:
            case TitlePattern.TitleArtistAlbumHyphen:
                var parts = raw.Split('-', StringSplitOptions.TrimEntries);
                var wanted = pattern == TitlePattern.TitleArtistHyphen ? 2 : 3;
                if (parts.Length == wanted)
                {
                    song.Title = NullIfEmpty(parts[0]);
                    song.Artist = NullIfEmpty(parts[1]);
                    song.Album = wanted == 3 ? NullIfEmpty(parts[2]) : null;
                }
                else
                {
                    // A hyphen inside a name makes the split unsafe; show the text whole.
                    song.Title = raw;
                }

                break;
            case TitlePattern.QuotedTitleByArtist:
                var q = QuotedByRegex().Match(raw);
                if (q.Success)
                {
                    song.Title = q.Groups["title"].Value.Trim();
                    song.Artist = q.Groups["artist"].Value.Trim();
                    song.Show = NullIfEmpty(q.Groups["show"].Value.Trim());
                }
                else
                {
                    song.Title = raw;
                }

                break;
            case TitlePattern.TitleByArtist:
                var body = raw;
                var dash = body.LastIndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0)
                {
                    body = body[..dash];
                }

                // The last " by " is safest: titles such as "Stand by Me" hold one.
                var by = body.LastIndexOf(" by ", StringComparison.Ordinal);
                if (by > 0)
                {
                    song.Title = body[..by].Trim();
                    song.Artist = NullIfEmpty(body[(by + 4)..].Trim());
                }
                else
                {
                    song.Title = raw;
                }

                break;
            case TitlePattern.ShowName:
                // NTS writes "NTS 1 - SHOW NAME"; Deutschlandfunk writes just the programme.
                var sep = raw.IndexOf(" - ", StringComparison.Ordinal);
                song.Show = sep > 0 && IsStationName(raw[..sep], stationNames) || raw.StartsWith("NTS", StringComparison.Ordinal) && sep > 0
                    ? raw[(sep + 3)..].Trim()
                    : raw;
                break;
            default:
                song.Title = raw;
                break;
        }
    }

    private static void SplitParts(string raw, string separator, SongInfo song, bool titleFirst)
    {
        var parts = raw.Split(separator, StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            song.Title = raw;
            return;
        }

        var first = Unquote(parts[0]);
        var second = parts[1].TrimEnd('-', ' ');
        song.Title = titleFirst ? first : second;
        song.Artist = NullIfEmpty(titleFirst ? second : first);

        // YourClassical adds the performers: "Work" - Composer - Performers.
        var rest = string.Join(" - ", parts.Skip(2)).Trim('-', ' ');
        if (titleFirst && rest.Length > 0)
        {
            song.Artist = song.Artist is null ? rest : song.Artist + ", " + rest;
        }
    }

    private static void Split(string raw, string separator, out string? before, out string? after)
    {
        var i = raw.IndexOf(separator, StringComparison.Ordinal);
        if (i <= 0)
        {
            before = null;
            after = null;
            return;
        }

        before = NullIfEmpty(raw[..i].Trim());
        after = NullIfEmpty(raw[(i + separator.Length)..].Trim());
    }

    private static bool IsStationName(string text, string?[] names)
    {
        foreach (var name in names)
        {
            if (!string.IsNullOrWhiteSpace(name) && text.Trim().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string Unquote(string s)
    {
        s = s.Trim();
        return s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
    }

    private static string? QueryValue(string query, string key)
    {
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0 && pair[..eq].Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' ')).Trim();
            }
        }

        return null;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [GeneratedRegex("^\"(?<title>.+?)\" by (?<artist>.+?)(?: on (?<show>.+?))?(?: on WFMU)?$", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedByRegex();

    [GeneratedRegex(@"https?://|\bwww\.", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex WebAddressRegex();
}
