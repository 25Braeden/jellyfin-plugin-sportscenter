using System;
using System.Collections.Generic;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Everything Sports Hub knows at one moment: matched games and the league channel plan.
/// </summary>
/// <param name="Built">When it was built.</param>
/// <param name="Games">Games that air on at least one channel.</param>
/// <param name="Channels">The league channels.</param>
/// <param name="ScheduleGameCount">How many games the schedule source listed.</param>
/// <param name="GuideProgramCount">How many league-tagged guide programs were read.</param>
public sealed record SportsSnapshot(
    DateTimeOffset Built,
    IReadOnlyList<MatchedGame> Games,
    IReadOnlyList<LeagueChannel> Channels,
    int ScheduleGameCount,
    int GuideProgramCount);
