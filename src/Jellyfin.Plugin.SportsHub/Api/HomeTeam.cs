using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// A team as the Sports home page shows it.
/// </summary>
/// <param name="Name">The full name.</param>
/// <param name="Short">The short name.</param>
/// <param name="Abbreviation">The abbreviation.</param>
/// <param name="Logo">The logo URL.</param>
/// <param name="Color">The primary color, six hex digits.</param>
/// <param name="AlternateColor">The secondary color.</param>
/// <param name="Score">The score, once started.</param>
/// <param name="Rank">The poll rank (college).</param>
public sealed record HomeTeam(string Name, string Short, string Abbreviation, string? Logo, string? Color, string? AlternateColor, string? Score, int? Rank)
{
    /// <summary>
    /// Copies a team from the schedule.
    /// </summary>
    /// <param name="t">The team.</param>
    /// <returns>The page's copy.</returns>
    public static HomeTeam From(TeamInfo t)
    {
        System.ArgumentNullException.ThrowIfNull(t);
        return new(t.DisplayName, t.ShortName, t.Abbreviation, t.LogoUrl, t.Color, t.AlternateColor, t.Score, t.Rank);
    }
}
