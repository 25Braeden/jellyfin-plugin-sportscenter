using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Configuration;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Builds and caches the <see cref="SportsSnapshot"/>.
/// </summary>
public sealed class SportsSnapshotService : IDisposable
{
    /// <summary>How far back the snapshot looks, so games in progress are included.</summary>
    public static readonly TimeSpan LookBack = TimeSpan.FromHours(6);

    /// <summary>How far ahead the snapshot looks.</summary>
    public static readonly TimeSpan LookAhead = TimeSpan.FromHours(36);

    private static readonly TimeSpan _ttl = TimeSpan.FromMinutes(3);

    private readonly EspnScheduleService _espn;
    private readonly GuideReader _guide;
    private readonly ChannelQualityStore _quality;
    private readonly ILogger<SportsSnapshotService> _logger;
    private readonly SemaphoreSlim _building = new(1, 1);
    private SportsSnapshot? _current;
    private IReadOnlyList<LeagueChannel> _lastChannels = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SportsSnapshotService"/> class.
    /// </summary>
    /// <param name="espn">The schedule service.</param>
    /// <param name="guide">The guide reader.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <param name="logger">The logger.</param>
    public SportsSnapshotService(EspnScheduleService espn, GuideReader guide, ChannelQualityStore quality, ILogger<SportsSnapshotService> logger)
    {
        _espn = espn;
        _guide = guide;
        _quality = quality;
        _logger = logger;
    }

    /// <summary>
    /// Gets the configured channel count per league; leagues set to 0 are left out.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <returns>League to channel count.</returns>
    public static IReadOnlyDictionary<League, int> ChannelCounts(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var counts = new Dictionary<League, int>
        {
            [League.Nba] = config.NbaChannels,
            [League.Nfl] = config.NflChannels,
            [League.CollegeFootball] = config.CollegeFootballChannels,
            [League.CollegeBasketball] = config.CollegeBasketballChannels,
        };
        return counts.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => Math.Min(kv.Value, 9));
    }

    /// <summary>
    /// Gets the configured time zone, or US Eastern when it is not valid.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <returns>The time zone.</returns>
    public static TimeZoneInfo Zone(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return TimeZoneInfo.TryFindSystemTimeZoneById(config.TimeZoneId, out var zone)
            ? zone
            : TimeZoneInfo.TryFindSystemTimeZoneById("America/New_York", out var eastern) ? eastern : TimeZoneInfo.Utc;
    }

    /// <summary>
    /// Gets what orders a game's channels: the settings' words, the channel names and the test results.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <returns>The ranker.</returns>
    internal static ChannelRanker Ranker(PluginConfiguration config, ChannelQualityStore quality)
        => new(Split(config.PreferredChannelWords), Split(config.AvoidedChannelWords), quality.Score);

    /// <summary>
    /// Gets the current snapshot, building a new one when the cached one is older than a few minutes.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The snapshot.</returns>
    public async Task<SportsSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        var current = _current;
        if (current is not null && DateTimeOffset.UtcNow - current.Built < _ttl)
        {
            return current;
        }

        await _building.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            current = _current;
            if (current is not null && DateTimeOffset.UtcNow - current.Built < _ttl)
            {
                return current;
            }

            current = await BuildAsync(Plugin.Instance?.Configuration ?? new PluginConfiguration(), DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
            _current = current;
            return current;
        }
        finally
        {
            _building.Release();
        }
    }

    /// <summary>
    /// Drops the cached snapshot, for example after a settings change.
    /// </summary>
    public void Invalidate() => _current = null;

    /// <summary>
    /// Sets the snapshot (tests).
    /// </summary>
    /// <param name="snapshot">The snapshot.</param>
    internal void Use(SportsSnapshot snapshot) => _current = snapshot;

    /// <inheritdoc />
    public void Dispose() => _building.Dispose();

    private async Task<SportsSnapshot> BuildAsync(PluginConfiguration config, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var counts = ChannelCounts(config);
        var leagues = counts.Keys.ToList();
        var from = now - LookBack;
        var to = now + LookAhead;

        var games = await _espn.GetGamesAsync(leagues, from, to, Zone(config), cancellationToken).ConfigureAwait(false);
        var programs = _guide.GetPrograms(leagues, from, to, config.FirstChannelNumber);
        var ranker = Ranker(config, _quality);
        var matched = AiringMatcher.Match(games, programs, ranker.Score);

        var favorites = new FavoriteTeams(config.FavoriteTeams);

        // Keep games that are on now on the channel they already hold, so viewers are not moved mid-game.
        var pinned = LeagueChannelPlanner.CurrentAssignments(_lastChannels, now);
        var channels = new List<LeagueChannel>();
        foreach (var league in LeagueInfo.All)
        {
            if (counts.TryGetValue(league, out var count))
            {
                channels.AddRange(LeagueChannelPlanner.Plan(league, matched, count, pinned, now, favorites));
            }
        }

        _lastChannels = channels;
        _logger.LogInformation(
            "Sports Hub: {Matched} of {Scheduled} scheduled games found in {Programs} league guide programs",
            matched.Count,
            games.Count,
            programs.Count);
        return new SportsSnapshot(now, matched, channels, games.Count, programs.Count);
    }

    private static IEnumerable<string> Split(string? words)
        => (words ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
