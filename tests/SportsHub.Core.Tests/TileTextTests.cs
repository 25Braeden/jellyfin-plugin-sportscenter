using System;
using Xunit;

namespace SportsHub.Core.Tests;

public class TileTextTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 19, 23, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo _eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Fact]
    public void A_live_game_shows_its_clock_and_score()
    {
        var text = TileText.For(Game(GameState.Live, _now.AddHours(-1)), _eastern, _now);
        Assert.Equal(new TileText("#12 Boise St", "#5 Texas", true, "5:16 - 3rd", "6", "27", "CFB"), text);
    }

    [Fact]
    public void A_game_today_shows_its_start_in_the_configured_zone_and_no_score()
    {
        var text = TileText.For(Game(GameState.Scheduled, _now.AddHours(2)), _eastern, _now);
        Assert.Equal("8:00 PM", text.Status);
        Assert.Null(text.HomeScore);
    }

    [Fact]
    public void A_game_on_another_day_there_shows_the_weekday()
        => Assert.Equal("Sun 12:30 AM", TileText.For(Game(GameState.Scheduled, _now.AddHours(6.5)), _eastern, _now).Status);

    [Theory]
    [InlineData(10, 36)]
    [InlineData(20, 30)]
    [InlineData(100, 20)]
    public void Text_shrinks_to_fit_but_not_below_the_smallest_size(int letters, int expected)
        => Assert.Equal(expected, TileText.FitSize(size => letters * size * 0.5f, 300, 36, 20));

    internal static ScheduledGame Game(GameState state, DateTimeOffset start) => new()
    {
        Id = "401",
        League = League.CollegeFootball,
        Start = start,
        State = state,
        StatusDetail = "5:16 - 3rd",
        Away = new TeamInfo { ShortName = "Boise St", Abbreviation = "BSU", Rank = 12, Score = "6", Color = "0033a0" },
        Home = new TeamInfo { ShortName = "Texas", Abbreviation = "TEX", Rank = 5, Score = "27", Color = "bf5700" },
    };
}
