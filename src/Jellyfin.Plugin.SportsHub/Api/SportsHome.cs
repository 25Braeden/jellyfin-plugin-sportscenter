using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// The Sports home page data.
/// </summary>
public sealed class SportsHome
{
    /// <summary>Gets when it was made.</summary>
    public DateTimeOffset Generated { get; init; }

    /// <summary>Gets the game for the big banner, if any.</summary>
    public HomeGame? Featured { get; init; }

    /// <summary>Gets the Jellyfin id of the Live Sports library, when the user may open it.</summary>
    public string? LibraryId { get; init; }

    /// <summary>Gets live games by league.</summary>
    public IReadOnlyList<LeagueRow> Live { get; init; } = [];

    /// <summary>Gets games starting in the next hours.</summary>
    public IReadOnlyList<HomeGame> StartingSoon { get; init; } = [];
}
