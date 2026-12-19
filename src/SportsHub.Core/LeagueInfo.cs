using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// Names and identifiers for each <see cref="League"/>.
/// </summary>
public static class LeagueInfo
{
    /// <summary>
    /// Gets every league, in display order.
    /// </summary>
    public static IReadOnlyList<League> All { get; } = [League.Nba, League.Nfl, League.CollegeFootball, League.CollegeBasketball];

    /// <summary>
    /// Gets the league's display name, which is also its guide category.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <returns>For example "College Football".</returns>
    public static string DisplayName(this League league) => league switch
    {
        League.Nba => "NBA",
        League.Nfl => "NFL",
        League.CollegeFootball => "College Football",
        League.CollegeBasketball => "College Basketball",
        _ => throw new ArgumentOutOfRangeException(nameof(league)),
    };

    /// <summary>
    /// Gets a short label for logos and tight spaces.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <returns>For example "CFB".</returns>
    public static string ShortName(this League league) => league switch
    {
        League.Nba => "NBA",
        League.Nfl => "NFL",
        League.CollegeFootball => "CFB",
        League.CollegeBasketball => "CBB",
        _ => throw new ArgumentOutOfRangeException(nameof(league)),
    };

    /// <summary>
    /// Gets a lower-case identifier safe for URLs and XMLTV channel ids.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <returns>For example "college-football".</returns>
    public static string Slug(this League league) => league switch
    {
        League.Nba => "nba",
        League.Nfl => "nfl",
        League.CollegeFootball => "college-football",
        League.CollegeBasketball => "college-basketball",
        _ => throw new ArgumentOutOfRangeException(nameof(league)),
    };

    /// <summary>
    /// Gets how long a game usually takes on TV. Guides sometimes list only its first few minutes.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <returns>The length.</returns>
    public static TimeSpan TypicalLength(this League league) => league switch
    {
        League.Nba => TimeSpan.FromMinutes(150),
        League.Nfl => TimeSpan.FromMinutes(195),
        League.CollegeFootball => TimeSpan.FromMinutes(210),
        League.CollegeBasketball => TimeSpan.FromMinutes(120),
        _ => throw new ArgumentOutOfRangeException(nameof(league)),
    };

    /// <summary>
    /// Finds a league by its <see cref="Slug(League)"/>.
    /// </summary>
    /// <param name="slug">The slug.</param>
    /// <param name="league">The league, when found.</param>
    /// <returns>Whether the slug names a league.</returns>
    public static bool TryParseSlug(string? slug, out League league)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(candidate.Slug(), slug, StringComparison.OrdinalIgnoreCase))
            {
                league = candidate;
                return true;
            }
        }

        league = default;
        return false;
    }
}
