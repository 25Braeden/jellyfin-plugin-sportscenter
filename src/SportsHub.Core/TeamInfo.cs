using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// One team in a <see cref="ScheduledGame"/>.
/// </summary>
public sealed record TeamInfo
{
    /// <summary>Gets the schedule source's team id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the place name, such as "Los Angeles" or "Ohio State".</summary>
    public string Location { get; init; } = string.Empty;

    /// <summary>Gets the nickname, such as "Lakers".</summary>
    public string Nickname { get; init; } = string.Empty;

    /// <summary>Gets the abbreviation, such as "LAL".</summary>
    public string Abbreviation { get; init; } = string.Empty;

    /// <summary>Gets the full name, such as "Los Angeles Lakers".</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Gets the short name, such as "Lakers" or "Ohio State".</summary>
    public string ShortName { get; init; } = string.Empty;

    /// <summary>Gets the primary color as six hex digits, if known.</summary>
    public string? Color { get; init; }

    /// <summary>Gets the secondary color as six hex digits, if known.</summary>
    public string? AlternateColor { get; init; }

    /// <summary>Gets the logo URL, if known.</summary>
    public string? LogoUrl { get; init; }

    /// <summary>Gets the current score, if the game has started.</summary>
    public string? Score { get; init; }

    /// <summary>Gets the poll ranking (college), if ranked.</summary>
    public int? Rank { get; init; }
}
