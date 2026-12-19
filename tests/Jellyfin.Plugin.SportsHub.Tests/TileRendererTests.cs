using System;
using Jellyfin.Plugin.SportsHub.Services;
using SkiaSharp;
using SportsHub.Core;
using Xunit;

namespace Jellyfin.Plugin.SportsHub.Tests;

public class TileRendererTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 19, 23, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(GameState.Live)]
    [InlineData(GameState.Scheduled)]
    public void A_game_without_logos_or_colors_still_gets_a_picture(GameState state)
    {
        var game = new ScheduledGame
        {
            Id = "1",
            League = League.Nba,
            Start = _now,
            State = state,
            Away = new TeamInfo { ShortName = new string('W', 60), Abbreviation = "AAA", Color = "nothex" },
            Home = new TeamInfo { ShortName = "Home", Abbreviation = "HHH" },
        };
        AssertPicture(TileRenderer.Game(TileText.For(game, TimeZoneInfo.Utc, _now), game, [1, 2, 3], null));
    }

    [Fact]
    public void Each_half_has_its_teams_color()
    {
        var game = new ScheduledGame
        {
            Id = "1",
            League = League.Nfl,
            Start = _now,
            Away = new TeamInfo { ShortName = "Away", Abbreviation = "A", Color = "ff0000" },
            Home = new TeamInfo { ShortName = "Home", Abbreviation = "H", Color = "0000ff" },
        };
        using var picture = SKBitmap.Decode(TileRenderer.Game(TileText.For(game, TimeZoneInfo.Utc, _now), game, null, null));
        Assert.Equal(new SKColor(255, 0, 0), picture.GetPixel(40, 150));
        Assert.Equal(new SKColor(0, 0, 255), picture.GetPixel(600, 150));
    }

    [Theory]
    [InlineData(TileSymbol.Logo)]
    [InlineData(TileSymbol.Live)]
    [InlineData(TileSymbol.Clock)]
    [InlineData(TileSymbol.Screen)]
    public void Every_folder_symbol_draws(TileSymbol symbol) => AssertPicture(TileRenderer.Folder(symbol, "On now", null));

    private static void AssertPicture(byte[] png)
    {
        using var picture = SKBitmap.Decode(png);
        Assert.Equal((TileRenderer.Width, TileRenderer.Height), (picture.Width, picture.Height));
    }
}
