using System.Collections.Generic;
using Jellyfin.Plugin.InternetRadio.Storage;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// The answer to a save that couldn't be done.
/// </summary>
public class StationSaveProblem
{
    /// <summary>
    /// Gets or sets a short message for the whole save.
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the problems with single stations and fields.
    /// </summary>
    public IReadOnlyList<StationError> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets the problems with groups.
    /// </summary>
    public IReadOnlyList<GroupError> GroupErrors { get; set; } = [];
}
