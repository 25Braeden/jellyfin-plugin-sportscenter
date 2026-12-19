using SportsHub.Core;
using Xunit;

namespace SportsHub.Core.Tests;

public class LeagueCategoriesTests
{
    [Theory]
    [InlineData("NBA", League.Nba)]
    [InlineData("nfl", League.Nfl)]
    [InlineData("College Football", League.CollegeFootball)]
    [InlineData(" College Basketball ", League.CollegeBasketball)]
    public void Find_returns_the_league_after_generic_categories(string category, League expected)
        => Assert.Equal(expected, LeagueCategories.Find(["Sports", category]));

    [Fact]
    public void Find_returns_null_without_a_league()
    {
        Assert.Null(LeagueCategories.Find(["Sports", "Hockey"]));
        Assert.Null(LeagueCategories.Find([]));
    }
}
