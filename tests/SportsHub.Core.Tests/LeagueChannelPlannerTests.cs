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
    public void Gives_a_favorite_team_the_first_channel_even_when_another_game_is_bigger()
    {
        var games = new[]
        {
            Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z", airings: 9),
            Game("2", "2026-12-20T00:00Z", "2026-12-20T02:30Z", airings: 2),
        };

        var plan = LeagueChannelPlanner.Plan(League.Nba, games, 2, favorites: new FavoriteTeams("x, H2"));

        Assert.Equal(["2"], plan[0].Entries.Select(e => e.Match.Game.Id));
        Assert.Equal(["1"], plan[1].Entries.Select(e => e.Match.Game.Id));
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

    private static DateTimeOffset At(string s) => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void A_short_listing_does_not_end_a_game_early()
    {
        var plan = LeagueChannelPlanner.Plan(League.Nba, [Game("1", "2026-12-20T00:00Z", "2026-12-20T00:10Z"), Game("2", "2026-12-20T02:00Z", "2026-12-20T04:30Z")], 2);
        Assert.Equal(At("2026-12-20T02:30Z"), plan[0].Entries.Single().End);
        Assert.Equal("1", plan[0].At(At("2026-12-20T02:00Z"))!.Match.Game.Id);
        Assert.Equal("2", plan[1].Entries.Single().Match.Game.Id);
    }

    [Theory]
    [InlineData(2, "2026-12-20T03:15Z")] // both listings name the game: the longer one decides
    [InlineData(1, "2026-12-20T02:30Z")] // the longer one is generic: the usual length
    public void The_longest_listing_that_names_the_game_sets_the_end(int confirmed, string end)
    {
        var game = Game("1", "2026-12-20T00:00Z", "2026-12-20T00:10Z");
        var match = game with
        {
            Airings = [game.Primary, Program("long", "2026-12-20T00:00Z", "2026-12-20T03:15Z", "Live: NBA Basketball", string.Empty, Nba)],
            ConfirmedCount = confirmed,
        };
        Assert.Equal(At(end), LeagueChannelPlanner.Plan(League.Nba, [match], 1)[0].Entries.Single().End);
    }

    [Fact]
    public void An_all_day_listing_does_not_hold_the_channel_all_day()
    {
        var game = Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z");
        var match = game with
        {
            Airings = [game.Primary, Program("block", "2026-12-20T00:00Z", "2026-12-20T12:00Z", "Live: NBA Basketball", string.Empty, Nba)],
            ConfirmedCount = 2,
        };
        Assert.Equal(At("2026-12-20T04:30Z"), LeagueChannelPlanner.Plan(League.Nba, [match], 1)[0].Entries.Single().End);
    }

    [Fact]
    public void A_live_game_that_runs_long_keeps_its_channel_until_it_is_final()
    {
        MatchedGame[] Games(GameState state) => [Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z", state), Game("2", "2026-12-20T04:00Z", "2026-12-20T06:30Z")];
        var now = At("2026-12-20T03:55Z");
        var pins = new System.Collections.Generic.Dictionary<string, int> { ["1"] = 1 };

        Assert.Equal("1", LeagueChannelPlanner.Plan(League.Nba, Games(GameState.Live), 1, pins, now)[0].At(now)!.Match.Game.Id);
        var two = LeagueChannelPlanner.Plan(League.Nba, Games(GameState.Live), 2, pins, now);
        Assert.Equal(["1", "2"], two.Select(c => c.At(now)!.Match.Game.Id));
        Assert.Equal("2", LeagueChannelPlanner.Plan(League.Nba, Games(GameState.Final), 1, pins, now)[0].At(now)!.Match.Game.Id);

        // A status stuck on "live" lets go in the end.
        var later = At("2026-12-20T09:00Z");
        Assert.Null(LeagueChannelPlanner.Plan(League.Nba, [Game("1", "2026-12-20T00:00Z", "2026-12-20T02:30Z", GameState.Live)], 1, pins, later)[0].At(later));
    }
}
