using Jellyfin.Plugin.SportsHub.Api;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SportsHub;

/// <summary>
/// Registers Sports Hub's services with Jellyfin.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<EspnScheduleService>();
        serviceCollection.AddSingleton<GuideReader>();
        serviceCollection.AddSingleton<SportsSnapshotService>();
        serviceCollection.AddSingleton<StreamResolver>();
        serviceCollection.AddSingleton<ChannelQualityStore>();
        serviceCollection.AddSingleton<StreamActivity>();
        serviceCollection.AddSingleton<StreamOpener>();
        serviceCollection.AddSingleton<GameSources>();
        serviceCollection.AddSingleton<GameItems>();
        serviceCollection.AddHostedService<SourceTester>();
        serviceCollection.AddSingleton<SlateVideo>();
        serviceCollection.AddSingleton<UserChannelAccess>();
        serviceCollection.AddSingleton<TileService>();
        serviceCollection.AddSingleton<StreamTickets>();

        // Checks every request; Jellyfin has no access rule of its own for a plugin channel's items.
        serviceCollection.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<LiveSportsFilter>();
            options.Filters.Add<ViewerStartingFilter>();
        });

        // Runs before Jellyfin's own request pipeline (Jellyfin.Server/Startup.cs).
        serviceCollection.AddSingleton<IStartupFilter, WebClientFilter>();

        // Jellyfin finds plugin channels through DI (Emby.Server.Implementations/Channels/ChannelManager.cs).
        serviceCollection.AddSingleton<MediaBrowser.Controller.Channels.IChannel, LiveSportsChannel>();
    }
}
