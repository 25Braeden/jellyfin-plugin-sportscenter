using System;
using System.Globalization;
using SkiaSharp;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Draws the pictures of the Live Sports library with the drawing library Jellyfin ships.
/// </summary>
public static class TileRenderer
{
    /// <summary>The picture width.</summary>
    public const int Width = 640;

    /// <summary>The picture height.</summary>
    public const int Height = 360;

    /// <summary>Goes up when the drawing changes, so old pictures are replaced.</summary>
    public const int Version = 3;

    private const float Pad = 22;

    private static readonly SKColor _ink = new(0x0A, 0x0E, 0x15);
    private static readonly SKColor _live = new(0xE5, 0x48, 0x4D);
    private static readonly SKTypeface _bold = FindTypeface();

    /// <summary>
    /// Draws a game: both logos on the teams' colors, the matchup, and the score or the start time.
    /// </summary>
    /// <param name="text">The words.</param>
    /// <param name="game">The game, for colors and abbreviations.</param>
    /// <param name="awayLogo">The visiting team's logo file, if there is one.</param>
    /// <param name="homeLogo">The home team's logo file, if there is one.</param>
    /// <returns>A PNG.</returns>
    public static byte[] Game(TileText text, ScheduledGame game, byte[]? awayLogo, byte[]? homeLogo)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(game);
        return Draw(canvas =>
        {
            using var paint = new SKPaint { IsAntialias = true };
            canvas.Clear(ParseColor(game.Home.Color, new SKColor(0x55, 0x55, 0x55)));
            const float lean = 70;
            using (var left = Quad(0, (Width / 2f) + lean, (Width / 2f) - lean))
            {
                paint.Color = ParseColor(game.Away.Color, new SKColor(0x33, 0x33, 0x33));
                canvas.DrawPath(left, paint);
            }

            using (var line = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(200), StrokeWidth = 4, Style = SKPaintStyle.Stroke })
            {
                canvas.DrawLine((Width / 2f) + lean, 0, (Width / 2f) - lean, Height, line);
            }

            using (var shade = SKShader.CreateLinearGradient(new SKPoint(0, 190), new SKPoint(0, Height), [_ink.WithAlpha(0), _ink.WithAlpha(235)], SKShaderTileMode.Clamp))
            using (var shadePaint = new SKPaint { Shader = shade })
            {
                canvas.DrawRect(0, 190, Width, Height - 190, shadePaint);
            }

            Disc(canvas, 170, 152, awayLogo, game.Away);
            Disc(canvas, 470, 152, homeLogo, game.Home);

            // All on the left: apps put their own marks in the top right corner.
            var x = text.IsLive
                ? Badge(canvas, Badge(canvas, Pad, Pad, "LIVE", _live, SKColors.White) + 8, Pad, text.Status, _ink.WithAlpha(215), SKColors.White)
                : Badge(canvas, Pad, Pad, text.Status, SKColors.White, _ink);
            Badge(canvas, x + 8, Pad, text.League, _ink.WithAlpha(215), SKColors.White);

            var score = text.IsLive ? text.AwayScore + "–" + text.HomeScore : null;
            var room = Width - (2 * Pad);
            if (score is not null)
            {
                using var big = new SKFont(_bold, 50);
                var width = big.MeasureText(score);
                paint.Color = SKColors.White;
                canvas.DrawText(score, Width - Pad - width, Height - 26, big, paint);
                room -= width + 24;
            }

            var matchup = text.Away + " at " + text.Home;
            using var font = new SKFont(_bold);
            font.Size = TileText.FitSize(
                size =>
                {
                    font.Size = size;
                    return font.MeasureText(matchup);
                },
                room,
                36,
                20);
            paint.Color = SKColors.White;
            canvas.DrawText(Shorten(matchup, font, room), Pad, Height - 30, font, paint);
        });
    }

    /// <summary>
    /// Draws a folder: a symbol or logo over its name.
    /// </summary>
    /// <param name="symbol">What to draw.</param>
    /// <param name="name">The folder's name.</param>
    /// <param name="logo">The logo file, for <see cref="TileSymbol.Logo"/>.</param>
    /// <returns>A PNG.</returns>
    public static byte[] Folder(TileSymbol symbol, string name, byte[]? logo)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Draw(canvas =>
        {
            using (var back = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(Width, Height), [new SKColor(0x26, 0x30, 0x42), _ink], SKShaderTileMode.Clamp))
            using (var backPaint = new SKPaint { Shader = back })
            {
                canvas.DrawRect(0, 0, Width, Height, backPaint);
            }

            const float cx = Width / 2f;
            const float cy = 140;
            using var fill = new SKPaint { IsAntialias = true, Color = SKColors.White };
            using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 12, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = SKColors.White };
            switch (symbol)
            {
                case TileSymbol.Live:
                    fill.Color = _live;
                    canvas.DrawCircle(cx, cy, 30, fill);
                    stroke.Color = _live;
                    foreach (var radius in new[] { 58f, 88f })
                    {
                        var box = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);
                        canvas.DrawArc(box, -42, 84, false, stroke);
                        canvas.DrawArc(box, 138, 84, false, stroke);
                    }

                    break;
                case TileSymbol.Clock:
                    canvas.DrawCircle(cx, cy, 78, stroke);
                    canvas.DrawLine(cx, cy, cx, cy - 46, stroke);
                    canvas.DrawLine(cx, cy, cx + 34, cy + 20, stroke);
                    break;
                case TileSymbol.Screen:
                    stroke.Color = _live;
                    canvas.DrawRoundRect(new SKRect(cx - 100, cy - 72, cx + 100, cy + 52), 14, 14, stroke);
                    canvas.DrawLine(cx - 44, cy + 86, cx + 44, cy + 86, stroke);
                    using (var play = new SKPath())
                    {
                        play.MoveTo(cx - 20, cy - 42);
                        play.LineTo(cx + 36, cy - 10);
                        play.LineTo(cx - 20, cy + 22);
                        play.Close();
                        canvas.DrawPath(play, fill);
                    }

                    break;
                default:
                    Picture(canvas, logo, new SKRect(cx - 120, cy - 100, cx + 120, cy + 100));
                    break;
            }

            using var font = new SKFont(_bold);
            font.Size = TileText.FitSize(
                size =>
                {
                    font.Size = size;
                    return font.MeasureText(name);
                },
                Width - (2 * Pad),
                48,
                24);
            fill.Color = SKColors.White;
            canvas.DrawText(name, cx - (font.MeasureText(name) / 2), 308, font, fill);
        });
    }

    private static byte[] Draw(Action<SKCanvas> draw)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not make a picture.");
        draw(surface.Canvas);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private static SKPath Quad(float left, float topRight, float bottomRight)
    {
        var path = new SKPath();
        path.MoveTo(left, 0);
        path.LineTo(topRight, 0);
        path.LineTo(bottomRight, Height);
        path.LineTo(left, Height);
        path.Close();
        return path;
    }

    private static void Disc(SKCanvas canvas, float x, float y, byte[]? logo, TeamInfo team)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(60) };
        canvas.DrawCircle(x, y + 5, 76, paint);
        paint.Color = SKColors.White;
        canvas.DrawCircle(x, y, 74, paint);
        if (Picture(canvas, logo, new SKRect(x - 54, y - 54, x + 54, y + 54)))
        {
            return;
        }

        using var font = new SKFont(_bold, 44);
        paint.Color = _ink;
        canvas.DrawText(team.Abbreviation, x - (font.MeasureText(team.Abbreviation) / 2), y + 16, font, paint);
    }

    private static bool Picture(SKCanvas canvas, byte[]? file, SKRect box)
    {
        using var image = file is null ? null : SKImage.FromEncodedData(file);
        if (image is null || image.Width == 0 || image.Height == 0)
        {
            return false;
        }

        var scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
        var w = image.Width * scale / 2;
        var h = image.Height * scale / 2;
        canvas.DrawImage(image, new SKRect(box.MidX - w, box.MidY - h, box.MidX + w, box.MidY + h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return true;
    }

    private static float Badge(SKCanvas canvas, float x, float y, string text, SKColor back, SKColor fore)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return x;
        }

        using var font = new SKFont(_bold, 22);
        using var paint = new SKPaint { IsAntialias = true, Color = back };
        var width = font.MeasureText(text) + 22;
        canvas.DrawRoundRect(new SKRect(x, y, x + width, y + 36), 7, 7, paint);
        if (back == _live)
        {
            // Keeps the label visible on a red team's color.
            paint.Color = SKColors.White.WithAlpha(215);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 2.5f;
            canvas.DrawRoundRect(new SKRect(x, y, x + width, y + 36), 7, 7, paint);
            paint.Style = SKPaintStyle.Fill;
        }

        paint.Color = fore;
        canvas.DrawText(text, x + 11, y + 26, font, paint);
        return x + width;
    }

    private static string Shorten(string text, SKFont font, float room)
    {
        if (font.MeasureText(text) <= room)
        {
            return text;
        }

        var length = text.Length;
        while (length > 1 && font.MeasureText(text[..length] + "…") > room)
        {
            length--;
        }

        return text[..length].TrimEnd() + "…";
    }

    private static SKColor ParseColor(string? hex, SKColor fallback)
        => hex is { Length: 6 } && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb)
            ? new SKColor(0xFF000000 | rgb)
            : fallback;

    private static SKTypeface FindTypeface()
    {
        // The official Docker image has Noto Sans CJK and DejaVu Sans; other systems have one of the rest.
        foreach (var family in new[] { "Noto Sans", "Noto Sans CJK JP", "Noto Sans CJK SC", "Segoe UI", "Helvetica Neue", "DejaVu Sans", "Arial" })
        {
            if (SKFontManager.Default.MatchFamily(family, SKFontStyle.Bold) is { } found)
            {
                return found;
            }
        }

        return SKTypeface.Default;
    }
}
