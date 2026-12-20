using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Remembers how good each channel's stream was when it was last tested, and which channels didn't start lately.
/// </summary>
public sealed class ChannelQualityStore
{
    /// <summary>What a recent failure takes off a channel's score: more than anything else can add.</summary>
    internal const int FailurePenalty = 100;

    /// <summary>How long a channel that didn't start stays at the end of the line.</summary>
    internal static readonly TimeSpan FailureMemory = TimeSpan.FromMinutes(30);

    /// <summary>How long a test result counts.</summary>
    internal static readonly TimeSpan QualityMemory = TimeSpan.FromDays(14);

    private readonly Lock _lock = new();
    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly ILogger<ChannelQualityStore> _logger;
    private readonly Dictionary<string, Entry> _tested;
    private readonly Dictionary<string, DateTimeOffset> _failed = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelQualityStore"/> class.
    /// </summary>
    /// <param name="paths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public ChannelQualityStore(IApplicationPaths paths, ILogger<ChannelQualityStore> logger)
        : this(paths, logger, TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelQualityStore"/> class.
    /// </summary>
    /// <param name="paths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="time">The clock.</param>
    internal ChannelQualityStore(IApplicationPaths paths, ILogger<ChannelQualityStore> logger, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _path = Path.Combine(paths.DataPath, "sportshub", "channel-quality.json");
        _logger = logger;
        _time = time;
        _tested = Load();
    }

    /// <summary>
    /// Gets what is known about a channel as points for <see cref="ChannelRanker"/>.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    /// <returns>The points; 0 for a channel never tested.</returns>
    public int Score(string channelId)
        => (Quality(channelId)?.Score ?? 0) - (FailedLately(channelId) ? FailurePenalty : 0);

    /// <summary>
    /// Gets what the last test of a channel measured.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    /// <returns>The quality, or <c>null</c> when it was never tested or too long ago.</returns>
    public StreamQuality? Quality(string channelId)
    {
        lock (_lock)
        {
            return _tested.TryGetValue(channelId, out var entry) && _time.GetUtcNow() - entry.Tested < QualityMemory ? entry.Quality : null;
        }
    }

    /// <summary>
    /// Gets whether a channel didn't start when it was last opened, a short time ago.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    /// <returns>Whether it failed.</returns>
    public bool FailedLately(string channelId)
    {
        lock (_lock)
        {
            return _failed.TryGetValue(channelId, out var at) && _time.GetUtcNow() - at < FailureMemory;
        }
    }

    /// <summary>
    /// Gets whether a channel's result is newer than an age.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    /// <param name="age">The age.</param>
    /// <returns>Whether it was tested since.</returns>
    public bool TestedWithin(string channelId, TimeSpan age)
    {
        lock (_lock)
        {
            return _tested.TryGetValue(channelId, out var entry) && _time.GetUtcNow() - entry.Tested < age;
        }
    }

    /// <summary>
    /// Records that a channel didn't start.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    public void Failed(string channelId)
    {
        lock (_lock)
        {
            _failed[channelId] = _time.GetUtcNow();
        }
    }

    /// <summary>
    /// Records that a channel started.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    public void Started(string channelId)
    {
        lock (_lock)
        {
            _failed.Remove(channelId);
        }
    }

    /// <summary>
    /// Records a test and saves it.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    /// <param name="quality">What it measured.</param>
    public void Tested(string channelId, StreamQuality quality)
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            _failed.Remove(channelId);
            _tested[channelId] = new Entry(now, quality);
            foreach (var old in _tested.Where(t => now - t.Value.Tested >= QualityMemory).Select(t => t.Key).ToList())
            {
                _tested.Remove(old);
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_tested));
                File.Move(_path + ".tmp", _path, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Sports Hub: could not save the channel test results");
            }
        }
    }

    private Dictionary<string, Entry> Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path)) is { } saved)
            {
                return new Dictionary<string, Entry>(saved.Where(e => e.Value?.Quality is not null), StringComparer.Ordinal);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Sports Hub: could not read the channel test results; starting over");
        }

        return new Dictionary<string, Entry>(StringComparer.Ordinal);
    }

    private sealed record Entry(DateTimeOffset Tested, StreamQuality Quality);
}
