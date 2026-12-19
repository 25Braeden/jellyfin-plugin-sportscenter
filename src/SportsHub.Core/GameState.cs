using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// Where a game is in its life.
/// </summary>
public enum GameState
{
    /// <summary>Not started yet.</summary>
    Scheduled,

    /// <summary>In progress.</summary>
    Live,

    /// <summary>Over.</summary>
    Final,
}
