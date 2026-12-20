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

    /// <summary>How far past the league's usual length a longer listing can stretch a game's slot.</summary>
    public static readonly TimeSpan MaxExtraListing = TimeSpan.FromHours(2);

    /// <summary>
    /// How far past the league's usual length a game reported as live can hold its channel, so a status that is
    /// never updated doesn't hold it forever.
    /// </summary>
    public static readonly TimeSpan MaxOvertime = TimeSpan.FromHours(3);

    /// <summary>
    /// Plans one league's channels.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <param name="games">Matched games (any league; others are ignored).</param>
    /// <param name="channelCount">How many channels the league gets.</param>
    /// <param name="pinned">
    /// Games that must stay on the channel they already hold (game id to channel number), so a game that is on
    /// now does not jump to another channel when the plan is rebuilt. Pins to channels that no longer exist,
    /// and pins for finished games, are ignored.
    /// </param>
    /// <param name="now">The current time, so a live game that runs long keeps its channel. Optional.</param>
    /// <param name="favorites">Favorite teams; their games are placed before others, so they get the first free channel. Optional.</param>
    /// <returns>The channels, numbered from 1. Channels with no games are still returned.</returns>
    public static IReadOnlyList<LeagueChannel> Plan(League league, IEnumerable<MatchedGame> games, int channelCount, IReadOnlyDictionary<string, int>? pinned = null, DateTimeOffset? now = null, FavoriteTeams? favorites = null)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentOutOfRangeException.ThrowIfNegative(channelCount);

        var lanes = Enumerable.Range(0, channelCount).Select(_ => new List<SlotEntry>()).ToArray();
        var ordered = games
            .Where(m => m.Game.League == league)
            .Where(m => m.Game.State != GameState.Final)
            .OrderBy(m => m.Primary.Start)
            .ThenByDescending(m => m.Airings.Count)
            .ThenBy(m => m.Game.Id, StringComparer.Ordinal)
            .ToList();

        var placed = new HashSet<string>(StringComparer.Ordinal);
        if (pinned is not null)
        {
            foreach (var match in ordered)
            {
                if (pinned.TryGetValue(match.Game.Id, out var number) && number >= 1 && number <= channelCount)
                {
                    var entry = EntryFor(match, now);
                    if (IsFree(lanes[number - 1], entry))
                    {
                        lanes[number - 1].Add(entry);
                        placed.Add(match.Game.Id);
                    }
                }
            }
        }

        foreach (var match in ordered.Where(m => !placed.Contains(m.Game.Id)).OrderByDescending(m => favorites?.Includes(m.Game) == true))
        {
            var entry = EntryFor(match, now);
            var lane = lanes.FirstOrDefault(l => IsFree(l, entry));
            lane?.Add(entry);
        }

        return lanes
            .Select((entries, i) => new LeagueChannel(league, i + 1, CapOverlaps(entries.OrderBy(e => e.Start).ToList())))
            .ToList();
    }

    /// <summary>
    /// Finds the games that are on (or about to start) on each channel at a moment, for pinning them in the next plan.
    /// </summary>
    /// <param name="channels">The channels of an earlier plan.</param>
    /// <param name="now">The moment.</param>
    /// <returns>Game id to channel number.</returns>
    public static IReadOnlyDictionary<string, int> CurrentAssignments(IEnumerable<LeagueChannel> channels, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(channels);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var channel in channels)
        {
            foreach (var entry in channel.Entries)
            {
                if (entry.Start - LeagueChannel.LeadIn <= now && now < entry.End + LeagueChannel.Overrun)
                {
                    result.TryAdd(entry.Match.Game.Id, channel.Number);
                }
            }
        }

        return result;
    }

    // A listing can be much shorter than the game (a 10-minute entry before a channel's next one), so a slot lasts at
    // least the league's usual length, and as long as the longest listing that names the game, within reason.
    // A game still being played past that keeps its slot until shortly after "now".
    private static SlotEntry EntryFor(MatchedGame match, DateTimeOffset? now)
    {
        var start = match.Primary.Start;
        var typicalEnd = start + match.Game.League.TypicalLength();
        var end = Later(match.Primary.End, typicalEnd);
        foreach (var airing in match.Airings.Take(match.ConfirmedCount))
        {
            end = Later(end, Earlier(airing.End, typicalEnd + MaxExtraListing));
        }

        if (match.Game.State == GameState.Live && now is { } moment)
        {
            end = Later(end, Earlier(moment + BusyAfterEnd, typicalEnd + MaxOvertime));
        }

        return new SlotEntry(match, start, end);
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static bool IsFree(List<SlotEntry> lane, SlotEntry entry)
        => lane.All(e => entry.End + BusyAfterEnd <= e.Start || e.End + BusyAfterEnd <= entry.Start);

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
