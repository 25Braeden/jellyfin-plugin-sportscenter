using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsHub.Core;

/// <summary>
/// The teams a server's viewers care about most, from a comma-separated setting such as "Ravens, Maryland".
/// Their games are featured first and get the first league channel.
/// </summary>
public sealed class FavoriteTeams
{
    private readonly IReadOnlyList<string> _names;

    /// <summary>
    /// Initializes a new instance of the <see cref="FavoriteTeams"/> class.
    /// </summary>
    /// <param name="setting">Comma-separated team names, nicknames or abbreviations.</param>
    public FavoriteTeams(string? setting)
    {
        _names = (setting ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Clean)
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Gets a value indicating whether no favorite is set.</summary>
    public bool IsEmpty => _names.Count == 0;

    /// <summary>
    /// Gets whether a game has a favorite team in it.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <returns>Whether either team is a favorite.</returns>
    public bool Includes(ScheduledGame game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return Is(game.Home) || Is(game.Away);
    }

    /// <summary>
    /// Gets whether a team is a favorite. A favorite matches the team's full name ("Baltimore Ravens"), nickname
    /// ("Ravens"), short name ("Ohio State") or abbreviation ("BAL"); a place name alone ("Baltimore") is not
    /// enough when it differs from the short name, because many teams share a city.
    /// </summary>
    /// <param name="team">The team.</param>
    /// <returns>Whether the team is a favorite.</returns>
    public bool Is(TeamInfo team)
    {
        ArgumentNullException.ThrowIfNull(team);
        if (_names.Count == 0)
        {
            return false;
        }

        var names = new[] { team.DisplayName, team.Nickname, team.ShortName, team.Abbreviation }
            .Select(Clean)
            .Where(n => n.Length > 0)
            .ToList();
        return _names.Any(f => names.Contains(f, StringComparer.Ordinal));
    }

    private static string Clean(string? name) => GuideText.Normalize(name).Trim();
}
