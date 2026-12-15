namespace Jellyfin.Plugin.InternetRadioNowPlaying.Songs;

/// <summary>
/// How a station writes the song in its ICY title. Stations differ (home check, 2026-12-13), so the
/// plugin can't guess the order.
/// </summary>
public enum TitlePattern
{
    /// <summary>Use the plugin's built-in choice for the station's host, else <see cref="ArtistTitle"/>.</summary>
    Auto,

    /// <summary><c>Artist - Title</c>: most stations (SomaFM, Radio Paradise, SWR3, Heart, WERS).</summary>
    ArtistTitle,

    /// <summary><c>Title - Artist</c>, spaced. YourClassical writes <c>"Work" - Composer -</c>.</summary>
    TitleArtist,

    /// <summary><c>Title-Artist</c> with a bare hyphen: The Current.</summary>
    TitleArtistHyphen,

    /// <summary><c>Title-Artist-Album</c> with bare hyphens: KCRW.</summary>
    TitleArtistAlbumHyphen,

    /// <summary><c>"Title" by Artist on Show on WFMU</c>: WFMU.</summary>
    QuotedTitleByArtist,

    /// <summary><c>Title by Artist - extra words</c>: Classic Vinyl HD.</summary>
    TitleByArtist,

    /// <summary>The text names a show or programme, not a song: NTS, Deutschlandfunk.</summary>
    ShowName,

    /// <summary>Show the text as it is, as the title.</summary>
    AsIs,

    /// <summary>The text is only the station's name: BBC World Service, Dance Wave!.</summary>
    Ignore,
}
