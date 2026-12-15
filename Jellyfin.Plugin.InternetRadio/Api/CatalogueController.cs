using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Catalogue;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// The settings page's Find a station search in the Radio Browser catalogue (D18).
/// Administrators only (NF-S3). The server asks the catalogue, so the page never contacts it.
/// </summary>
[ApiController]
[Route("InternetRadio/Catalogue")]
[Authorize(Policy = Policies.RequiresElevation)]
[Produces(MediaTypeNames.Application.Json)]
public class CatalogueController : ControllerBase
{
    private const int MaxTextLength = 100;
    private const string Unreachable = "Radio Browser couldn't be reached from the Jellyfin server. Try again in a minute.";

    private readonly CatalogueClient _catalogue;

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogueController"/> class.
    /// </summary>
    /// <param name="catalogue">The catalogue client.</param>
    public CatalogueController(CatalogueClient catalogue)
    {
        _catalogue = catalogue;
    }

    /// <summary>
    /// Searches Radio Browser by part of a name, a country and part of a tag. At least one is needed.
    /// </summary>
    /// <param name="name">Part of the station's name.</param>
    /// <param name="countryCode">A two-letter country code.</param>
    /// <param name="tag">Part of a tag, such as jazz.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Up to 50 stations, most-voted first.</returns>
    [HttpGet("Search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<IReadOnlyList<CatalogueStation>>> Search(
        [FromQuery] string? name,
        [FromQuery] string? countryCode,
        [FromQuery] string? tag,
        CancellationToken cancellationToken)
    {
        var n = name?.Trim() ?? string.Empty;
        var t = tag?.Trim() ?? string.Empty;
        var c = CatalogueClient.CountryCode(countryCode);
        if (n.Length > MaxTextLength || t.Length > MaxTextLength || n.Any(char.IsControl) || t.Any(char.IsControl))
        {
            return BadRequest(new StationSaveProblem { Message = $"Use at most {MaxTextLength} characters in each search box." });
        }

        if (!string.IsNullOrWhiteSpace(countryCode) && c.Length == 0)
        {
            return BadRequest(new StationSaveProblem { Message = "Pick a country from the list." });
        }

        if (n.Length == 0 && t.Length == 0 && c.Length == 0)
        {
            return BadRequest(new StationSaveProblem { Message = "Enter part of a name or a tag, or pick a country." });
        }

        try
        {
            var stations = await _catalogue.SearchAsync(n, c, t, cancellationToken).ConfigureAwait(false);
            return Ok(stations);
        }
        catch (CatalogueUnavailableException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new StationSaveProblem { Message = Unreachable });
        }
    }

    /// <summary>
    /// Gets the countries Radio Browser has stations for, for the search's country list.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The countries, by name.</returns>
    [HttpGet("Countries")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<IReadOnlyList<CatalogueCountry>>> Countries(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _catalogue.GetCountriesAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (CatalogueUnavailableException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new StationSaveProblem { Message = Unreachable });
        }
    }
}
