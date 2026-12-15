using Jellyfin.Plugin.InternetRadio.Api;
using Jellyfin.Plugin.InternetRadio.Catalogue;
using Jellyfin.Plugin.InternetRadio.Channel;
using Jellyfin.Plugin.InternetRadio.NowPlaying;
using Jellyfin.Plugin.InternetRadio.Streams;
using Jellyfin.Plugin.InternetRadio.Sync;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.InternetRadio;

/// <summary>
/// Registers the plugin's services with the server.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IChannel, InternetRadioChannel>();
        serviceCollection.AddSingleton<ChannelSyncService>();
        serviceCollection.AddSingleton<StreamProbe>();
        serviceCollection.AddSingleton<CatalogueClient>();
        serviceCollection.AddSingleton<StationCheckQueue>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<StationCheckQueue>());
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<ChannelSyncService>());

        // Station items play over plain HTTP, never HLS: see StationStreamFilter.
        serviceCollection.Configure<MvcOptions>(options => options.Filters.Add<StationStreamFilter>());

        // Play after Pause on a DLNA speaker starts a station again: see CastResumeFilter.
        serviceCollection.Configure<MvcOptions>(options => options.Filters.Add<CastResumeFilter>());

        // The Roku app's channel list and Android TV playback: see ClientCompatFilter.
        serviceCollection.Configure<MvcOptions>(options => options.Filters.Add<ClientCompatFilter>());

        // Now playing (D24): the song in the web and Android players, also while they control
        // a DLNA speaker. See WebScriptFilter and SessionSongUpdater.
        serviceCollection.AddSingleton<IcyReader>();
        serviceCollection.AddSingleton<RadioFranceReader>();
        serviceCollection.AddSingleton<SomaFmReader>();
        serviceCollection.AddSingleton<SongReader>();
        serviceCollection.AddSingleton<SongTracker>();
        serviceCollection.AddSingleton<StationResolver>();
        serviceCollection.AddSingleton<SessionSongUpdater>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<SessionSongUpdater>());
        serviceCollection.AddTransient<IStartupFilter, WebScriptFilter>();
    }
}
