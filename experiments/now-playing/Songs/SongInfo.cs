using System;

namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// What a station is playing, as the plugin read it.
/// </summary>
public sealed class SongInfo
{
    /// <summary>Gets or sets the artist (or composer), if known.</summary>
    public string? Artist { get; set; }

    /// <summary>Gets or sets the song (or work) title, if known.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets the album, if known.</summary>
    public string? Album { get; set; }

    /// <summary>Gets or sets the show or programme name, if the station sends one.</summary>
    public string? Show { get; set; }

    /// <summary>Gets or sets a cover picture address, if the station sends one.</summary>
    public string? CoverUrl { get; set; }

    /// <summary>Gets or sets where the song came from: Radio France API, ICY, or none.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Gets or sets the title pattern used for ICY text.</summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>Gets or sets the text as the station sent it.</summary>
    public string Raw { get; set; } = string.Empty;

    /// <summary>Gets or sets what went wrong, if nothing could be read.</summary>
    public string? Problem { get; set; }

    /// <summary>Gets or sets how many advert blocks were skipped before the title.</summary>
    public int AdvertsSkipped { get; set; }

    /// <summary>Gets or sets when the song was read, in UTC.</summary>
    public DateTime ReadUtc { get; set; }

    /// <summary>Gets or sets how long the read took, in milliseconds.</summary>
    public long ElapsedMs { get; set; }

    /// <summary>Gets or sets a value indicating whether this answer came from the cache.</summary>
    public bool Cached { get; set; }

    /// <summary>Copies this answer.</summary>
    /// <returns>A copy.</returns>
    public SongInfo Copy() => (SongInfo)MemberwiseClone();
}
