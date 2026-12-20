using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace SportsHub.Core;

/// <summary>
/// Reads ffprobe's JSON about a captured piece of a stream.
/// </summary>
public static class ProbeOutput
{
    /// <summary>
    /// Measures the video. The bitrate comes from the video's own clock, because providers send the first
    /// seconds of a live stream much faster than real time.
    /// </summary>
    /// <param name="json">The output of ffprobe with the stream entries codec_type, codec_name, height and avg_frame_rate,
    /// and the packet entries codec_type, pts_time and size.</param>
    /// <param name="startSeconds">How long the stream took to send its first data.</param>
    /// <returns>The quality, or <c>null</c> when there is no usable video.</returns>
    public static StreamQuality? Read(string json, double startSeconds)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("streams", out var streams) || !document.RootElement.TryGetProperty("packets", out var packets))
        {
            return null;
        }

        var video = streams.EnumerateArray().FirstOrDefault(s => Text(s, "codec_type") == "video");
        if (video.ValueKind != JsonValueKind.Object || !video.TryGetProperty("height", out var height) || height.GetInt32() <= 0)
        {
            return null;
        }

        var times = packets.EnumerateArray()
            .Where(p => Text(p, "codec_type") == "video")
            .Select(p => (Time: Number(Text(p, "pts_time")), Size: Number(Text(p, "size"))))
            .Where(p => p.Time is not null && p.Size is not null)
            .ToList();
        var length = times.Count < 10 ? 0 : times.Max(p => p.Time!.Value) - times.Min(p => p.Time!.Value);
        if (length < 1)
        {
            return null;
        }

        return new StreamQuality(
            height.GetInt32(),
            Rate(Text(video, "avg_frame_rate")) ?? times.Count / length,
            times.Sum(p => p.Size!.Value) * 8 / length / 1_000_000,
            Text(video, "codec_name") ?? string.Empty,
            startSeconds);
    }

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Number(string? text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static double? Rate(string? text)
    {
        var parts = text?.Split('/');
        return parts is { Length: 2 } && Number(parts[0]) is { } top && Number(parts[1]) is { } bottom && top > 0 && bottom > 0 ? top / bottom : null;
    }
}
