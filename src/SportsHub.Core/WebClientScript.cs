using System;

namespace SportsHub.Core;

/// <summary>
/// Adds Sports Hub's script tag to the Jellyfin web app's start page.
/// </summary>
public static class WebClientScript
{
    private const string Open = "<!--SportsHub-->";
    private const string Close = "<!--/SportsHub-->";

    /// <summary>
    /// Puts the script tag at the end of the page's head, replacing one that is already there.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="scriptUrl">The script's URL, relative to the page.</param>
    /// <returns>The page with the tag, or the page unchanged when it has no head.</returns>
    public static string Add(string html, string scriptUrl)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentException.ThrowIfNullOrEmpty(scriptUrl);
        var page = Remove(html);
        var head = page.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (head < 0)
        {
            return html;
        }

        var url = scriptUrl
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal);
        return page.Insert(head, Open + "<script defer src=\"" + url + "\"></script>" + Close);
    }

    /// <summary>
    /// Takes the script tag out of the page.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <returns>The page without the tag.</returns>
    public static string Remove(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        while (true)
        {
            var start = html.IndexOf(Open, StringComparison.Ordinal);
            var end = start < 0 ? -1 : html.IndexOf(Close, start, StringComparison.Ordinal);
            if (end < 0)
            {
                return html;
            }

            html = html.Remove(start, end + Close.Length - start);
        }
    }
}
