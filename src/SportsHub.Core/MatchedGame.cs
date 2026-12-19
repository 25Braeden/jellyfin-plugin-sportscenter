using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// A scheduled game and the guide programs that air it, best channel first.
/// </summary>
/// <param name="Game">The game.</param>
/// <param name="Airings">The guide programs that air it, best first. Never empty.</param>
/// <param name="ConfirmedCount">How many airings name the game's teams or venue. They come first; the rest are generic listings.</param>
public sealed record MatchedGame(ScheduledGame Game, IReadOnlyList<GuideProgram> Airings, int ConfirmedCount = 0)
{
    /// <summary>Gets the best airing.</summary>
    public GuideProgram Primary => Airings[0];
}
