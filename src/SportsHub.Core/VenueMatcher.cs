using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsHub.Core;

/// <summary>
/// Finds a venue in guide text even when the guide and the schedule source spell it differently, such as
/// "Darrell K. Royal - Texas Memorial Stadium" and "DKR-Texas Memorial Stadium".
/// </summary>
public static class VenueMatcher
{
    // Words many venues share. A shortened name must keep at least one other word to count.
    private static readonly HashSet<string> _common = new(StringComparer.Ordinal)
    {
        "STADIUM", "ARENA", "CENTER", "CENTRE", "FIELD", "FIELDHOUSE", "COLISEUM", "DOME", "PARK", "GARDEN", "GARDENS",
        "GYM", "GYMNASIUM", "PAVILION", "HALL", "HOUSE", "COMPLEX", "FORUM", "PLACE", "COURT", "PALACE",
        "MEMORIAL", "EVENT", "EVENTS", "CONVENTION", "CIVIC", "MUNICIPAL", "INDOOR", "ATHLETIC", "ATHLETICS", "RECREATION",
        "SPORTS", "SPORT", "ENTERTAINMENT", "ACTIVITY", "ACTIVITIES", "STUDENT", "ALUMNI", "VETERANS", "COMMUNITY",
        "UNIVERSITY", "COLLEGE", "SCHOOL", "STATE", "CITY", "COUNTY", "NATIONAL", "AMERICAN", "REGIONAL", "FAMILY",
        "BANK", "CREDIT", "UNION", "FINANCIAL", "INSURANCE", "FIRST",
        "NORTH", "SOUTH", "EAST", "WEST", "NEW", "THE", "OF", "AT", "AND", "FOR",
    };

    /// <summary>
    /// Scores how well guide text names a venue.
    /// </summary>
    /// <param name="normalizedText">Text from <see cref="GuideText.Normalize(string?)"/>.</param>
    /// <param name="venue">The venue's name.</param>
    /// <returns>3 for the full name, 2 for its last two or three words when they are distinctive, otherwise 0.</returns>
    public static int Score(string normalizedText, string? venue)
    {
        ArgumentNullException.ThrowIfNull(normalizedText);
        if (venue is not { Length: > 3 })
        {
            return 0;
        }

        var parenthesis = venue.IndexOf('(', StringComparison.Ordinal);
        var name = parenthesis > 0 ? venue[..parenthesis] : venue;
        if (GuideText.ContainsWords(normalizedText, name))
        {
            return 3;
        }

        var words = GuideText.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var count = Math.Min(3, words.Length - 1); count >= 2; count--)
        {
            var tail = words[^count..];

            // It must end like a venue ("... Stadium"), so a tail is never just a person's or a sponsor's name.
            if (_common.Contains(tail[^1])
                && tail.Any(w => w.Length >= 4 && !_common.Contains(w))
                && GuideText.ContainsWords(normalizedText, string.Join(' ', tail)))
            {
                return 2;
            }
        }

        return 0;
    }
}
