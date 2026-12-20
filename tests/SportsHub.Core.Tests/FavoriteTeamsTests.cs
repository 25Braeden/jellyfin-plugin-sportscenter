using SportsHub.Core;
using Xunit;

namespace SportsHub.Core.Tests;

public class FavoriteTeamsTests
{
    private static readonly TeamInfo _ravens = new() { Location = "Baltimore", Nickname = "Ravens", ShortName = "Ravens", DisplayName = "Baltimore Ravens", Abbreviation = "BAL" };

    [Theory]
    [InlineData("Ravens", true)]
    [InlineData(" ravens ", true)]
    [InlineData("Steelers, Baltimore Ravens", true)]
    [InlineData("BAL", true)]
    [InlineData("Baltimore", false)]
    [InlineData("Browns", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Matches_names_nicknames_and_abbreviations_but_not_a_city_alone(string? setting, bool expected)
        => Assert.Equal(expected, new FavoriteTeams(setting).Is(_ravens));

    [Fact]
    public void Finds_a_favorite_on_either_side()
    {
        var game = new ScheduledGame { Id = "1", League = League.Nfl, Start = System.DateTimeOffset.UnixEpoch, Away = _ravens, Home = new TeamInfo { Nickname = "Steelers", DisplayName = "Pittsburgh Steelers" } };
        Assert.True(new FavoriteTeams("Ravens").Includes(game));
        Assert.True(new FavoriteTeams("Steelers").Includes(game));
        Assert.False(new FavoriteTeams("Browns").Includes(game));
    }
}
