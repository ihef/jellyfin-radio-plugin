using Jellyfin.Plugin.InternetRadio.NowPlaying;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>The answer to the web player's song script.</summary>
public class CurrentSongDto
{
    /// <summary>Gets or sets a value indicating whether the item is an Internet Radio station
    /// and the song display is on.</summary>
    public bool IsStation { get; set; }

    /// <summary>Gets or sets the station's name.</summary>
    public string? Station { get; set; }

    /// <summary>Gets or sets the song, if any.</summary>
    public SongInfo? Song { get; set; }
}
