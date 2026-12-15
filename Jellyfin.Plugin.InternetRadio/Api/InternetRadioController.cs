using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Import;
using Jellyfin.Plugin.InternetRadio.Storage;
using Jellyfin.Plugin.InternetRadio.Streams;
using Jellyfin.Plugin.InternetRadio.Tasks;
using MediaBrowser.Common.Api;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.InternetRadio.Api;

/// <summary>
/// The settings page's own endpoints. Administrators only (NF-S3).
/// </summary>
[ApiController]
[Route("InternetRadio")]
[Authorize(Policy = Policies.RequiresElevation)]
[Produces(MediaTypeNames.Application.Json)]
public class InternetRadioController : ControllerBase
{
    // At most this many station streams are opened at once while a save checks them.
    private const int MaxChecksAtOnce = 6;

    private const string StarterResource = "Jellyfin.Plugin.InternetRadio.Defaults.starter-stations.json";

    private const string ChangedMessage = "The station list changed since this page opened. Reload the page and make the change again.";

    private readonly StreamProbe _probe;
    private readonly StationCheckQueue _checks;
    private readonly ITaskManager _taskManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="InternetRadioController"/> class.
    /// </summary>
    /// <param name="probe">The stream checker.</param>
    /// <param name="checks">The background stream checks.</param>
    /// <param name="taskManager">The scheduled task manager.</param>
    public InternetRadioController(StreamProbe probe, StationCheckQueue checks, ITaskManager taskManager)
    {
        _probe = probe;
        _checks = checks;
        _taskManager = taskManager;
    }

