namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// One variant of a multi-variant HLS playlist.
/// </summary>
/// <param name="Url">The variant's media playlist address.</param>
/// <param name="Bandwidth">Its BANDWIDTH, in bits per second, or 0.</param>
/// <param name="Audio">What its CODECS say about its audio.</param>
/// <param name="HasVideo">Whether its CODECS list video.</param>
public sealed record HlsVariant(string Url, int Bandwidth, HlsAudio Audio, bool HasVideo);
