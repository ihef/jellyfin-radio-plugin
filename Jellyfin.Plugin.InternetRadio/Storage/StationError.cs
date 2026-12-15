namespace Jellyfin.Plugin.InternetRadio.Storage;

/// <summary>
/// One problem with the station list.
/// </summary>
/// <param name="StationIndex">The station's place in the list, or -1 for the whole list.</param>
/// <param name="Field">The field's name, or empty for the whole station.</param>
/// <param name="Message">What to fix.</param>
public record StationError(int StationIndex, string Field, string Message);
