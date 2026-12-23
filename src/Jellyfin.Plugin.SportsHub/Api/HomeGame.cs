using System;
using System.Collections.Generic;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// A game as the Sports home page shows it.
/// </summary>
public sealed class HomeGame
{
    /// <summary>Gets the schedule id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the league name.</summary>
    public string League { get; init; } = string.Empty;

    /// <summary>Gets "Scheduled", "Live" or "Final".</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>Gets the status line, such as "3rd 7:42".</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>Gets the start time.</summary>
    public DateTimeOffset Start { get; init; }

    /// <summary>Gets the visiting team.</summary>
    public required HomeTeam Away { get; init; }

    /// <summary>Gets the home team.</summary>
    public required HomeTeam Home { get; init; }

    /// <summary>Gets the venue.</summary>
    public string? Venue { get; init; }

    /// <summary>Gets a bowl or tournament name.</summary>
    public string? Note { get; init; }

    /// <summary>Gets the Jellyfin id of the channel to watch it on.</summary>
    public string ChannelId { get; init; } = string.Empty;

    /// <summary>Gets that channel's name.</summary>
    public string ChannelName { get; init; } = string.Empty;

    /// <summary>Gets the league channel showing it now, such as "NBA 2", if any.</summary>
    public string? LeagueChannel { get; init; }

    /// <summary>Gets how many channels air it (a rough measure of how big the game is).</summary>
    public int Airings { get; init; }

    /// <summary>Gets the Jellyfin id of the game's item in the Live Sports library, which plays the best working channel, if there is one.</summary>
    public string? GameItemId { get; init; }

    /// <summary>Gets or sets a value indicating whether a favorite team plays in it.</summary>
    public bool Favorite { get; set; }

    /// <summary>Gets the channels to choose from, best first.</summary>
    public IReadOnlyList<HomeSource> Sources { get; init; } = [];

    /// <summary>
    /// Builds the page's copy of a matched game.
    /// </summary>
    /// <param name="match">The matched game.</param>
    /// <param name="airing">The airing to offer.</param>
    /// <param name="airings">How many channels air it.</param>
    /// <param name="leagueChannel">The league channel showing it now.</param>
    /// <param name="gameItemId">The id of the game's item in the Live Sports library.</param>
    /// <param name="sources">The channels to choose from.</param>
    /// <returns>The page copy.</returns>
    public static HomeGame From(MatchedGame match, GuideProgram airing, int airings, string? leagueChannel, string? gameItemId, IReadOnlyList<HomeSource> sources)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(airing);
        var g = match.Game;
        return new HomeGame
        {
            Id = g.Id,
            League = g.League.DisplayName(),
            State = g.State.ToString(),
            Status = g.StatusDetail,
            Start = g.Start,
            Away = HomeTeam.From(g.Away),
            Home = HomeTeam.From(g.Home),
            Venue = g.Venue,
            Note = g.Note,
            ChannelId = airing.ChannelId,
            ChannelName = ChannelLabel.For(airing.ChannelName, g),
            LeagueChannel = leagueChannel,
            Airings = airings,
            GameItemId = gameItemId,
            Sources = sources,
        };
    }
}
