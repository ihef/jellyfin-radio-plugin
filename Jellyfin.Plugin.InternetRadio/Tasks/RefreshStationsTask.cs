using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Storage;
using Jellyfin.Plugin.InternetRadio.Streams;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.Tasks;

/// <summary>
/// The daily check of every enabled station (RF-1 to RF-6). It runs the same stream check
/// as a save, four stations at a time, and saves the results: a good check keeps the
/// station's stream values up to date and makes it available again, and three failed daily
/// checks in a row mark it unavailable. Shown in Scheduled Tasks, where it can be run by hand.
/// </summary>
public class RefreshStationsTask : IScheduledTask
{
    /// <summary>
    /// How many station streams the task opens at once (RF-6).
    /// </summary>
    public const int MaxChecksAtOnce = 4;

    /// <summary>
    /// The task's key, which the refresh endpoint uses to start it.
    /// </summary>
    public const string TaskKey = "InternetRadioRefreshStations";

    private readonly StreamProbe _probe;
    private readonly ILogger<RefreshStationsTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshStationsTask"/> class.
    /// </summary>
    /// <param name="probe">The stream checker.</param>
    /// <param name="logger">The logger.</param>
    public RefreshStationsTask(StreamProbe probe, ILogger<RefreshStationsTask> logger)
    {
        _probe = probe;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Refresh internet radio stations";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Checks every enabled internet radio station's stream, keeps its format and bitrate up to date, and marks a station unavailable after three failed checks in a row.";

    /// <inheritdoc />
    public string Category => "Internet Radio";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.DailyTrigger,
                TimeOfDayTicks = TimeSpan.FromHours(4).Ticks
            }
        ];
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return;
        }

        var stations = (plugin.Configuration.Stations ?? [])
            .Where(s => s is not null && s.Enabled && !string.IsNullOrEmpty(s.Id))
            .Select(s => s.Copy())
            .ToList();
        if (stations.Count == 0)
        {
            progress.Report(100);
            return;
        }

        var results = new ConcurrentDictionary<string, StreamCheck>(StringComparer.OrdinalIgnoreCase);
        var done = 0;
        using var gate = new SemaphoreSlim(MaxChecksAtOnce);
        try
        {
            await Task.WhenAll(stations.Select(async station =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    results[station.Id] = await _probe.CheckAsync(station, cancellationToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // One station's check must never stop the others.
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
                {
                    _logger.LogWarning(ex, "Internet Radio: daily check of {Station} failed", station.Name);
                }
                finally
                {
                    gate.Release();
                    progress.Report(Interlocked.Increment(ref done) * 100.0 / stations.Count);
                }
            })).ConfigureAwait(false);
        }
        finally
        {
            // A cancelled run still keeps the checks that finished.
            if (!results.IsEmpty)
            {
                plugin.SaveCheckResults(results, daily: true);
            }
        }

        var failed = results.Values.Count(r => !r.Ok);
        var unavailable = (plugin.Configuration.Stations ?? []).Count(s => s is not null && s.Enabled && StationRules.IsUnavailable(s));
        _logger.LogInformation(
            "Internet Radio: daily check done; {Checked} stations checked, {Failed} failed, {Unavailable} unavailable",
            results.Count,
            failed,
            unavailable);
    }
}
