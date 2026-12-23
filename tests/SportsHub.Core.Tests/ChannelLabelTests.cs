using System;
using Xunit;

namespace SportsHub.Core.Tests;

public class ChannelLabelTests
{
    [Theory]
    [InlineData("NBA TEAMS: NBA TV FHD", "NBA TV")]
    [InlineData("NBA TEAMS: PORTLAND TRAIL BLAZERS", "Portland Trail Blazers channel")]
    [InlineData("NBA TEAMS: PHILADELPHIA 76ERS", "Philadelphia 76ers channel")]
    [InlineData("NFL: Seattle Seahawks", "Seattle Seahawks channel")]
    [InlineData("COLLEGE BASKETBALL TEAMS: LSU TIGERS", "LSU Tigers channel")]
    [InlineData("COLLEGE FOOTBALL TEAMS: MIAMI (OH) REDHAWKS", "Miami (OH) Redhawks channel")]
    [InlineData("NBA TEAMS: LOS ANGELES LAKERS", "Los Angeles Lakers channel")]
    [InlineData("Sports USA: ACCNX", "ACCNX")]
    [InlineData("ES: ESPN2 Deportes", "ESPN2 Deportes")]
    [InlineData("SD | RAPID CITY | KEVN", "KEVN")]
    [InlineData("OH WSYX-D3ⓧ", "WSYX")]
    [InlineData("Basic USA: TNT (Catch-up)", "TNT (Catch-up)")]
    [InlineData("US SportsNet New York (SNY) (F)", "SportsNet New York (SNY)")]
    [InlineData("NFL Network 3", "NFL Network 3")]
    [InlineData("NFL 1", "NFL 1")]
    [InlineData("USA Locals: WA | Tacoma | CW KSTW", "CW KSTW")]
    [InlineData("USA Locals: US: ABC Cleveland Ohio WEWS TV", "ABC WEWS")]
    [InlineData("CBS | WEST PALM BEACH FL WPEC 12", "CBS WPEC")]
    [InlineData("NY | Albany | CBS 6 (WRGB)", "CBS WRGB")]
    [InlineData("US FOX 54 (WZDX) Huntsville (F)", "FOX WZDX")]
    [InlineData("USA Locals: US abc2 (KTWO) Casper/Riverton (V)", "ABC KTWO")]
    [InlineData("WI WMSNⓧ", "WMSN")]
    [InlineData("Sports USA: ESPN (Catch-up)", "ESPN (Catch-up)")]
    [InlineData("CA HD: NBA TV", "NBA TV")]
    [InlineData("CA CTV Vancouver HD (B)", "CTV Vancouver")]
    [InlineData("USA NETWORK", "USA Network")]
    [InlineData("ESPN2", "ESPN2")]
    [InlineData("HD", "HD")]
    [InlineData("NBA TEAMS:", "NBA TEAMS:")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Provider_names_become_readable(string? name, string expected) => Assert.Equal(expected, ChannelLabel.For(name));

    [Theory]
    [InlineData("NBA TEAMS: WASHINGTON WIZARDS", "Wizards channel")]
    [InlineData("NBA TEAMS: NBA TV FHD", "NBA TV")]
    public void A_team_channel_uses_the_teams_short_name(string name, string expected)
        => Assert.Equal(expected, ChannelLabel.For(name, new ScheduledGame
        {
            Id = "1",
            League = League.Nba,
            Start = DateTimeOffset.UnixEpoch,
            Home = new TeamInfo { DisplayName = "Washington Wizards", ShortName = "Wizards" },
            Away = new TeamInfo { DisplayName = "Toronto Raptors", ShortName = "Raptors" },
        }));

    [Fact]
    public void Channels_that_would_read_the_same_keep_the_providers_names()
        => Assert.Equal(
            ["US: ESPN HD", "CA: ESPN", "NBA TV"],
            ChannelLabel.ForList(["US: ESPN HD", "CA: ESPN", "NBA TEAMS: NBA TV FHD"]));
}
