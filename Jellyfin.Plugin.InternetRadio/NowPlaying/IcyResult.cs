namespace Jellyfin.Plugin.InternetRadio.NowPlaying;

/// <summary>What <see cref="IcyReader"/> found.</summary>
public sealed class IcyResult
{
    /// <summary>Gets or sets the reply's status line.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets the address after redirects, if it changed.</summary>
    public string? FinalUrl { get; set; }

    /// <summary>Gets or sets the stream's icy-name header.</summary>
    public string? IcyName { get; set; }

    /// <summary>Gets or sets the icy-metaint value, 0 when none.</summary>
    public int MetaInt { get; set; }

    /// <summary>Gets or sets the titled block that was read.</summary>
    public IcyBlock? Block { get; set; }

    /// <summary>Gets or sets how many advert blocks came before it.</summary>
    public int AdvertsSkipped { get; set; }

    /// <summary>Gets or sets what went wrong, if anything.</summary>
    public string? Problem { get; set; }
}
