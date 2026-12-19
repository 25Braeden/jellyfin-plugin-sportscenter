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

    [Fact]
    public void Pinned_games_stay_on_their_channel_when_the_plan_is_rebuilt()
    {
        DateTimeOffset T(string s) => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        var first = LeagueChannelPlanner.Plan(
            League.Nba,
            [Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z", airings: 3), Game("2", "2026-12-20T00:00Z", "2026-12-20T02:30Z", airings: 2), Game("3", "2026-12-20T00:00Z", "2026-12-20T02:30Z")],
            3);
        Assert.Equal("3", first[2].Entries.Single().Match.Game.Id);

        // Game 1 ends early and leaves the schedule; without pins, game 2 would move to NBA 1 and game 3 to NBA 2.
        var pins = LeagueChannelPlanner.CurrentAssignments(first, T("2026-12-20T01:00Z"));
        var rebuilt = LeagueChannelPlanner.Plan(
            League.Nba,
            [Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z", GameState.Final, 3), Game("2", "2026-12-20T00:00Z", "2026-12-20T02:30Z", GameState.Live, 2), Game("3", "2026-12-20T00:00Z", "2026-12-20T02:30Z", GameState.Live)],
            3,
            pins);

        Assert.Empty(rebuilt[0].Entries);
        Assert.Equal("2", rebuilt[1].Entries.Single().Match.Game.Id);
        Assert.Equal("3", rebuilt[2].Entries.Single().Match.Game.Id);
    }

    [Fact]
    public void Later_games_fill_channels_around_pinned_ones_and_bad_pins_are_ignored()
    {
        var pins = new System.Collections.Generic.Dictionary<string, int> { ["1"] = 2, ["2"] = 7 };
        var plan = LeagueChannelPlanner.Plan(
            League.Nba,
            [Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z"), Game("2", "2026-12-20T00:00Z", "2026-12-20T02:30Z"), Game("3", "2026-12-20T03:30Z", "2026-12-20T06:00Z")],
            2,
            pins);

        Assert.Equal(["2", "3"], plan[0].Entries.Select(e => e.Match.Game.Id));
        Assert.Equal(["1"], plan[1].Entries.Select(e => e.Match.Game.Id));
    }
}
