using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsHub.Core;

/// <summary>
/// Puts each league's games onto that league's channels ("NBA 1", "NBA 2"...), like lanes: a game goes to
/// the lowest-numbered channel that is free when it starts. A channel counts as busy for a while after a
/// game's listed end, because games run long. Games that find no free channel are left off. Finished games
/// (final on the schedule) are skipped, so a channel moves on to a live game as soon as its game ends; among
/// games starting together, the one on more channels (usually the bigger game) is placed first.
/// </summary>
public static class LeagueChannelPlanner
{
    /// <summary>How long after a listed end a channel stays busy for planning.</summary>
    public static readonly TimeSpan BusyAfterEnd = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Plans one league's channels.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <param name="games">Matched games (any league; others are ignored).</param>
    /// <param name="channelCount">How many channels the league gets.</param>
    /// <returns>The channels, numbered from 1. Channels with no games are still returned.</returns>
    public static IReadOnlyList<LeagueChannel> Plan(League league, IEnumerable<MatchedGame> games, int channelCount)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentOutOfRangeException.ThrowIfNegative(channelCount);

        var lanes = Enumerable.Range(0, channelCount).Select(_ => new List<SlotEntry>()).ToArray();
        var busyUntil = new DateTimeOffset[channelCount];
        foreach (var match in games.Where(m => m.Game.League == league).Where(m => m.Game.State != GameState.Final).OrderBy(m => m.Primary.Start).ThenByDescending(m => m.Airings.Count).ThenBy(m => m.Game.Id, StringComparer.Ordinal))
        {
            var start = match.Primary.Start;
            var end = match.Primary.End > start ? match.Primary.End : start + TimeSpan.FromHours(3);
            for (var i = 0; i < channelCount; i++)
            {
                if (busyUntil[i] <= start)
                {
                    lanes[i].Add(new SlotEntry(match, start, end));
                    busyUntil[i] = end + BusyAfterEnd;
                    break;
                }
            }
        }

        return lanes.Select((entries, i) => new LeagueChannel(league, i + 1, CapOverlaps(entries))).ToList();
    }

    // A game whose listed end runs past the next game's start is shown in the guide as ending when the next starts.
    private static List<SlotEntry> CapOverlaps(List<SlotEntry> entries)
    {
        var result = new List<SlotEntry>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (i + 1 < entries.Count && entries[i + 1].Start < e.End)
            {
                e = e with { End = entries[i + 1].Start };
            }

            result.Add(e);
        }

        return result;
    }
}
