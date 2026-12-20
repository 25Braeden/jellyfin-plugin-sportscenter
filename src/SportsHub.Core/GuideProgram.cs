using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// One program from the Live TV guide, as Sports Hub needs it.
/// </summary>
public sealed record GuideProgram
{
    /// <summary>Gets the program's id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the id of the channel that airs it.</summary>
    public required string ChannelId { get; init; }

    /// <summary>Gets the channel's name.</summary>
    public string ChannelName { get; init; } = string.Empty;

    /// <summary>Gets the channel's number, if any.</summary>
    public string? ChannelNumber { get; init; }

    /// <summary>Gets the program title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the episode title (XMLTV sub-title), if any.</summary>
    public string? EpisodeTitle { get; init; }

    /// <summary>Gets the description, if any.</summary>
    public string? Overview { get; init; }

    /// <summary>Gets the guide categories.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];

    /// <summary>Gets the start time.</summary>
    public required DateTimeOffset Start { get; init; }

    /// <summary>Gets the end time.</summary>
    public required DateTimeOffset End { get; init; }

    /// <summary>
    /// Gets a value indicating whether the league comes from the title ("NFL Football") because the guide gave the
    /// program no league category. Such a program is only matched when its text names the game.
    /// </summary>
    public bool LeagueFromTitle { get; init; }

    /// <summary>Gets a value indicating whether the guide marks it as live.</summary>
    public bool IsLive { get; init; }
}
