using System.Collections.Generic;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// One league's live games.
/// </summary>
/// <param name="League">The league's name.</param>
/// <param name="Games">The games.</param>
public sealed record LeagueRow(string League, IReadOnlyList<HomeGame> Games);
