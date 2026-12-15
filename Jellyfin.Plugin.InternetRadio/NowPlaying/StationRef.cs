namespace Jellyfin.Plugin.InternetRadio.NowPlaying;

/// <summary>A station as the plugin plays it: name, stream address and user agent.</summary>
/// <param name="Name">The station's name.</param>
/// <param name="StreamUrl">The address the station plays from (the resolved one for a playlist or HLS).</param>
/// <param name="UserAgent">The station's user agent setting, when one is sent.</param>
public sealed record StationRef(string Name, string StreamUrl, string? UserAgent);
