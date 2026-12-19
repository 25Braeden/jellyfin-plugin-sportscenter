using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// Maps guide categories (Jellyfin genres on a Live TV program) to leagues.
/// </summary>
public static class LeagueCategories
{
    /// <summary>
    /// Finds the league named by a program's guide categories.
    /// </summary>
    /// <param name="categories">The program's categories.</param>
    /// <returns>The league, or <c>null</c> when no category names one.</returns>
    public static League? Find(IEnumerable<string> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        foreach (var category in categories)
        {
            switch (category?.Trim().ToUpperInvariant())
            {
                case "NBA":
                    return League.Nba;
                case "NFL":
                    return League.Nfl;
                case "COLLEGE FOOTBALL":
                    return League.CollegeFootball;
                case "COLLEGE BASKETBALL":
                    return League.CollegeBasketball;
            }
        }

        return null;
    }
}
