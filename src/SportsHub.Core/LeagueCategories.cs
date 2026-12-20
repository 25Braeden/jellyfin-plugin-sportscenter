using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// Maps guide categories (Jellyfin genres on a Live TV program) to leagues.
/// </summary>
public static class LeagueCategories
{
    /// <summary>Gets the words to look for in titles of programs without a league category.</summary>
    public static IReadOnlyList<string> TitleWords { get; } = ["NFL", "NBA", "College Football", "NCAA Football", "College Basketball", "NCAA Basketball"];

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

    /// <summary>
    /// Finds the league a program title names, for programs the guide left without a league category (a local
    /// station's "NFL Football" listed only as "Sports").
    /// </summary>
    /// <param name="title">The program title.</param>
    /// <returns>The league, or <c>null</c> when the title names none.</returns>
    public static League? FromTitle(string? title)
    {
        var t = GuideText.Normalize(title);
        if (GuideText.ContainsWords(t, "College Football") || GuideText.ContainsWords(t, "NCAA Football"))
        {
            return League.CollegeFootball;
        }

        if (GuideText.ContainsWords(t, "College Basketball") || GuideText.ContainsWords(t, "NCAA Basketball"))
        {
            return League.CollegeBasketball;
        }

        if (t.Contains(" NFL ", StringComparison.Ordinal))
        {
            return League.Nfl;
        }

        return t.Contains(" NBA ", StringComparison.Ordinal) ? League.Nba : null;
    }
}
