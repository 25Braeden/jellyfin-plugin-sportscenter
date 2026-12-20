using System.Linq;
using SportsHub.Core;
using Xunit;

namespace SportsHub.Core.Tests;

public class GameKeyTests
{
    [Fact]
    public void Reads_back_what_it_wrote()
    {
        var key = new GameKey("nba", "401", "live", "abc");
        Assert.Equal("game|nba|401|live|abc", key.ToString());
        Assert.Equal(key, GameKey.Parse(key.ToString()));
    }

    [Theory]
    [InlineData("game|nba|401|live")]
    [InlineData("game|nba|401|live|")]
    [InlineData("game|nba|401|live|abc|more")]
    public void Items_without_one_access_group_have_none(string id) => Assert.Null(GameKey.Parse(id)!.Group);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("folder|live")]
    [InlineData("game|nba")]
    public void Other_items_are_not_games(string? id) => Assert.Null(GameKey.Parse(id));

    [Fact]
    public void Names_only_its_own_game()
    {
        var games = Samples.Games(League.Nba, "espn-nba-20261219.json");
        var airing = Samples.Program("a", "2026-12-19T20:00:00Z", "2026-12-19T23:00:00Z", "NBA", string.Empty);
        var first = new MatchedGame(games[0], [airing]);
        Assert.True(new GameKey("nba", games[0].Id, "live", "g").Names(first));
        Assert.False(new GameKey("nfl", games[0].Id, "live", "g").Names(first));
        Assert.False(new GameKey("nba", games[0].Id + "0", "live", "g").Names(first));
    }
}
