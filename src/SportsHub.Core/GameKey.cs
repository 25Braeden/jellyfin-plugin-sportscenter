using System;

namespace SportsHub.Core;

/// <summary>
/// Identifies a game in the Live Sports library. Jellyfin keeps an item in one folder only and shares its stream
/// with everyone who plays it, so a game has an item per folder and per access group (users who may see the same channels).
/// </summary>
/// <param name="League">The league slug, such as "nba".</param>
/// <param name="GameId">The schedule source's game id.</param>
/// <param name="Folder">The folder the item is listed in.</param>
/// <param name="Group">The access group, or <c>null</c> for an item made before 0.2.1, which nobody may play.</param>
public sealed record GameKey(string League, string GameId, string Folder, string? Group)
{
    private const string Prefix = "game";

    /// <summary>
    /// Reads a key from an item's external id.
    /// </summary>
    /// <param name="externalId">The external id.</param>
    /// <returns>The key, or <c>null</c> if it isn't a game's.</returns>
    public static GameKey? Parse(string? externalId)
    {
        var parts = externalId?.Split('|');
        return parts is null || parts.Length < 4 || parts[0] != Prefix
            ? null
            : new GameKey(parts[1], parts[2], parts[3], parts.Length == 5 && parts[4].Length > 0 ? parts[4] : null);
    }

    /// <summary>
    /// Gets whether this names a game.
    /// </summary>
    /// <param name="match">The game.</param>
    /// <returns>Whether it does.</returns>
    public bool Names(MatchedGame match)
    {
        ArgumentNullException.ThrowIfNull(match);
        return match.Game.Id == GameId && match.Game.League.Slug() == League;
    }

    /// <inheritdoc />
    public override string ToString() => string.Join('|', Prefix, League, GameId, Folder, Group);
}
