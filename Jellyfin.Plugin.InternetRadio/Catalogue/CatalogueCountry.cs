namespace Jellyfin.Plugin.InternetRadio.Catalogue;

/// <summary>
/// A country the catalogue has stations for, for the search's country list.
/// </summary>
public class CatalogueCountry
{
    /// <summary>
    /// Gets or sets the two-letter country code.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the country's name, or the code when the catalogue gives no name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how many stations the catalogue has in the country.
    /// </summary>
    public int StationCount { get; set; }
}
