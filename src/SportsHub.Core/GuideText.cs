using System;
using System.Globalization;
using System.Text;

namespace SportsHub.Core;

/// <summary>
/// Text helpers for matching guide listings to games.
/// </summary>
public static class GuideText
{
    private static readonly string[] _notAGame =
    [
        "PREGAME", "PRE GAME", "POSTGAME", "POST GAME", "STUDIO", "SHOW", "TONIGHT", "COUNTDOWN", "INSIDE ",
        "HIGHLIGHT", "ENQUIRER", "PODCAST", "TAILGATE", "GAMEDAY", "GAME DAY", "IN GAME", "GREATEST GAMES",
        "CLASSIC", "REPLAY", "ENCORE", "REWIND", "PREVIEW", "REPORT", "ACTION ", "MAGAZINE", "UNFILTERED",
        "THE HERD", "SPORTSCENTER", "TODAY", "DRAFT", "PRESS CONFERENCE", "BREAKDOWN", "UNPLUGGED", "LOOK IN",
        "G LEAGUE", "SHOWCASE", "BEST OF", "ALL ACCESS", "HARD KNOCKS", "FILMS", "DOCUMENTARY", "CONDENSED",
    ];

    /// <summary>
    /// Upper-cases text and turns every run of characters that are not letters or digits into one space,
    /// with a space at each end, so callers can search for " WORD ".
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalized text.</returns>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return " ";
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length + 2).Append(' ');
        var lastSpace = true;
        foreach (var ch in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark || ch == '\'' || ch == '’' || ch == '.')
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToUpperInvariant(ch));
                lastSpace = false;
            }
            else if (!lastSpace)
            {
                sb.Append(' ');
                lastSpace = true;
            }
        }

        if (!lastSpace)
        {
            sb.Append(' ');
        }

        return sb.ToString();
    }

    /// <summary>
    /// Gets whether normalized text contains a phrase as whole words.
    /// </summary>
    /// <param name="normalizedText">Text from <see cref="Normalize(string?)"/>.</param>
    /// <param name="phrase">The phrase, in any form.</param>
    /// <returns>Whether it is there.</returns>
    public static bool ContainsWords(string normalizedText, string? phrase)
    {
        ArgumentNullException.ThrowIfNull(normalizedText);
        var p = Normalize(phrase);
        return p.Length > 2 && normalizedText.Contains(p, StringComparison.Ordinal);
    }

    /// <summary>
    /// Gets whether a title looks like a studio show, replay or other program that is not the game itself.
    /// </summary>
    /// <param name="title">The program title.</param>
    /// <returns>Whether it is not a game.</returns>
    public static bool LooksLikeNonGame(string? title)
    {
        var t = Normalize(title);
        foreach (var word in _notAGame)
        {
            if (t.Contains(" " + word, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
