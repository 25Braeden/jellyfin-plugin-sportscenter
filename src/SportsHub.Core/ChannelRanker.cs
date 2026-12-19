using System;
using System.Collections.Generic;

namespace SportsHub.Core;

/// <summary>
/// Scores the channels that air a game so the league channels and "Watch" buttons pick the best one:
/// the game's own network, in English, live rather than catch-up.
/// </summary>
public sealed class ChannelRanker
{
    private static readonly string[] _foreign = [" AR ", " AU ", " UK ", " MX ", " BEIN ", " DE ", " FR ", " ES ", " IT ", " NL ", " PT ", " BR "];
    private static readonly string[] _spanish = [" DEPORTES ", " ESPANOL ", " TUDN ", " UNIVISION ", " TELEMUNDO ", " UNIMAS ", " GALAVISION "];
    private static readonly string[] _catchUp = [" CATCH UP ", " CATCHUP ", " REPLAY "];

    private readonly IReadOnlyList<string> _preferred;
    private readonly IReadOnlyList<string> _avoided;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelRanker"/> class.
    /// </summary>
    /// <param name="preferred">Words in channel names to pick first, such as a favorite provider's prefix.</param>
    /// <param name="avoided">Words in channel names to pick last.</param>
    public ChannelRanker(IEnumerable<string>? preferred = null, IEnumerable<string>? avoided = null)
    {
        _preferred = Clean(preferred);
        _avoided = Clean(avoided);
    }

    /// <summary>
    /// Scores one airing of a game; higher is better.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="airing">The guide program that airs it.</param>
    /// <returns>The score.</returns>
    public int Score(ScheduledGame game, GuideProgram airing)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(airing);
        var name = GuideText.Normalize(airing.ChannelName);
        var score = 0;

        foreach (var network in game.Broadcasts)
        {
            if (GuideText.ContainsWords(name, network))
            {
                score += 4;
                break;
            }
        }

        if (name.Contains(" USA ", StringComparison.Ordinal) || name.Contains(" US ", StringComparison.Ordinal))
        {
            score += 2;
        }

        score -= AnyOf(name, _foreign) ? 2 : 0;
        score -= AnyOf(name, _spanish) ? 3 : 0;
        score -= AnyOf(name, _catchUp) ? 4 : 0;
        score += name.Contains(" HD ", StringComparison.Ordinal) ? 1 : 0;
        score += airing.IsLive || airing.Title.StartsWith("Live:", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        foreach (var word in _preferred)
        {
            if (GuideText.ContainsWords(name, word))
            {
                score += 10;
            }
        }

        foreach (var word in _avoided)
        {
            if (GuideText.ContainsWords(name, word))
            {
                score -= 10;
            }
        }

        return score;
    }

    private static bool AnyOf(string name, string[] words)
    {
        foreach (var w in words)
        {
            if (name.Contains(w, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> Clean(IEnumerable<string>? words)
    {
        var list = new List<string>();
        if (words is null)
        {
            return list;
        }

        foreach (var w in words)
        {
            if (!string.IsNullOrWhiteSpace(w))
            {
                list.Add(w.Trim());
            }
        }

        return list;
    }
}
