using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace SportsHub.Core;

/// <summary>
/// Writes the league channels as an M3U playlist and an XMLTV guide, so Jellyfin can add them with its
/// built-in M3U tuner and XMLTV listings provider and every Jellyfin app shows them like any other channel.
/// </summary>
public static class LeagueLineupWriter
{
    private const string XmlTvTime = "yyyyMMddHHmmss zzz";

    /// <summary>
    /// Gets a league's logo for channel icons.
    /// </summary>
    /// <param name="league">The league.</param>
    /// <returns>An ESPN CDN image URL.</returns>
    public static string LogoUrl(League league) => league switch
    {
        League.Nba => "https://a.espncdn.com/i/teamlogos/leagues/500/nba.png",
        League.Nfl => "https://a.espncdn.com/i/teamlogos/leagues/500/nfl.png",
        _ => "https://a.espncdn.com/i/teamlogos/leagues/500/ncaa.png",
    };

    /// <summary>
    /// Gets a league channel's guide number: <paramref name="firstNumber"/> plus 10 per league before it, plus the
    /// channel's number, so NBA 1 is 9001 and NFL 1 is 9011 when the first number is 9000.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="firstNumber">The configured first number.</param>
    /// <returns>The channel number.</returns>
    public static int ChannelNumber(LeagueChannel channel, int firstNumber)
    {
        ArgumentNullException.ThrowIfNull(channel);
        var index = 0;
        for (var i = 0; i < LeagueInfo.All.Count; i++)
        {
            if (LeagueInfo.All[i] == channel.League)
            {
                index = i;
            }
        }

        return firstNumber + (index * 10) + channel.Number;
    }

    /// <summary>
    /// Writes the M3U playlist.
    /// </summary>
    /// <param name="channels">The league channels.</param>
    /// <param name="firstNumber">The configured first channel number.</param>
    /// <param name="streamUrl">Builds a channel's stream URL.</param>
    /// <returns>The playlist text.</returns>
    public static string WriteM3u(IEnumerable<LeagueChannel> channels, int firstNumber, Func<LeagueChannel, string> streamUrl)
    {
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentNullException.ThrowIfNull(streamUrl);
        var sb = new StringBuilder("#EXTM3U\n");
        foreach (var c in channels)
        {
            sb.Append(CultureInfo.InvariantCulture, $"#EXTINF:-1 tvg-id=\"{c.Id}\" tvg-name=\"{c.Name}\" tvg-chno=\"{ChannelNumber(c, firstNumber)}\" tvg-logo=\"{LogoUrl(c.League)}\" group-title=\"Sports Hub\",{c.Name}\n");
            sb.Append(streamUrl(c)).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>
    /// Writes the XMLTV guide. Gaps between games get an "Up next" listing without sports categories, so the
    /// guide never shows an empty row and the filler never shows up among games.
    /// </summary>
    /// <param name="channels">The league channels.</param>
    /// <param name="from">The start of the guide window.</param>
    /// <param name="to">The end of the guide window.</param>
    /// <param name="timeZone">The time zone used for times in filler text.</param>
    /// <param name="programImage">Gets a picture for a game, or <c>null</c>.</param>
    /// <returns>The XMLTV document.</returns>
    public static string WriteXmlTv(
        IReadOnlyCollection<LeagueChannel> channels,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeZoneInfo timeZone,
        Func<MatchedGame, string?> programImage)
    {
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentNullException.ThrowIfNull(timeZone);
        ArgumentNullException.ThrowIfNull(programImage);

        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), OmitXmlDeclaration = false };
        using var sw = new Utf8StringWriter();
        using (var w = XmlWriter.Create(sw, settings))
        {
            w.WriteStartDocument();
            w.WriteStartElement("tv");
            w.WriteAttributeString("generator-info-name", "Sports Hub for Jellyfin");

            foreach (var c in channels)
            {
                w.WriteStartElement("channel");
                w.WriteAttributeString("id", c.Id);
                w.WriteElementString("display-name", c.Name);
                w.WriteStartElement("icon");
                w.WriteAttributeString("src", LogoUrl(c.League));
                w.WriteEndElement();
                w.WriteEndElement();
            }

            foreach (var c in channels)
            {
                var cursor = from;
                foreach (var e in c.Entries.Where(e => e.End > from && e.Start < to))
                {
                    if (e.Start > cursor)
                    {
                        WriteFiller(w, c, cursor, e.Start, "Up next: " + e.Match.Game.Title + " at " + LocalTime(e.Start, timeZone));
                    }

                    WriteGame(w, c, e, programImage(e.Match));
                    cursor = e.End;
                }

                if (cursor < to)
                {
                    WriteFiller(w, c, cursor, to, "No more " + c.League.DisplayName() + " games scheduled");
                }
            }

            w.WriteEndElement();
            w.WriteEndDocument();
        }

        return sw.ToString();
    }

