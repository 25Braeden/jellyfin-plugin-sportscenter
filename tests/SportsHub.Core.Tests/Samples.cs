using System;
using System.Collections.Generic;
using System.IO;
using SportsHub.Core;

namespace SportsHub.Core.Tests;

/// <summary>
/// Real ESPN scoreboards and guide listings from 2026-12-19 (trimmed), used across tests.
/// </summary>
internal static class Samples
{
    public static IReadOnlyList<ScheduledGame> Games(League league, string file)
        => EspnScoreboard.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)), league);

    public static List<ScheduledGame> AllGames()
    {
        var all = new List<ScheduledGame>();
        all.AddRange(Games(League.Nfl, "espn-nfl-20261219.json"));
        all.AddRange(Games(League.CollegeFootball, "espn-cfb-20261219.json"));
        all.AddRange(Games(League.Nba, "espn-nba-20261219.json"));
        all.AddRange(Games(League.CollegeBasketball, "espn-cbb-20261219.json"));
        return all;
    }

    public static GuideProgram Program(string channel, string start, string end, string title, string desc, params string[] genres)
        => new()
        {
            Id = channel + "|" + start,
            ChannelId = "ch-" + channel,
            ChannelName = channel,
            Title = title,
            Overview = desc,
            Genres = genres,
            Start = DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            End = DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture),
        };

    public static readonly string[] Nfl = ["Sports", "Football", "NFL"];
    public static readonly string[] Cfb = ["Sports", "Football", "College Football"];
    public static readonly string[] Nba = ["Sports", "Basketball", "NBA"];
    public static readonly string[] Cbb = ["Sports", "Basketball", "College Basketball"];
}
