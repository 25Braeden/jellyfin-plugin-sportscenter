using System;
using System.Linq;
using System.Xml.Linq;
using SportsHub.Core;
using Xunit;
using static SportsHub.Core.Tests.Samples;

namespace SportsHub.Core.Tests;

public class LeagueLineupWriterTests
{
    private static LeagueChannel[] Channels()
    {
        var programs = new[]
        {
            Program("Sports USA: Fox", "2026-12-19T22:00Z", "2026-12-20T01:00Z", "Live: NFL Football", "The Eagles host the Seahawks.", Nfl),
            Program("CBS", "2026-12-20T01:15Z", "2026-12-20T04:30Z", "Live: NFL Football", "The Bills host the Bears.", Nfl),
        };
        var matched = AiringMatcher.Match(AllGames(), programs, new ChannelRanker().Score);
        return [.. LeagueChannelPlanner.Plan(League.Nfl, matched, 2)];
    }

    [Fact]
    public void M3u_lists_each_channel_with_number_and_guide_id()
    {
        var m3u = LeagueLineupWriter.WriteM3u(Channels(), 9000, c => "http://localhost/s/" + c.Id);
        Assert.StartsWith("#EXTM3U\n", m3u, StringComparison.Ordinal);
        Assert.Contains("tvg-id=\"sportshub.nfl.1\" tvg-name=\"NFL 1\" tvg-chno=\"9011\"", m3u, StringComparison.Ordinal);
        Assert.Contains("\nhttp://localhost/s/sportshub.nfl.2\n", m3u, StringComparison.Ordinal);
    }

    [Fact]
    public void XmlTv_has_games_with_league_categories_and_no_filler_between_them()
    {
        var from = DateTimeOffset.Parse("2026-12-19T20:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var xml = LeagueLineupWriter.WriteXmlTv(Channels(), from, from.AddHours(12), m => m.Game.Home.LogoUrl);
        var doc = XDocument.Parse(xml);
        var nfl1 = doc.Root!.Elements("programme").Where(p => (string?)p.Attribute("channel") == "sportshub.nfl.1").ToList();

        Assert.All(doc.Root.Elements("programme"), p => Assert.Contains("Sports", p.Elements("category").Select(c => c.Value)));
        Assert.Equal("Seahawks at Eagles", (string?)nfl1[0].Element("title"));
        Assert.Equal(["Sports", "Football", "NFL"], nfl1[0].Elements("category").Select(c => c.Value));
        Assert.Equal("20261219220000 +0000", (string?)nfl1[0].Attribute("start"));
        Assert.NotNull(nfl1[0].Element("live"));
        Assert.Equal(2, doc.Root.Elements("channel").Count());
    }

    [Fact]
    public void XmlTv_keeps_channels_that_have_no_games()
    {
        var from = DateTimeOffset.Parse("2026-12-25T20:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var doc = XDocument.Parse(LeagueLineupWriter.WriteXmlTv(Channels(), from, from.AddHours(12), m => null));
        Assert.Empty(doc.Root!.Elements("programme"));
        Assert.Equal(2, doc.Root.Elements("channel").Count());
    }
}
