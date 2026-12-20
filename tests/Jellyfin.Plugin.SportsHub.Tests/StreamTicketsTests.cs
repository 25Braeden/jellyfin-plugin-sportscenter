using System;
using Jellyfin.Plugin.SportsHub.Services;
using Xunit;

namespace Jellyfin.Plugin.SportsHub.Tests;

public class StreamTicketsTests
{
    private const string Game = "game|nba|401|live|abc";

    [Fact]
    public void Reads_back_the_game_and_channel()
    {
        var tickets = new StreamTickets();
        var ticket = tickets.Create(Game, "ch1");
        Assert.Equal((Game, "ch1"), tickets.Read(ticket));
        Assert.Equal(ticket, Uri.EscapeDataString(ticket));
    }

    [Fact]
    public void Stops_working_after_its_lifetime()
    {
        var clock = new Clock();
        var tickets = new StreamTickets(clock);
        var ticket = tickets.Create(Game, "ch1");
        clock.Now += StreamTickets.Lifetime;
        Assert.NotNull(tickets.Read(ticket));
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.Null(tickets.Read(ticket));
    }

    [Fact]
    public void Refuses_forged_and_damaged_tickets()
    {
        var tickets = new StreamTickets();
        var a = tickets.Create(Game, "ch1").Split('.');
        var b = tickets.Create(Game, "ch2").Split('.');
        Assert.Null(tickets.Read(a[0] + "." + b[1]));
        Assert.Null(tickets.Read(new StreamTickets().Create(Game, "ch1")));
        foreach (var bad in new[] { null, string.Empty, ".", a[0], a[0] + ".", a[0] + ".!!", a[0] + "." + a[1] + ".x", "A.A" })
        {
            Assert.Null(tickets.Read(bad));
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch.AddYears(50);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