    /// <summary>
    /// Starts the daily check of every station now (RF-2). Returns at once; the task runs in
    /// Scheduled Tasks, and the station list shows its results when it ends.
    /// </summary>
    /// <returns>No content.</returns>
    [HttpPost("Refresh")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult Refresh()
    {
        _taskManager.QueueScheduledTask<RefreshStationsTask>();
        return NoContent();
    }

    /// <summary>
    /// Gets the station list.
    /// </summary>
    /// <returns>The list and its revision.</returns>
    [HttpGet("Stations")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<StationListDto> GetStations()
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return ToDto(plugin.Configuration, _checks, IsRefreshing());
    }

    /// <summary>
    /// Tests one stream address now, without saving anything (SL-8).
    /// </summary>
    /// <param name="request">The address and user agent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the check found.</returns>
    [HttpPost("Stations/Test")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StreamTestResultDto>> TestStream([FromBody] StreamTestRequestDto request, CancellationToken cancellationToken)
    {
        var url = request?.StreamUrl?.Trim() ?? string.Empty;
        if (!StationRules.IsWebUrl(url))
        {
            return BadRequest(new StationSaveProblem { Message = "Type a full address that starts with http:// or https://." });
        }

        var station = new StationConfig { Name = "Test", StreamUrl = url, UserAgent = request!.UserAgent?.Trim() ?? string.Empty };
        var check = await _probe.CheckAsync(station, cancellationToken).ConfigureAwait(false);
        return new StreamTestResultDto
        {
            Ok = check.Ok,
            Problem = check.Problem,
            Format = check.Format,
            HlsCodec = check.HlsCodec,
            SampleRate = check.SampleRate,
            Bitrate = check.Bitrate,
            Channels = check.Channels,
            ContentType = check.ContentType,
            ResolvedUrl = check.ResolvedUrl,
            FinalUrl = check.FinalUrl
        };
    }

    /// <summary>
    /// Saves the whole station list: checks it, checks the streams of new and changed
    /// stations (and any whose last check failed), saves it, and updates the channel
    /// (SL-9, SL-10, MS-5).
    /// </summary>
    /// <param name="list">The list, in order, with the revision it was read at.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The saved list, or what to fix.</returns>
    [HttpPut("Stations")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StationListDto>> SaveStations([FromBody] StationListDto list, CancellationToken cancellationToken)
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var stations = list?.Stations ?? [];
        // A save without groups keeps the saved ones; copies, because saving tidies them in place.
        var groups = list?.Groups ?? (plugin.Configuration.Groups ?? [])
            .Where(g => g is not null)
            .Select(g => (GroupConfig?)new GroupConfig { Id = g.Id, Name = g.Name, SortIndex = g.SortIndex })
            .ToList();
        var groupErrors = StationRules.ValidateGroups(groups);
        var groupIds = groups.Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Id)).Select(g => g!.Id.Trim()).ToList();
        var errors = StationRules.Validate(stations, groupIds);
        if (groupErrors.Count > 0 || errors.Count > 0)
        {
            return BadRequest(new StationSaveProblem
            {
                Message = groupErrors.Count > 0 && errors.Count == 0
                    ? "Some folders need a fix before they can be saved."
                    : "Some stations need a fix before they can be saved.",
                Errors = errors,
                GroupErrors = groupErrors
            });
        }

        if (list!.Revision != plugin.Configuration.Revision)
        {
            return Conflict(new StationSaveProblem { Message = ChangedMessage });
        }

        // Check streams before taking the lock: each check can take a few seconds.
        var saved = (plugin.Configuration.Stations ?? [])
            .Where(s => s is not null && !string.IsNullOrEmpty(s.Id))
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var toCheck = stations
            .Where(s => s is not null)
            .Select(s => s!)
            .Where(s => StreamCheck.IsNeeded(saved.GetValueOrDefault(s.Id?.Trim() ?? string.Empty), StreamCheck.KeyFor(s)))
            .Where(s => !IsCheckingSame(s, saved))
            .ToList();
        using var gate = new SemaphoreSlim(MaxChecksAtOnce);
        var results = await Task.WhenAll(toCheck.Select(async s =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await _probe.CheckAsync(s, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);
        var checks = new Dictionary<StationConfig, StreamCheck>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < toCheck.Count; i++)
        {
            checks[toCheck[i]] = results[i];
        }

        // A new address that neither shows the format nor gave it to the check can't play,
        // and neither can one the check refused.
        var formatErrors = new List<StationError>();
        for (var i = 0; i < stations.Count; i++)
        {
            var s = stations[i]!;
            var known = saved.TryGetValue(s.Id?.Trim() ?? string.Empty, out var earlier)
                && string.Equals(StreamCheck.KeyFor(earlier), StreamCheck.KeyFor(s), StringComparison.Ordinal);

            // A new or changed address the plugin can never play, such as DRM-protected HLS (RS-2).
            if (!known && checks.TryGetValue(s, out var refused) && refused.Refused)
            {
                formatErrors.Add(new StationError(i, nameof(StationConfig.StreamUrl), refused.Problem));
                continue;
            }

            if (!string.IsNullOrEmpty(s.Format) || StationFormats.GuessFromUrl(s.StreamUrl) is not null)
            {
                continue;
            }

            if (checks.TryGetValue(s, out var check))
            {
                if (string.IsNullOrEmpty(check.Problem) && !string.IsNullOrEmpty(check.Format))
                {
                    continue;
                }
            }
            else if (saved.TryGetValue(s.Id?.Trim() ?? string.Empty, out var before)
                && string.Equals(StreamCheck.KeyFor(before), StreamCheck.KeyFor(s), StringComparison.Ordinal))
            {
                // Unchanged address: it plays once its check finds the format (SL-16).
                continue;
            }

            formatErrors.Add(new StationError(i, nameof(StationConfig.Format), StationRules.UnknownFormatMessage));
        }

        if (formatErrors.Count > 0)
        {
            return BadRequest(new StationSaveProblem { Message = "Some stations need a fix before they can be saved.", Errors = formatErrors });
        }

        return Plugin.WithStationsLock<ActionResult<StationListDto>>(() =>
        {
            if (list.Revision != plugin.Configuration.Revision)
            {
                return Conflict(new StationSaveProblem { Message = ChangedMessage });
            }

            var next = new PluginConfiguration
            {
                SchemaVersion = PluginConfiguration.CurrentSchemaVersion,
                Revision = plugin.Configuration.Revision,
                Stations = stations.Select(s => s!).ToArray(),
                Groups = groups.Select(g => g!).ToArray(),
                ShowAllStationsFolder = list.ShowAllStationsFolder ?? plugin.Configuration.ShowAllStationsFolder,
                HideUnavailableStations = list.HideUnavailableStations ?? plugin.Configuration.HideUnavailableStations,
                ShowNowPlaying = list.ShowNowPlaying ?? plugin.Configuration.ShowNowPlaying
            };

            plugin.SaveStations(next, checks);
            QueueUnchecked(plugin.Configuration);
            return ToDto(plugin.Configuration, _checks, IsRefreshing());
        });
    }

    /// <summary>
    /// Reads a station file, M3U or PLS file and returns what loading it would do (SL-14).
    /// Saves nothing.
    /// </summary>
    /// <param name="request">The file's text and the mode.</param>
    /// <returns>The preview.</returns>
    [HttpPost("Import")]
    [Consumes(MediaTypeNames.Application.Json)]
    [RequestSizeLimit(4 * 1024 * 1024)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<ImportPreviewDto> PreviewImport([FromBody] ImportRequestDto request)
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (!TryPlan(request, plugin.Configuration, out var plan, out var problem))
        {
            return BadRequest(problem);
        }

        return ToPreview(plan!, plugin.Configuration.Revision);
    }

    /// <summary>
    /// Loads a station file, M3U or PLS file: reads it again, saves the list as one change
    /// and queues stream checks for the stations it added or changed (SL-14 to SL-16).
    /// </summary>
    /// <param name="request">The same text and mode as the preview, with its revision.</param>
    /// <returns>The saved list.</returns>
    [HttpPost("Import/Apply")]
    [Consumes(MediaTypeNames.Application.Json)]
    [RequestSizeLimit(4 * 1024 * 1024)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<StationListDto> ApplyImport([FromBody] ImportRequestDto request)
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return Plugin.WithStationsLock<ActionResult<StationListDto>>(() =>
        {
            if (request is null || request.Revision != plugin.Configuration.Revision)
            {
                return Conflict(new StationSaveProblem { Message = "The station list changed since the preview. Load the file again to see what it adds now." });
            }

            if (!TryPlan(request, plugin.Configuration, out var plan, out var problem))
            {
                return BadRequest(problem);
            }

            plugin.SaveStations(plan!.Next, new Dictionary<StationConfig, StreamCheck>(ReferenceEqualityComparer.Instance));
            QueueUnchecked(plugin.Configuration);
            return ToDto(plugin.Configuration, _checks, IsRefreshing());
        });
    }

    /// <summary>
    /// Gets the station list as a file: a station file (SL-11) or an M3U playlist (SL-7).
    /// </summary>
    /// <param name="format">stations or m3u.</param>
    /// <returns>The file, as a download.</returns>
    [HttpGet("Export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult Export([FromQuery] string format = "stations")
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var config = plugin.Configuration;
        if (string.Equals(format, "m3u", StringComparison.OrdinalIgnoreCase))
        {
            return File(Encoding.UTF8.GetBytes(StationFileWriter.WriteM3u(config)), "audio/x-mpegurl", "internet-radio-stations.m3u");
        }

        if (string.Equals(format, "stations", StringComparison.OrdinalIgnoreCase))
        {
            return File(Encoding.UTF8.GetBytes(StationFileWriter.WriteStationFile(config, "My stations")), MediaTypeNames.Application.Json, "internet-radio-stations.json");
        }

        return BadRequest(new StationSaveProblem { Message = "Use format=stations or format=m3u." });
    }

    /// <summary>
    /// Gets the plugin's radio picture, which stations without a logo show (IM-2), for the
    /// logo preview in the station form.
    /// </summary>
    /// <returns>The picture.</returns>
    [HttpGet("Images/Station")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult StationImage()
    {
        using var stream = typeof(InternetRadioController).Assembly.GetManifestResourceStream("Jellyfin.Plugin.InternetRadio.Images.station.png");
        if (stream is null)
        {
            return NotFound();
        }

        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return File(copy.ToArray(), "image/png");
    }

    /// <summary>
    /// Gets the starter station file that ships with the plugin (SL-12, SL-13).
    /// </summary>
    /// <returns>The file.</returns>
    [HttpGet("StarterStations")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult StarterStations()
    {
        using var stream = typeof(InternetRadioController).Assembly.GetManifestResourceStream(StarterResource);
        if (stream is null)
        {
            return NotFound();
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return File(Encoding.UTF8.GetBytes(reader.ReadToEnd()), MediaTypeNames.Application.Json, "starter-stations.json");
    }

    private static bool TryPlan(ImportRequestDto? request, PluginConfiguration current, out ImportPlan? plan, out StationSaveProblem? problem)
    {
        plan = null;
        problem = null;
        var mode = request?.Mode?.Trim().ToLowerInvariant() ?? "add";
        if (mode is not ("add" or "replace"))
        {
            problem = new StationSaveProblem { Message = "Pick Add to my stations or Replace my stations." };
            return false;
        }

        try
        {
            var file = StationFileReader.Read(request?.Text);
            plan = StationImporter.Plan(file, current, mode == "replace");
            return true;
        }
        catch (ImportException ex)
        {
            problem = new StationSaveProblem { Message = ex.Message };
            return false;
        }
    }

    private static ImportPreviewDto ToPreview(ImportPlan plan, long revision) => new()
    {
        Revision = revision,
        Kind = plan.Kind,
        Name = plan.Name,
        Mode = plan.Replace ? "replace" : "add",
        Added = plan.Added,
        Changed = plan.Changed,
        Unchanged = plan.Unchanged,
        Duplicates = plan.Duplicates,
        NewFolders = plan.NewFolders,
        RemovedFolders = plan.RemovedFolders,
        Removed = plan.Removed,
        ShowAllStationsFolder = plan.ShowAllStationsFolder,
        Skipped = plan.Skipped
    };

    // A station loaded from a file whose check is still queued and whose address didn't change.
    private bool IsCheckingSame(StationConfig station, Dictionary<string, StationConfig> saved) =>
        _checks.IsPending(station.Id?.Trim())
        && saved.TryGetValue(station.Id!.Trim(), out var before)
        && string.Equals(StreamCheck.KeyFor(before), StreamCheck.KeyFor(station), StringComparison.Ordinal);

    // Stations saved without a check for their current address go to the background checks (SL-16).
    private void QueueUnchecked(PluginConfiguration config)
    {
        _checks.Enqueue((config.Stations ?? [])
            .Where(s => s is not null && !string.Equals(s.CheckedFor, StreamCheck.KeyFor(s), StringComparison.Ordinal))
            .Select(s => s.Id));
    }

    // Whether the daily check task is running now, so the page can show its results when it ends.
    private bool IsRefreshing() =>
        _taskManager.ScheduledTasks.Any(t => string.Equals(t.ScheduledTask.Key, RefreshStationsTask.TaskKey, StringComparison.Ordinal)
            && t.State != TaskState.Idle);

    private static StationListDto ToDto(PluginConfiguration config, StationCheckQueue checks, bool refreshing)
    {
        var ids = new HashSet<string>(checks.PendingIds(), StringComparer.OrdinalIgnoreCase);
        return new StationListDto
        {
            Revision = config.Revision,
            Stations = config.Stations ?? [],
            Groups = config.Groups ?? [],
            ShowAllStationsFolder = config.ShowAllStationsFolder,
            HideUnavailableStations = config.HideUnavailableStations,
            ShowNowPlaying = config.ShowNowPlaying,
            Refreshing = refreshing,
            CheckingIds = (config.Stations ?? []).Where(s => s is not null && ids.Contains(s.Id)).Select(s => s.Id).ToList()
        };
    }
}
