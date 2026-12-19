using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsHub.Core;

/// <summary>
/// One game on one league channel.
/// </summary>
/// <param name="Match">The game and its airings.</param>
/// <param name="Start">When the league channel starts showing it.</param>
/// <param name="End">When the guide shows it ending on the league channel.</param>
public sealed record SlotEntry(MatchedGame Match, DateTimeOffset Start, DateTimeOffset End);
