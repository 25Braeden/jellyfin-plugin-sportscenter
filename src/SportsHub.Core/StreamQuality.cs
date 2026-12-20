using System;
using System.Globalization;

namespace SportsHub.Core;

/// <summary>
/// What a short test of a channel's stream measured.
/// </summary>
/// <param name="Height">Picture height in lines.</param>
/// <param name="FramesPerSecond">Pictures per second.</param>
/// <param name="MegabitsPerSecond">Video bitrate.</param>
/// <param name="Codec">Video codec, such as "h264".</param>
/// <param name="StartSeconds">How long the stream took to send its first data.</param>
public sealed record StreamQuality(int Height, double FramesPerSecond, double MegabitsPerSecond, string Codec, double StartSeconds)
{
    /// <summary>Gets how much the measurement adds to a channel's rank: negative for a poor or slow stream, at most 14.</summary>
    public int Score
    {
        get
        {
            var score = Height >= 1000 ? 6 : Height >= 700 ? 3 : -12;
            score += FramesPerSecond >= 49 ? 2 : 0;

            // Newer codecs need fewer bits for the same picture.
            var bits = MegabitsPerSecond * (Codec is "hevc" or "av1" ? 1.6 : 1);
            score += (int)Math.Round(Math.Clamp(bits, 0, 6), MidpointRounding.AwayFromZero);
            score -= StartSeconds > 5 ? 4 : 0;
            return score;
        }
    }

    /// <summary>Gets the measurement in words, such as "1080p, 60 fps, 5.5 Mb/s".</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture, $"{Height}p, {FramesPerSecond:0} fps, {MegabitsPerSecond:0.0} Mb/s");
}
