using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.InternetRadio.Configuration;
using Jellyfin.Plugin.InternetRadio.Storage;
using Jellyfin.Plugin.InternetRadio.Streams;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.InternetRadio;

/// <summary>
/// The Internet Radio plugin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    // Every change to the station list holds this: settings page saves, file loads and
    // the background stream checks, so none of them overwrites another.
    private static readonly Lock _stationsLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;

        // Test builds 0.1.0.0 to 0.3.0.0 wrote no schema version. Their stations become the
        // starting list; a new install starts with an empty list.
        if (Configuration.SchemaVersion < PluginConfiguration.CurrentSchemaVersion)
        {
            var converted = (Configuration.Stations?.Length ?? 0) > 0
                ? TestBuildMigration.Convert(ConfigurationFilePath, DateTime.UtcNow)
                : new PluginConfiguration { SchemaVersion = PluginConfiguration.CurrentSchemaVersion, Revision = 1 };
            Configuration = converted;
            SaveConfiguration();
        }
    }

    /// <inheritdoc />
    public override string Name => "Internet Radio";

    /// <inheritdoc />
    public override string Description => "Internet radio stations as a Jellyfin channel.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("96564202-29e6-4535-9347-54ca73347e36");

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <summary>
    /// Runs an action under the lock every change to the station list holds: settings page
    /// saves, file loads and the background stream checks, so none of them overwrites another.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns>The action's result.</returns>
    public static T WithStationsLock<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_stationsLock)
        {
            return action();
        }
    }

    /// <summary>
    /// Saves the results of background stream checks (SL-16) onto the saved list. A result
    /// counts only while the station still has the address and user agent it was checked
    /// with. The list's revision stays the same, so a settings page that is open can still
    /// save; a station whose stream values changed gets a new ModifiedUtc, so Jellyfin
    /// rewrites its saved stream.
    /// </summary>
    /// <param name="results">The checks, keyed by station ID.</param>
    /// <returns>How many stations took a result.</returns>
    /// <param name="daily">True for the daily check, which counts failures in a row (RF-4).</param>
    public int SaveCheckResults(IReadOnlyDictionary<string, StreamCheck> results, bool daily = false)
    {
        ArgumentNullException.ThrowIfNull(results);
        lock (_stationsLock)
        {
            var now = DateTime.UtcNow;
            var taken = 0;
            var visible = false;
            var stations = (Configuration.Stations ?? []).Select(s =>
            {
                if (s is null || !results.TryGetValue(s.Id ?? string.Empty, out var check)
                    || !string.Equals(check.For, StreamCheck.KeyFor(s), StringComparison.Ordinal))
                {
                    return s;
                }

                var copy = s.Copy();
                check.ApplyTo(copy);
                if (daily && !check.Ok)
                {
                    copy.FailedChecks = s.FailedChecks + 1;
                }

                if (!StreamCheck.SameValues(s, copy)
                    || !string.Equals(s.CheckProblem ?? string.Empty, copy.CheckProblem, StringComparison.Ordinal)
                    || StationRules.IsUnavailable(s) != StationRules.IsUnavailable(copy))
                {
                    copy.ModifiedUtc = now;
                    visible = true;
                }

                taken++;
                return copy;
            }).ToArray();

            if (taken == 0)
            {
                return 0;
            }

            var next = new PluginConfiguration
            {
                SchemaVersion = Configuration.SchemaVersion,
                Revision = Configuration.Revision,
                Stations = stations!,
                Groups = Configuration.Groups ?? [],
                ShowAllStationsFolder = Configuration.ShowAllStationsFolder,
                HideUnavailableStations = Configuration.HideUnavailableStations,
                ShowNowPlaying = Configuration.ShowNowPlaying
            };

            // A check that found nothing new, such as the play-time check of a station that
            // hasn't changed, only records when it ran; the channel needn't update for it.
            if (visible)
            {
                base.UpdateConfiguration(next);
            }
            else
            {
                Configuration = next;
                SaveConfiguration(next);
            }

            return taken;
        }
    }

    /// <summary>
    /// Saves a new station list. Every save, from the settings page or from Jellyfin's own
    /// plugin configuration endpoint, is tidied the same way and raises ConfigurationChanged,
    /// which makes the channel update (SL-10).
    /// </summary>
    /// <param name="configuration">The new configuration.</param>
    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var incoming = (PluginConfiguration)configuration;
        StationRules.Normalize(incoming, Configuration, DateTime.UtcNow);
        base.UpdateConfiguration(incoming);
    }

    /// <summary>
    /// Saves a new station list from the settings page, with the stream checks made for it.
    /// </summary>
    /// <param name="incoming">The new configuration.</param>
    /// <param name="checks">The stream checks, keyed by the station objects in the list.</param>
    public void SaveStations(PluginConfiguration incoming, IReadOnlyDictionary<StationConfig, StreamCheck> checks)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        StationRules.Normalize(incoming, Configuration, DateTime.UtcNow, checks);
        base.UpdateConfiguration(incoming);
    }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace)
            }
        ];
    }
}
