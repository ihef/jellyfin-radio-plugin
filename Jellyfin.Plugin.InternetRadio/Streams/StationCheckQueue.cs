using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.InternetRadio.Streams;

/// <summary>
/// Checks station streams in the background, six at a time, and saves what each check finds
/// (SL-16, D17). A file load hands it the stations it added or changed, so the load doesn't
/// wait minutes for the checks; at start-up it picks up stations that were never checked.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "It is a queue; the name the specs use.")]
public sealed class StationCheckQueue : BackgroundService
{
    /// <summary>
    /// How many station streams are open at once.
    /// </summary>
    public const int MaxChecksAtOnce = 6;

    // Results are saved in batches, so a load of many stations doesn't write the
    // configuration once per station.
    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(2);

    private readonly StreamProbe _probe;
    private readonly ILogger<StationCheckQueue> _logger;
    private readonly ConcurrentQueue<string> _queue = new();
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _signal = new(0);

    /// <summary>
    /// Initializes a new instance of the <see cref="StationCheckQueue"/> class.
    /// </summary>
    /// <param name="probe">The stream checker.</param>
    /// <param name="logger">The logger.</param>
    public StationCheckQueue(StreamProbe probe, ILogger<StationCheckQueue> logger)
    {
        _probe = probe;
        _logger = logger;
    }

    /// <summary>
    /// Gets the IDs of the stations waiting for or in a check.
    /// </summary>
    /// <returns>The station IDs.</returns>
    public IReadOnlyCollection<string> PendingIds() => _pending.Keys.ToList();

    /// <summary>
    /// Gets a value indicating whether a station is waiting for or in a check.
    /// </summary>
    /// <param name="stationId">The station ID.</param>
    /// <returns>True if it is.</returns>
    public bool IsPending(string? stationId) => !string.IsNullOrEmpty(stationId) && _pending.ContainsKey(stationId);

    /// <summary>
    /// Queues stations for a check. A station already queued isn't queued twice.
    /// </summary>
    /// <param name="stationIds">The station IDs.</param>
    public void Enqueue(IEnumerable<string> stationIds)
    {
        ArgumentNullException.ThrowIfNull(stationIds);
        var added = 0;
        foreach (var id in stationIds)
        {
            if (!string.IsNullOrEmpty(id) && _pending.TryAdd(id, 0))
            {
                _queue.Enqueue(id);
                added++;
            }
        }

        if (added > 0)
        {
            _signal.Release();
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _signal.Dispose();
        base.Dispose();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Stations a load added just before the server stopped were never checked.
        var config = Plugin.Instance?.Configuration;
        if (config is not null)
        {
            Enqueue((config.Stations ?? [])
                .Where(s => s is not null && !string.Equals(s.CheckedFor, StreamCheck.KeyFor(s), StringComparison.Ordinal))
                .Select(s => s.Id));
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await _signal.WaitAsync(stoppingToken).ConfigureAwait(false);
                await RunAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Server is stopping.
        }
    }

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        var results = new ConcurrentDictionary<string, StreamCheck>(StringComparer.OrdinalIgnoreCase);
        var running = new List<Task>();
        using var gate = new SemaphoreSlim(MaxChecksAtOnce);
        var lastSave = DateTime.UtcNow;
        var checkedCount = 0;

        while (true)
        {
            if (_queue.TryDequeue(out var id))
            {
                await gate.WaitAsync(stoppingToken).ConfigureAwait(false);
                running.Add(CheckOneAsync(id, gate, results, stoppingToken));
            }
            else
            {
                running.RemoveAll(t => t.IsCompleted);
                if (running.Count == 0)
                {
                    break;
                }

                await Task.WhenAny(Task.WhenAny(running), Task.Delay(SaveEvery, stoppingToken)).ConfigureAwait(false);
            }

            if (DateTime.UtcNow - lastSave >= SaveEvery)
            {
                checkedCount += Save(results);
                lastSave = DateTime.UtcNow;
            }
        }

        checkedCount += Save(results);
        _logger.LogInformation("Internet Radio: background stream checks done; {Count} stations checked", checkedCount);
    }

    private async Task CheckOneAsync(string id, SemaphoreSlim gate, ConcurrentDictionary<string, StreamCheck> results, CancellationToken stoppingToken)
    {
        try
        {
            var station = (Plugin.Instance?.Configuration.Stations ?? []).FirstOrDefault(s => s is not null && string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            if (station is not null)
            {
                results[id] = await _probe.CheckAsync(station.Copy(), stoppingToken).ConfigureAwait(false);
            }
            else
            {
                _pending.TryRemove(id, out _);
            }
        }
#pragma warning disable CA1031 // One station's check must never stop the others.
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            _logger.LogWarning(ex, "Internet Radio: background stream check failed");
            _pending.TryRemove(id, out _);
        }
        finally
        {
            gate.Release();
        }
    }

    private int Save(ConcurrentDictionary<string, StreamCheck> results)
    {
        if (results.IsEmpty)
        {
            return 0;
        }

        var batch = new Dictionary<string, StreamCheck>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in results.Keys.ToList())
        {
            if (results.TryRemove(key, out var check))
            {
                batch[key] = check;
            }
        }

        try
        {
            Plugin.Instance?.SaveCheckResults(batch);
        }
        finally
        {
            // The page shows Checking until the result is saved.
            foreach (var id in batch.Keys)
            {
                _pending.TryRemove(id, out _);
            }
        }

        return batch.Count;
    }
}
