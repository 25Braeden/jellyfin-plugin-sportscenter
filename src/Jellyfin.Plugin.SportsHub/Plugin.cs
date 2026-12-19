using System;
using System.Collections.Generic;
using System.Globalization;
using Jellyfin.Plugin.SportsHub.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SportsHub;

/// <summary>
/// Sports Hub plugin entry point.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        if (string.IsNullOrEmpty(Configuration.AccessKey))
        {
            Configuration.AccessKey = PluginConfiguration.NewAccessKey();
            SaveConfiguration();
        }
    }

    /// <summary>
    /// Gets the running plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Sports Hub";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("ff4e0c5e-4e90-4d39-9731-580b3caf880b");

    /// <inheritdoc />
    public override string Description =>
        "Live sports for Jellyfin Live TV. Adds a sports home page to the Jellyfin website with a featured live game and rows for each league, league channels such as NBA 1 and NFL 1 that always play a live game of that league in every Jellyfin app, and a Live Sports library with game cards for Roku, Android TV and other apps. Covers NBA, NFL, college football and college basketball, using the guide you already have and ESPN's public scoreboard. Respects per-user Live TV access.";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = "SportsHub",
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace),
            },
        ];
    }
}
