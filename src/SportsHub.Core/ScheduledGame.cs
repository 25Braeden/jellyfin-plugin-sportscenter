using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// A game from the schedule source (ESPN), with live status.
/// </summary>
public sealed record ScheduledGame
{
    /// <summary>Gets the schedule source's game id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the league.</summary>
    public required League League { get; init; }

    /// <summary>Gets the scheduled start.</summary>
    public required DateTimeOffset Start { get; init; }

    /// <summary>Gets the visiting team.</summary>
    public required TeamInfo Away { get; init; }

    /// <summary>Gets the home team.</summary>
    public required TeamInfo Home { get; init; }

    /// <summary>Gets the game state.</summary>
    public GameState State { get; init; }

    /// <summary>Gets a short status line, such as "3rd 7:42", "Final" or "12/19 - 9:00 PM EST".</summary>
    public string StatusDetail { get; init; } = string.Empty;

    /// <summary>Gets the venue name, if known.</summary>
    public string? Venue { get; init; }

    /// <summary>Gets the venue's city, if known.</summary>
    public string? VenueCity { get; init; }

    /// <summary>Gets the TV networks named by the schedule source.</summary>
    public IReadOnlyList<string> Broadcasts { get; init; } = [];

    /// <summary>Gets a note such as a bowl or tournament name, if any.</summary>
    public string? Note { get; init; }

    /// <summary>Gets the matchup as "Away at Home" using short names.</summary>
    public string Title => Away.ShortName + " at " + Home.ShortName;
}
