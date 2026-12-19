using System;
using System.Linq;
using SportsHub.Core;
using Xunit;
using static SportsHub.Core.Tests.Samples;

namespace SportsHub.Core.Tests;

public class LeagueChannelPlannerTests
{
    private static MatchedGame Game(string id, string start, string end, GameState state = GameState.Scheduled, int airings = 1)
    {
        var s = DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture);
        var g = new ScheduledGame
        {
            Id = id,
            League = League.Nba,
            Start = s,
            Away = new TeamInfo { ShortName = "A" + id },
            Home = new TeamInfo { ShortName = "H" + id },
            State = state,
        };
        var programs = Enumerable.Range(0, airings).Select(i => Program("ch" + id + "-" + i, start, end, "Live: NBA Basketball", string.Empty, Nba)).ToList();
        return new MatchedGame(g, programs);
    }

    [Fact]
    public void Fills_the_lowest_free_channel_and_drops_games_with_no_room()
    {
        var games = new[]
        {
            Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z"),
            Game("2", "2026-12-20T00:00Z", "2026-12-20T02:30Z"),
            Game("3", "2026-12-20T00:30Z", "2026-12-20T03:00Z"),
            Game("4", "2026-12-20T03:30Z", "2026-12-20T06:00Z"),
        };

        var plan = LeagueChannelPlanner.Plan(League.Nba, games, 2);

        Assert.Equal(["1", "4"], plan[0].Entries.Select(e => e.Match.Game.Id));
        Assert.Equal(["2"], plan[1].Entries.Select(e => e.Match.Game.Id));
        Assert.Equal("NBA 1", plan[0].Name);
        Assert.Equal("sportshub.nba.2", plan[1].Id);
    }

    [Fact]
    public void Keeps_a_channel_busy_for_overtime_before_reusing_it()
    {
        var games = new[]
        {
            Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z"),
            Game("2", "2026-12-20T02:45Z", "2026-12-20T05:00Z"),
        };

        var plan = LeagueChannelPlanner.Plan(League.Nba, games, 2);

        Assert.Single(plan[0].Entries);
        Assert.Single(plan[1].Entries);
    }

    [Fact]
    public void At_switches_shortly_before_the_next_game_and_holds_through_overtime()
    {
        var channel = LeagueChannelPlanner.Plan(
            League.Nba,
            [Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z"), Game("2", "2026-12-20T04:00Z", "2026-12-20T06:30Z")],
            1)[0];

        DateTimeOffset T(string s) => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("1", channel.At(T("2026-12-19T20:00Z"))!.Match.Game.Id); // before anything: next game
        Assert.Equal("1", channel.At(T("2026-12-20T01:00Z"))!.Match.Game.Id);
        Assert.Equal("1", channel.At(T("2026-12-20T03:00Z"))!.Match.Game.Id); // overtime
        Assert.Equal("2", channel.At(T("2026-12-20T03:45Z"))!.Match.Game.Id); // after the overrun: next game
        Assert.Equal("2", channel.At(T("2026-12-20T07:00Z"))!.Match.Game.Id);
        Assert.Null(channel.At(T("2026-12-20T08:00Z")));
    }

    [Fact]
    public void Skips_finished_games_so_live_ones_get_the_channel()
    {
        var games = new[]
        {
            Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z", GameState.Final),
            Game("2", "2026-12-20T01:00Z", "2026-12-20T03:30Z", GameState.Live),
        };

        Assert.Equal(["2"], LeagueChannelPlanner.Plan(League.Nba, games, 1)[0].Entries.Select(e => e.Match.Game.Id));
    }

    [Fact]
    public void Places_the_game_on_more_channels_first_when_starts_tie()
    {
        var games = new[]
        {
            Game("small", "2026-12-20T00:00Z", "2026-12-20T02:30Z", airings: 1),
            Game("big", "2026-12-20T00:00Z", "2026-12-20T02:30Z", airings: 5),
        };

        Assert.Equal(["big"], LeagueChannelPlanner.Plan(League.Nba, games, 1)[0].Entries.Select(e => e.Match.Game.Id));
    }
}
