using MediaBrowser.Common.Plugins;
using Xunit;

namespace Jellyfin.Plugin.SportsHub.Tests;

public class CatalogTests
{
    [Fact]
    public void Config_page_is_embedded_where_the_plugin_looks_for_it()
        => Assert.Contains(
            "Jellyfin.Plugin.SportsHub.Configuration.configPage.html",
            typeof(Plugin).Assembly.GetManifestResourceNames());

    [Fact]
    public void Assembly_has_exactly_one_plugin_class()
        => Assert.Single(typeof(Plugin).Assembly.GetExportedTypes(), t => typeof(IPlugin).IsAssignableFrom(t));
}
