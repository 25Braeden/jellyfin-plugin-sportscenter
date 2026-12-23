using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SportsHub.Core;

/// <summary>
/// Turns a provider's channel name, such as "NBA TEAMS: NBA TV FHD" or "USA Locals: WA | Tacoma | CW KSTW", into one
/// for people to read ("NBA TV", "CW KSTW").
/// </summary>
public static partial class ChannelLabel
{
    private static readonly HashSet<string> _notCallSigns = new(StringComparer.Ordinal) { "KIDS", "WACO", "WEST", "WILD", "WNBA", "WWE" };

    // When a name in capitals is rewritten, these stay in capitals, and so do words of up to three letters...
    private static readonly HashSet<string> _acronyms = new(StringComparer.Ordinal)
    {
        "ACCN", "ACCNX", "CBSSN", "CNBC", "ESPN", "ESPNEWS", "ESPNU", "NBCSN", "NCAA", "NESN", "UCLA", "UNLV", "UTEP", "UTSA", "WNBA",
    };

    // ...("NBA", "LSU", "TV"), except these.
    private static readonly HashSet<string> _shortWords = new(StringComparer.Ordinal)
    {
        "AND", "AT", "BAY", "BIG", "DES", "EL", "FOR", "LAS", "LOS", "NEW", "OF", "OLD", "OLE", "RED", "SAN", "SOX", "ST", "SUN", "THE",
    };

    /// <summary>
    /// Gets the readable name of a channel.
    /// </summary>
    /// <param name="channelName">The provider's name.</param>
    /// <returns>The readable name, or the provider's own when nothing readable would be left.</returns>
    public static string For(string? channelName)
    {
        var original = (channelName ?? string.Empty).Trim();
        var name = Marks().Replace(original, string.Empty).Trim();

        // A local station: its network and call sign. The rest is places, written differently by every provider.
        var callSign = CallSign().Matches(name).Select(m => m.Value).LastOrDefault(c => !_notCallSigns.Contains(c));
        if (callSign is not null)
        {
            if (Network().Match(name) is { Success: true } network)
            {
                return network.Groups[1].Value.ToUpperInvariant() + " " + callSign;
            }

            if (Local().IsMatch(name))
            {
                return callSign;
            }
        }

        var team = false;
        while (Prefix().Match(name) is { Success: true } prefix)
        {
            team = prefix.Groups["league"].Success;
            name = name[prefix.Length..].Trim();
        }

        name = Quality().Replace(name, string.Empty).Trim();
        if (name.Length == 0)
        {
            return original;
        }

        if (!name.Any(char.IsLower) && Words().Matches(name).Any(w => w.Length > 4 && !StaysInCapitals(w.Value)))
        {
            name = Words().Replace(name, w => StaysInCapitals(w.Value) ? w.Value : w.Value[..1] + w.Value[1..].ToLower(CultureInfo.InvariantCulture));
        }

        // "NBA TEAMS: TORONTO RAPTORS" is a channel; the bare team name would read as part of the matchup.
        return team && !NotATeam().IsMatch(name) ? name + " channel" : name;
    }

    /// <summary>
    /// Gets the readable name of a channel that shows a game, with a team's short name so it fits on the game's card.
    /// </summary>
    /// <param name="channelName">The provider's name.</param>
    /// <param name="game">The game.</param>
    /// <returns>The readable name, such as "Wizards channel".</returns>
    public static string For(string? channelName, ScheduledGame game)
    {
        ArgumentNullException.ThrowIfNull(game);
        var label = For(channelName);
        foreach (var team in new[] { game.Home, game.Away })
        {
            if (team.DisplayName.Length > 0 && team.ShortName.Length > 0 && label.Equals(team.DisplayName + " channel", StringComparison.OrdinalIgnoreCase))
            {
                return team.ShortName + " channel";
            }
        }

        return label;
    }

    /// <summary>
    /// Gets readable names for channels listed together. Channels that would read the same keep the provider's names.
    /// </summary>
    /// <param name="channelNames">The providers' names.</param>
    /// <returns>The names, in the same order.</returns>
    public static IReadOnlyList<string> ForList(IReadOnlyList<string> channelNames)
    {
        ArgumentNullException.ThrowIfNull(channelNames);
        var labels = channelNames.Select(For).ToList();
        var repeated = labels.GroupBy(l => l, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. labels.Select((l, i) => repeated.Contains(l) ? channelNames[i] : l)];
    }

    private static bool StaysInCapitals(string word)
        => _acronyms.Contains(word) || (word.Length <= 3 && !_shortWords.Contains(word));

    // Provider marks: "ⓧ", and "(F)" or "(V)" at the end.
    [GeneratedRegex(@"ⓧ|\s*\([A-Z]\)\s*$")]
    private static partial Regex Marks();

    [GeneratedRegex(@"\b[KW][A-Z]{2,3}\b")]
    private static partial Regex CallSign();

    [GeneratedRegex(@"\b(ABC|CBS|NBC|FOX|CW|PBS|ION)\d*\b", RegexOptions.IgnoreCase)]
    private static partial Regex Network();

    // "USA Locals: ..." or a name that starts with a state: "WI WMSN", "SD | RAPID CITY | KEVN".
    [GeneratedRegex(@"^(USA Locals:|[A-Z]{2} (\||[KW][A-Z]{2,3}\b))")]
    private static partial Regex Local();

    [GeneratedRegex(@"^(USA Locals|(Basic|Sports|News|Movies|Kids|Entertainment) (USA?|CA|UK|AU|NZ|MX)|(?<league>(NBA|NFL|NHL|MLB|MLS|NCAA[A-Z]?|(COLLEGE|NCAA) (FOOTBALL|BASKETBALL))( TEAMS?)?)|(USA?|CA|UK|AU|NZ|MX|ES)( (HD|FHD|UHD|4K|SD))?)\s*[:|]\s*|^(US|CA|UK) (?=\S)", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex Prefix();

    [GeneratedRegex(@"(\s+(FHD|UHD|HD|SD|4K|HEVC|H\.?26[45]|RAW|(1080|720)[PI]?|[56]0 ?FPS))+$", RegexOptions.IgnoreCase)]
    private static partial Regex Quality();

    [GeneratedRegex(@"\d+[A-Z]+|[A-Z][A-Z']*")]
    private static partial Regex Words();

    [GeneratedRegex(@"\d$|\b(TV|NETWORK|RED ?ZONE|PASS|ESPN\w*|TNT|TBS|ABC|CBS|NBC|FOX)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotATeam();
}
