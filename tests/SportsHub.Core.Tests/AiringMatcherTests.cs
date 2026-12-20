using System.Linq;
using SportsHub.Core;
using Xunit;
using static SportsHub.Core.Tests.Samples;

namespace SportsHub.Core.Tests;

public class AiringMatcherTests
{
    private static readonly ChannelRanker _ranker = new();

    private static string? MatchOne(GuideProgram p)
        => AiringMatcher.Match(AllGames(), [p], _ranker.Score).SingleOrDefault()?.Game.Id;

    [Fact]
    public void Matches_generic_listing_by_description()
        => Assert.Equal("401873125", MatchOne(Program("CA: CTV Montreal", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "The Eagles host the Seahawks in Week 15 NFL action at Lincoln Financial Field.", Nfl)));

    [Fact]
    public void Matches_a_listing_without_league_category_when_its_text_names_the_game()
        => Assert.Equal("401873125", MatchOne(Program("USA Locals: PA | Philadelphia | FOX WTXF", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "NFL Football", "The Eagles host the Seahawks in Week 15 NFL action at Lincoln Financial Field.", "Sports") with { LeagueFromTitle = true }));

    [Fact]
    public void Ignores_a_generic_listing_without_league_category()
        => Assert.Null(MatchOne(Program("USA Locals: PA | Philadelphia | FOX WTXF", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "NFL Football", "Week 15 NFL action.", "Sports") with { LeagueFromTitle = true }));

    [Theory]
    [InlineData("NFL Football", League.Nfl)]
    [InlineData("Live: NBA Basketball", League.Nba)]
    [InlineData("College Football", League.CollegeFootball)]
    [InlineData("NCAA Basketball", League.CollegeBasketball)]
    [InlineData("WNBA Basketball", null)]
    [InlineData("NFL Live", League.Nfl)]
    [InlineData("Premier League Football", null)]
    public void Reads_the_league_from_a_title(string title, League? expected)
        => Assert.Equal(expected, LeagueCategories.FromTitle(title));

    [Fact]
    public void Matches_team_channel_title()
        => Assert.Equal("401873125", MatchOne(Program("NFL: Philadelphia Eagles", "2026-12-19T22:00Z", "2026-12-20T01:15Z", "NFL: Philadelphia Eagles vs Seattle Seahawks", "National Football League. Seattle Seahawks at Philadelphia Eagles.", Nfl)));

    [Fact]
    public void Matches_college_game_by_venue_only()
        => Assert.Equal("401874296", MatchOne(Program("Sports USA: ESPN", "2026-12-19T17:10Z", "2026-12-19T20:40Z", "Live: College Football", "From Neyland Stadium in Knoxville, Tenn.", Cfb)));

    [Fact]
    public void Matches_a_venue_the_guide_spells_differently_and_ranks_it_above_a_short_generic_listing()
    {
        var programs = new[]
        {
            Program("News USA: ESPN News", "2026-12-19T20:40Z", "2026-12-19T20:50Z", "Live: College Football", "All the action from college football.", Cfb),
            Program("USA Locals: ABC", "2026-12-19T20:30Z", "2026-12-20T00:00Z", "Live: College Football", "From Darrell K. Royal - Texas Memorial Stadium in Austin, Texas.", Cfb),
        };
        var match = Assert.Single(AiringMatcher.Match(AllGames(), programs, (_, p) => p.ChannelName.Contains("ESPN", System.StringComparison.Ordinal) ? 10 : 0));
        Assert.Equal("Boise St at Texas", match.Game.Title);
        Assert.Equal("USA Locals: ABC", match.Primary.ChannelName);
        Assert.Equal(1, match.ConfirmedCount);
    }

    [Theory]
    [InlineData("DKR-Texas Memorial Stadium", "From Darrell K. Royal - Texas Memorial Stadium in Austin, Texas.", 2)]
    [InlineData("Neyland Stadium", "From Neyland Stadium in Knoxville, Tenn.", 3)]
    [InlineData("Thompson-Boling Arena at Food City Center", "From Food City Center in Knoxville, Tenn.", 2)]
    [InlineData("Dana J. Dykhouse Stadium", "From Dykhouse Stadium in Brookings, S.D.", 2)]
    [InlineData("DKR-Texas Memorial Stadium", "From Memorial Stadium in Champaign, Ill.", 0)]
    [InlineData("DKR-Texas Memorial Stadium", "From Dana J. Dykhouse Stadium in Brookings, S.D.", 0)]
    [InlineData("First National Bank Arena", "From U.S. Bank Arena in Cincinnati.", 0)]
    [InlineData("Cameron Indoor Stadium", "From an indoor stadium.", 0)]
    [InlineData("Lincoln Financial Field", "From Edward Jones Financial Field.", 0)]
    [InlineData("Memorial Stadium (Champaign)", "Stadium, arena, center.", 0)]
    [InlineData(null, "From Neyland Stadium.", 0)]
    public void Scores_venue_names(string? venue, string text, int expected)
        => Assert.Equal(expected, VenueMatcher.Score(GuideText.Normalize(text), venue));

