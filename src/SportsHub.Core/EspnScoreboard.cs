using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace SportsHub.Core;

/// <summary>
/// Reads ESPN's public scoreboard JSON (site.web.api.espn.com or site.api.espn.com, /apis/site/v2/sports/{sport}/{league}/scoreboard).
/// </summary>
public static class EspnScoreboard
{
    /// <summary>
    /// Gets the scoreboard path for a league, relative to /apis/site/v2/sports/ on an ESPN API host.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <returns>The path plus any query needed to list every game, without the date.</returns>
    public static string PathFor(League league) => league switch
    {
        League.Nba => "basketball/nba/scoreboard?limit=100",
        League.Nfl => "football/nfl/scoreboard?limit=100",
        // groups=80 is all of FBS; without it ESPN lists only featured games.
        League.CollegeFootball => "football/college-football/scoreboard?groups=80&limit=400",
        // groups=50 is all of Division I.
        League.CollegeBasketball => "basketball/mens-college-basketball/scoreboard?groups=50&limit=400",
        _ => throw new ArgumentOutOfRangeException(nameof(league)),
    };

    /// <summary>
    /// Parses one scoreboard response. Events that are missing required fields are skipped.
    /// </summary>
    /// <param name="json">The response body.</param>
    /// <param name="league">The league it was fetched for.</param>
    /// <returns>The games.</returns>
    public static IReadOnlyList<ScheduledGame> Parse(string json, League league)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var doc = JsonDocument.Parse(json);
        var games = new List<ScheduledGame>();
        if (!doc.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
        {
            return games;
        }

        foreach (var ev in events.EnumerateArray())
        {
            var game = ParseEvent(ev, league);
            if (game is not null)
            {
                games.Add(game);
            }
        }

        return games;
    }

    private static ScheduledGame? ParseEvent(JsonElement ev, League league)
    {
        var id = Str(ev, "id");
        if (id is null
            || !DateTimeOffset.TryParse(Str(ev, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var start)
            || !ev.TryGetProperty("competitions", out var comps)
            || comps.ValueKind != JsonValueKind.Array
            || comps.GetArrayLength() == 0)
        {
            return null;
        }

        var comp = comps[0];
        TeamInfo? home = null;
        TeamInfo? away = null;
        if (comp.TryGetProperty("competitors", out var competitors) && competitors.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in competitors.EnumerateArray())
            {
                var team = ParseTeam(c);
                if (string.Equals(Str(c, "homeAway"), "home", StringComparison.Ordinal))
                {
                    home = team;
                }
                else
                {
                    away = team;
                }
            }
        }

        if (home is null || away is null)
        {
            return null;
        }

        var state = GameState.Scheduled;
        var detail = string.Empty;
        if (ev.TryGetProperty("status", out var status) && status.TryGetProperty("type", out var type))
        {
            state = Str(type, "state") switch
            {
                "in" => GameState.Live,
                "post" => GameState.Final,
                _ => GameState.Scheduled,
            };
            detail = Str(type, "shortDetail") ?? string.Empty;
        }

        string? venue = null;
        string? city = null;
        if (comp.TryGetProperty("venue", out var v))
        {
            venue = Str(v, "fullName");
            if (v.TryGetProperty("address", out var addr))
            {
                city = Str(addr, "city");
            }
        }

        var broadcasts = new List<string>();
        if (comp.TryGetProperty("broadcasts", out var bs) && bs.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in bs.EnumerateArray())
            {
                if (b.TryGetProperty("names", out var names) && names.ValueKind == JsonValueKind.Array)
                {
                    broadcasts.AddRange(names.EnumerateArray().Select(n => n.GetString()).OfType<string>());
                }
            }
        }

        string? note = null;
        if (comp.TryGetProperty("notes", out var notes) && notes.ValueKind == JsonValueKind.Array && notes.GetArrayLength() > 0)
        {
            note = Str(notes[0], "headline");
        }

        return new ScheduledGame
        {
            Id = id,
            League = league,
            Start = start,
            Home = home,
            Away = away,
            State = state,
            StatusDetail = detail,
            Venue = venue,
            VenueCity = city,
            Broadcasts = broadcasts,
            Note = note,
        };
    }

    private static TeamInfo ParseTeam(JsonElement competitor)
    {
        int? rank = null;
        if (competitor.TryGetProperty("curatedRank", out var cr)
            && cr.TryGetProperty("current", out var cur)
            && cur.TryGetInt32(out var r)
            && r is > 0 and <= 25)
        {
            rank = r;
        }

        var team = competitor.TryGetProperty("team", out var t) ? t : default;
        return new TeamInfo
        {
            Id = Str(team, "id") ?? string.Empty,
            Location = Str(team, "location") ?? string.Empty,
            Nickname = Str(team, "name") ?? string.Empty,
            Abbreviation = Str(team, "abbreviation") ?? string.Empty,
            DisplayName = Str(team, "displayName") ?? string.Empty,
            ShortName = Str(team, "shortDisplayName") ?? Str(team, "displayName") ?? string.Empty,
            Color = Str(team, "color"),
            AlternateColor = Str(team, "alternateColor"),
            LogoUrl = Str(team, "logo"),
            Score = Str(competitor, "score"),
            Rank = rank,
        };
    }

    private static string? Str(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
