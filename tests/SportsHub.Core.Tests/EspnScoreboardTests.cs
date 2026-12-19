using System.Linq;
using SportsHub.Core;
using Xunit;

namespace SportsHub.Core.Tests;

public class EspnScoreboardTests
{
    [Fact]
    public void Parse_reads_teams_venue_broadcasts_and_status()
    {
        var games = Samples.Games(League.Nfl, "espn-nfl-20261219.json");
        Assert.Equal(2, games.Count);
        var g = games[0];
        Assert.Equal("401873125", g.Id);
        Assert.Equal(League.Nfl, g.League);
        Assert.Equal("Seahawks", g.Away.Nickname);
        Assert.Equal("Philadelphia Eagles", g.Home.DisplayName);
        Assert.Equal("Lincoln Financial Field", g.Venue);
        Assert.Equal(["Fox"], g.Broadcasts);
        Assert.Equal(GameState.Scheduled, g.State);
        Assert.Equal(22, g.Start.UtcDateTime.Hour);
        Assert.Null(g.Home.Rank); // 99 means unranked
    }

    [Fact]
    public void Parse_keeps_college_rankings_and_notes()
    {
        var g = Samples.Games(League.CollegeFootball, "espn-cfb-20261219.json").First();
        Assert.Equal(6, g.Home.Rank);
        Assert.Equal(11, g.Away.Rank);
        Assert.Equal("College Football Playoff First Round Game", g.Note);
    }

    [Fact]
    public void Parse_tolerates_missing_events()
        => Assert.Empty(EspnScoreboard.Parse("{}", League.Nba));
}
