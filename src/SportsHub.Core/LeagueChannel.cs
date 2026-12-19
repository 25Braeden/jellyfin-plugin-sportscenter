using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsHub.Core;

/// <summary>
/// One league channel, such as "NBA 2", and the games it shows.
/// </summary>
/// <param name="League">The league.</param>
/// <param name="Number">The channel's number within the league, from 1.</param>
/// <param name="Entries">The games, in time order, never overlapping.</param>
public sealed record LeagueChannel(League League, int Number, IReadOnlyList<SlotEntry> Entries)
{
    /// <summary>How long before a game's start the channel switches to it.</summary>
    public static readonly TimeSpan LeadIn = TimeSpan.FromMinutes(10);

    /// <summary>How long after a game's listed end the channel stays on it when nothing follows (overtime).</summary>
    public static readonly TimeSpan Overrun = TimeSpan.FromHours(1);

    /// <summary>Gets the channel's name, such as "College Football 2".</summary>
    public string Name => League.DisplayName() + " " + Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Gets the channel's id, such as "sportshub.college-football.2".</summary>
    public string Id => "sportshub." + League.Slug() + "." + Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Finds what the channel shows at a moment: the game that has started (or starts within
    /// <see cref="LeadIn"/>) and has not been replaced by the next one, or else the next game.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns>The entry, or <c>null</c> when the channel has no games left.</returns>
    public SlotEntry? At(DateTimeOffset now)
    {
        SlotEntry? current = null;
        for (var i = 0; i < Entries.Count; i++)
        {
            var e = Entries[i];
            if (e.Start - LeadIn > now)
            {
                // Nothing on yet: show the game in progress if it is still plausibly running, else the next one.
                return current is not null && now < current.End + Overrun ? current : e;
            }

            current = e;
        }

        return current is not null && now < current.End + Overrun ? current : null;
    }
}
