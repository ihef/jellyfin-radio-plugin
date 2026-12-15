namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// One address to test with the Test button (SL-8).
/// </summary>
public class StreamTestRequestDto
{
    /// <summary>
    /// Gets or sets the stream address as typed.
    /// </summary>
    public string StreamUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the user agent to send, or empty for the default.
    /// </summary>
    public string UserAgent { get; set; } = string.Empty;
}
