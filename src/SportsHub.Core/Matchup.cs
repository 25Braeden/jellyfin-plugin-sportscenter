using System;
using System.Text.RegularExpressions;

namespace SportsHub.Core;

/// <summary>
/// Two teams parsed from a program title, such as "Celtics at Knicks".
/// </summary>
/// <param name="Away">The first-named team (the visitor for "at" and "@").</param>
/// <param name="Home">The second-named team.</param>
public sealed partial record Matchup(string Away, string Home)
{
    /// <summary>
    /// Gets a key that is the same for both spellings of the matchup ("A at B" and "B vs A").
    /// </summary>
    public string Key
    {
        get
        {
            var a = Normalize(Away);
            var b = Normalize(Home);
            return string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
        }
    }

    /// <summary>
    /// Finds a matchup in a piece of guide text.
    /// </summary>
    /// <param name="text">A title, sub-title or description.</param>
    /// <returns>The matchup, or <c>null</c> when the text names no two teams.</returns>
    public static Matchup? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = MatchupPattern().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var away = Clean(match.Groups["a"].Value);
        var home = Clean(match.Groups["b"].Value);
        if (away.Length < 2 || home.Length < 2 || away.Length > 40 || home.Length > 40)
        {
            return null;
        }

        return new Matchup(away, home);
    }

    private static string Clean(string team)
    {
        var cleaned = RankPattern().Replace(team, string.Empty).Trim(' ', '.', ',', '-', ':', '(', ')');
        return cleaned;
    }

    private static string Normalize(string team)
        => NonLetters().Replace(RankPattern().Replace(team, string.Empty), string.Empty).ToUpperInvariant();

    // "Team A vs. Team B", "Team A at Team B", "Team A @ Team B", optionally after a "League:" or "Live:" prefix,
    // and stopping at the first separator that starts other text ("Celtics at Knicks - Regular Season").
    [GeneratedRegex(@"(?:^|:\s*)(?<a>[A-Z0-9][\w.&'\- ]*?)\s+(?:vs\.?|v\.?|at|@)\s+(?<b>[A-Z0-9][\w.&'\- ]*?)(?=\s*(?:$|[-–—:(|,.]\s|\(|\|))", RegexOptions.CultureInvariant)]
    private static partial Regex MatchupPattern();

    [GeneratedRegex(@"^\s*(?:No\.\s*|#)\d+\s+", RegexOptions.CultureInvariant)]
    private static partial Regex RankPattern();

    [GeneratedRegex(@"[^\p{L}\p{N}]", RegexOptions.CultureInvariant)]
    private static partial Regex NonLetters();
}
