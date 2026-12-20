using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsHub.Core;

/// <summary>
/// Matches guide programs to scheduled games. The same game usually airs on many channels with different
/// listing text ("Live: NBA Basketball" with a description, "NBA: Lakers @ Nuggets", or only a venue), and the
/// guide also holds replays, studio shows and wrong listings, so a program is matched only when its start is
/// near the game's and its text names the game's teams or venue.
/// </summary>
public static class AiringMatcher
{
    /// <summary>Earliest a program may start relative to the game (a listing that includes a short pregame).</summary>
    public static readonly TimeSpan EarlyWindow = TimeSpan.FromMinutes(35);

    /// <summary>Latest a program may start relative to the game.</summary>
    public static readonly TimeSpan LateWindow = TimeSpan.FromMinutes(25);

    /// <summary>
    /// Matches programs to games.
    /// </summary>
    /// <param name="games">Games from the schedule source.</param>
    /// <param name="programs">League-tagged guide programs.</param>
    /// <param name="rank">Orders a game's airings, best first.</param>
    /// <returns>Every game with at least one airing, by start time.</returns>
    public static IReadOnlyList<MatchedGame> Match(
        IReadOnlyCollection<ScheduledGame> games,
        IEnumerable<GuideProgram> programs,
        Func<ScheduledGame, GuideProgram, int> rank)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(rank);

        var byGame = new Dictionary<string, List<GuideProgram>>(StringComparer.Ordinal);
        var unconfirmed = new HashSet<GuideProgram>();
        foreach (var program in programs)
        {
            var league = LeagueCategories.Find(program.Genres) ?? (program.LeagueFromTitle ? LeagueCategories.FromTitle(program.Title) : null);
            if (league is null || GuideText.LooksLikeNonGame(program.Title))
            {
                continue;
            }

            var (game, confirmed) = BestGame(program, league.Value, games);
            if (game is null)
            {
                continue;
            }

            if (!confirmed)
            {
                unconfirmed.Add(program);
            }

            if (!byGame.TryGetValue(game.Id, out var list))
            {
                list = [];
                byGame[game.Id] = list;
            }

            list.Add(program);
        }

        return games
            .Where(g => byGame.ContainsKey(g.Id))
            .OrderBy(g => g.Start)
            .ThenBy(g => g.Id, StringComparer.Ordinal)
            .Select(g => new MatchedGame(
                g,
                byGame[g.Id]
                    .OrderBy(p => unconfirmed.Contains(p))
                    .ThenByDescending(p => rank(g, p))
                    .ThenBy(p => p.ChannelName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(p => p.ChannelId, StringComparer.Ordinal)
                    .ToList(),
                byGame[g.Id].Count(p => !unconfirmed.Contains(p))))
            .ToList();
    }

    /// <summary>
    /// Scores how strongly a program's text names a game: 2 per team named by full name, short name or
    /// nickname, 1 per team named only by place, 3 for the venue's full name and 2 for its distinctive last words.
    /// </summary>
    /// <param name="normalizedText">The program's title and description, from <see cref="GuideText.Normalize(string?)"/>.</param>
    /// <param name="game">The game.</param>
    /// <returns>The score, 0 to 7.</returns>
    public static int TextScore(string normalizedText, ScheduledGame game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return TeamScore(normalizedText, game.Home)
            + TeamScore(normalizedText, game.Away)
            + VenueMatcher.Score(normalizedText, game.Venue);
    }

    // Returns the game a program shows, and whether its text confirms it (rather than a generic listing).
    private static (ScheduledGame? Game, bool Confirmed) BestGame(GuideProgram program, League league, IReadOnlyCollection<ScheduledGame> games)
    {
        var candidates = games
            .Where(g => g.League == league
                && program.Start >= g.Start - EarlyWindow
                && program.Start <= g.Start + LateWindow)
            .ToList();
        if (candidates.Count == 0)
        {
            return (null, false);
        }

        var text = GuideText.Normalize(program.Title + " " + program.EpisodeTitle + " " + program.Overview);
        var scored = candidates
            .Select(g => (Game: g, Score: TextScore(text, g)))
            .OrderByDescending(s => s.Score)
            .ToList();

        var best = scored[0];
        var runnerUp = scored.Count > 1 ? scored[1].Score : -1;
        if (best.Score >= 2 && best.Score > runnerUp)
        {
            return (best.Game, true);
        }

        // A program without a league category (its league read from the title) must name the game.
        if (program.LeagueFromTitle)
        {
            return (null, false);
        }

        // A generic listing ("NFL Football", "Live: College Football") with nothing that names a team or venue
        // only counts when there is exactly one game it could be, and its description names no team from another
        // game of the league (a channel showing a different game, or a wrong listing). It ranks below listings
        // that name the game.
        if (best.Score == 0
            && candidates.Count == 1
            && LooksLikeGenericGameTitle(program.Title, league)
            && !games.Any(g => g.League == league && g.Id != best.Game.Id && (TeamScore(text, g.Home) == 2 || TeamScore(text, g.Away) == 2)))
        {
            return (best.Game, false);
        }

        return (null, false);
    }

    private static int TeamScore(string text, TeamInfo team)
    {
        if (GuideText.ContainsWords(text, team.DisplayName)
            || (team.Nickname.Length >= 4 && GuideText.ContainsWords(text, team.Nickname))
            || (team.ShortName.Length >= 4 && !string.Equals(team.ShortName, team.Location, StringComparison.OrdinalIgnoreCase) && GuideText.ContainsWords(text, team.ShortName)))
        {
            return 2;
        }

        return team.Location.Length >= 4 && GuideText.ContainsWords(text, team.Location) ? 1 : 0;
    }

    private static bool LooksLikeGenericGameTitle(string title, League league)
    {
        var t = GuideText.Normalize(title).Replace(" LIVE ", " ", StringComparison.Ordinal).Trim();
        var sport = league is League.Nba or League.CollegeBasketball ? "BASKETBALL" : "FOOTBALL";
        return t == GuideText.Normalize(league.DisplayName()).Trim()
            || t == GuideText.Normalize(league.DisplayName() + " " + sport).Trim()
            || t == GuideText.Normalize(league.DisplayName()).Trim() + " " + sport
            || (league == League.CollegeFootball && t == "NCAA FOOTBALL")
            || (league == League.CollegeBasketball && t == "NCAA BASKETBALL");
    }
}
