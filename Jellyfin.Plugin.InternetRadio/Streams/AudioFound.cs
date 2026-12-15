namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// What <see cref="AudioFrameReader"/> found at the start of a stream.
/// </summary>
/// <param name="Format">One of the station formats.</param>
/// <param name="SampleRate">Sample rate in Hz.</param>
/// <param name="Bitrate">Bitrate in bits per second, or 0 when the frames don't show it.</param>
/// <param name="Channels">Channel count.</param>
public readonly record struct AudioFound(string Format, int SampleRate, int Bitrate, int Channels);