    [Fact]
    public void Picks_the_right_game_when_two_start_together()
        => Assert.Equal("401909540", MatchOne(Program("FOX 25 Boston", "2026-12-19T17:00Z", "2026-12-19T19:00Z", "Live: College Basketball", "From TD Garden in Boston, Mass.", Cbb)));

    [Fact]
    public void Skips_generic_listing_when_two_games_start_together()
        => Assert.Null(MatchOne(Program("Some Channel", "2026-12-19T17:00Z", "2026-12-19T19:00Z", "Live: College Basketball", string.Empty, Cbb)));

    [Fact]
    public void Matches_generic_listing_when_only_one_game_fits()
        => Assert.Equal("401873126", MatchOne(Program("CBS", "2026-12-20T01:15Z", "2026-12-20T04:30Z", "NFL Football", "Football action.", Nfl)));

    [Fact]
    public void Skips_generic_listing_whose_description_names_another_game()
        => Assert.Null(MatchOne(Program("CA HD: NFL NETWORK", "2026-12-20T01:15Z", "2026-12-20T04:30Z", "NFL Football", "The Seattle Seahawks visit the Philadelphia Eagles.", Nfl)));

    [Fact]
    public void Ranks_generic_listings_below_ones_that_name_the_game()
    {
        var generic = Program("CBS HD", "2026-12-20T01:15Z", "2026-12-20T04:30Z", "NFL Football", "Football action.", Nfl);
        var named = Program("Local 12", "2026-12-20T01:15Z", "2026-12-20T04:30Z", "NFL Football", "Chicago Bears at Buffalo Bills.", Nfl);
        var match = AiringMatcher.Match(AllGames(), [generic, named], (_, p) => p.ChannelName.StartsWith("CBS", System.StringComparison.Ordinal) ? 10 : 0).Single();
        Assert.Equal(["Local 12", "CBS HD"], match.Airings.Select(a => a.ChannelName));
    }

    [Theory]
    [InlineData("Seattle Seahawks vs. Philadelphia Eagles NFL Football In-Game Live Gameday")]
    [InlineData("Live: NFL Pregame Show")]
    [InlineData("Inside College Basketball")]
    public void Skips_studio_and_betting_shows(string title)
        => Assert.Null(MatchOne(Program("Sports USA: SportsGrid", "2026-12-19T22:00Z", "2026-12-20T01:00Z", title, "Seahawks Eagles", Nfl)));

    [Fact]
    public void Skips_replays_outside_the_game_window()
        => Assert.Null(MatchOne(Program("Sports USA: Spectrum Sportsnet", "2026-12-20T08:00Z", "2026-12-20T10:00Z", "NBA Basketball", "The Nuggets host the Lakers in NBA regular-season play at Ball Arena.", Nba)));

    [Fact]
    public void Skips_wrong_listing_that_names_a_game_at_another_time()
        => Assert.Null(MatchOne(Program("AR: BeIN Sport 1", "2026-12-20T02:00Z", "2026-12-20T04:00Z", "Portland vs Charlotte - NBA Season - 2026", "The 2026-27 NBA season.", Nba)));

    [Fact]
    public void Groups_airings_and_ranks_the_national_network_first()
    {
        var programs = new[]
        {
            Program("CA: CTV Montreal", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "The Eagles host the Seahawks.", Nfl),
            Program("Sports USA: Fox", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "The Eagles host the Seahawks.", Nfl),
            Program("ES: Fox Deportes", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "Seahawks en Eagles.", Nfl),
        };
        var match = Assert.Single(AiringMatcher.Match(AllGames(), programs, _ranker.Score));
        Assert.Equal(3, match.Airings.Count);
        Assert.Equal("Sports USA: Fox", match.Primary.ChannelName);
        Assert.Equal("ES: Fox Deportes", match.Airings[^1].ChannelName);
    }

    [Fact]
    public void Preferred_words_in_config_win()
    {
        var ranker = new ChannelRanker(preferred: ["Montreal"]);
        var programs = new[]
        {
            Program("Sports USA: Fox", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "The Eagles host the Seahawks.", Nfl),
            Program("CA: CTV Montreal", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "The Eagles host the Seahawks.", Nfl),
        };
        Assert.Equal("CA: CTV Montreal", AiringMatcher.Match(AllGames(), programs, ranker.Score).Single().Primary.ChannelName);
    }
}