    private static void WriteGame(XmlWriter w, LeagueChannel c, SlotEntry e, string? image)
    {
        var g = e.Match.Game;
        w.WriteStartElement("programme");
        w.WriteAttributeString("start", e.Start.ToString(XmlTvTime, CultureInfo.InvariantCulture).Replace(":", string.Empty, StringComparison.Ordinal));
        w.WriteAttributeString("stop", e.End.ToString(XmlTvTime, CultureInfo.InvariantCulture).Replace(":", string.Empty, StringComparison.Ordinal));
        w.WriteAttributeString("channel", c.Id);
        w.WriteElementString("title", Ranked(g.Away) + " at " + Ranked(g.Home));
        w.WriteElementString("sub-title", g.Note ?? (c.League.DisplayName() + " · on " + e.Match.Primary.ChannelName));
        var desc = new StringBuilder()
            .Append(g.Away.DisplayName).Append(" at ").Append(g.Home.DisplayName).Append('.');
        if (!string.IsNullOrEmpty(g.Venue))
        {
            desc.Append(' ').Append(g.Venue).Append(g.VenueCity is { Length: > 0 } city ? ", " + city : string.Empty).Append('.');
        }

        desc.Append(" Plays from ").Append(e.Match.Primary.ChannelName).Append('.');
        w.WriteElementString("desc", desc.ToString());
        w.WriteElementString("category", "Sports");
        w.WriteElementString("category", c.League is League.Nba or League.CollegeBasketball ? "Basketball" : "Football");
        w.WriteElementString("category", c.League.DisplayName());
        if (image is not null)
        {
            w.WriteStartElement("icon");
            w.WriteAttributeString("src", image);
            w.WriteEndElement();
        }

        w.WriteStartElement("live");
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static void WriteFiller(XmlWriter w, LeagueChannel c, DateTimeOffset start, DateTimeOffset stop, string title)
    {
        w.WriteStartElement("programme");
        w.WriteAttributeString("start", start.ToString(XmlTvTime, CultureInfo.InvariantCulture).Replace(":", string.Empty, StringComparison.Ordinal));
        w.WriteAttributeString("stop", stop.ToString(XmlTvTime, CultureInfo.InvariantCulture).Replace(":", string.Empty, StringComparison.Ordinal));
        w.WriteAttributeString("channel", c.Id);
        w.WriteElementString("title", title);
        w.WriteElementString("desc", "This channel switches to the next " + c.League.DisplayName() + " game on its own.");
        w.WriteEndElement();
    }

    private static string Ranked(TeamInfo t) => t.Rank is int r ? "#" + r.ToString(CultureInfo.InvariantCulture) + " " + t.ShortName : t.ShortName;

    private static string LocalTime(DateTimeOffset t, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTime(t, zone).ToString("h:mm tt", CultureInfo.InvariantCulture);

    private sealed class Utf8StringWriter : StringWriter
    {
        public Utf8StringWriter()
            : base(CultureInfo.InvariantCulture)
        {
        }

        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
