namespace Jellyfin.Plugin.InternetRadio.Storage;

/// <summary>
/// One problem with a station group.
/// </summary>
/// <param name="GroupIndex">The group's place in the list, or -1 for the whole list.</param>
/// <param name="Message">What to fix.</param>
public record GroupError(int GroupIndex, string Message);
