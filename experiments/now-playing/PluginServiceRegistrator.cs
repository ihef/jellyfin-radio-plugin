using Microsoft.AspNetCore.Hosting;
using Jellyfin.Plugin.InternetRadioNowPlaying.Songs;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.InternetRadioNowPlaying;

/// <summary>
/// Registers the test plugin's services.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IcyReader>();
        serviceCollection.AddSingleton<RadioFranceReader>();
        serviceCollection.AddSingleton<SomaFmReader>();
        serviceCollection.AddSingleton<SongReader>();
        serviceCollection.AddSingleton<SongTracker>();
        serviceCollection.AddSingleton<StationResolver>();
        serviceCollection.AddSingleton<SessionSongUpdater>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<SessionSongUpdater>());
        serviceCollection.AddTransient<IStartupFilter, WebScriptFilter>();
    }
}
