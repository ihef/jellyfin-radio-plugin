namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// What an HLS variant's CODECS attribute says about its audio.
/// </summary>
public enum HlsAudio
{
    /// <summary>The playlist doesn't say.</summary>
    Unknown,

    /// <summary>AAC audio.</summary>
    Aac,

    /// <summary>MP3 audio.</summary>
    Mp3,

    /// <summary>FLAC audio, which the server converts like any HLS stream.</summary>
    Flac,

    /// <summary>Audio the plugin doesn't play, such as AC-3, E-AC-3 or Opus.</summary>
    Other
}
