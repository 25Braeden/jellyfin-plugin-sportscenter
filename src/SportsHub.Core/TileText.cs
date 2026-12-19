using System;
using System.Globalization;

namespace SportsHub.Core;

/// <summary>
/// The words on a game's picture.
/// </summary>
/// <param name="Away">The visiting team, with its ranking.</param>
/// <param name="Home">The home team, with its ranking.</param>
/// <param name="IsLive">Whether the game is on now.</param>
/// <param name="Status">The clock of a live game, otherwise when it starts.</param>
/// <param name="AwayScore">The visiting team's score, for a live game.</param>
/// <param name="HomeScore">The home team's score, for a live game.</param>
/// <param name="League">The league's short name.</param>
public sealed record TileText(string Away, string Home, bool IsLive, string Status, string? AwayScore, string? HomeScore, string League)
{
    /// <summary>
    /// Makes the words for a game.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="zone">The time zone for the start time.</param>
    /// <param name="now">The current time; a game on another day gets its weekday.</param>
    /// <returns>The words.</returns>
    public static TileText For(ScheduledGame game, TimeZoneInfo zone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(zone);
        var live = game.State == GameState.Live;
        var start = TimeZoneInfo.ConvertTime(game.Start, zone);
        var sameDay = start.Date == TimeZoneInfo.ConvertTime(now, zone).Date;
        return new TileText(
            TeamName(game.Away),
            TeamName(game.Home),
            live,
            live ? game.StatusDetail : start.ToString(sameDay ? "h:mm tt" : "ddd h:mm tt", CultureInfo.InvariantCulture),
            live ? game.Away.Score ?? "0" : null,
            live ? game.Home.Score ?? "0" : null,
            game.League.ShortName());
    }

    /// <summary>
    /// Gets a team's short name with its ranking.
    /// </summary>
    /// <param name="team">The team.</param>
    /// <returns>For example "#5 Texas".</returns>
    public static string TeamName(TeamInfo team)
    {
        ArgumentNullException.ThrowIfNull(team);
        return team.Rank is int r ? "#" + r.ToString(CultureInfo.InvariantCulture) + " " + team.ShortName : team.ShortName;
    }

    /// <summary>
    /// Finds the largest whole text size, from <paramref name="largest"/> down to <paramref name="smallest"/>, that fits.
    /// </summary>
    /// <param name="width">Measures the text at a size.</param>
    /// <param name="room">The room available.</param>
    /// <param name="largest">The preferred size.</param>
    /// <param name="smallest">The size to stop at, even when the text is still too wide.</param>
    /// <returns>The size.</returns>
    public static int FitSize(Func<int, float> width, float room, int largest, int smallest)
    {
        ArgumentNullException.ThrowIfNull(width);
        var size = largest;
        while (size > smallest && width(size) > room)
        {
            size--;
        }

        return size;
    }
}
