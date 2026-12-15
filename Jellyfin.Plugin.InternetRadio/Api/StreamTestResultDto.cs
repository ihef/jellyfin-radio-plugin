namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// What the Test button found (SL-8).
/// </summary>
public class StreamTestResultDto
{
    /// <summary>
    /// Gets or sets a value indicating whether the stream plays.
    /// </summary>
    public bool Ok { get; set; }

    /// <summary>
    /// Gets or sets why it doesn't, or empty.
    /// </summary>
    public string Problem { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the format found: mp3, aac, vorbis, opus or hls.
    /// </summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the sample rate in hertz, or 0.
    /// </summary>
    public int SampleRate { get; set; }

    /// <summary>
    /// Gets or sets the audio codec inside an HLS stream, or empty.
    /// </summary>
    public string HlsCodec { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the bitrate in bits per second, or 0.
    /// </summary>
    public int Bitrate { get; set; }

    /// <summary>
    /// Gets or sets the number of channels, or 0.
    /// </summary>
    public int Channels { get; set; }

    /// <summary>
    /// Gets or sets the content type the stream was sent with.
    /// </summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address the station plays from when the address typed is a playlist.
    /// </summary>
    public string ResolvedUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the last address read, after redirects and playlists.
    /// </summary>
    public string FinalUrl { get; set; } = string.Empty;
}
