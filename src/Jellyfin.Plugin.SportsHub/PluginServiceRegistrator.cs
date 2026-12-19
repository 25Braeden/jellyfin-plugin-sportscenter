using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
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
        serviceCollection.AddSingleton<SlateVideo>();
        serviceCollection.AddSingleton<UserChannelAccess>();

        // Jellyfin finds plugin channels through DI (Emby.Server.Implementations/Channels/ChannelManager.cs).
        serviceCollection.AddSingleton<MediaBrowser.Controller.Channels.IChannel, LiveSportsChannel>();
    }
}
