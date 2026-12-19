using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Fetches game schedules and live scores from ESPN's public scoreboard, with a short cache.
/// </summary>
public sealed class EspnScheduleService : IDisposable
{
    // ESPN serves the same scoreboard from two hosts. Some hosting providers' addresses are refused by one
    // of them, so the other is tried too, and whichever answered last is tried first next time.
    private static readonly string[] _baseUrls =
    [
        "https://site.web.api.espn.com/apis/site/v2/sports/",
        "https://site.api.espn.com/apis/site/v2/sports/",
    ];

    private static readonly string _userAgent = "Jellyfin-SportsHub/" + typeof(EspnScheduleService).Assembly.GetName().Version;
    private static readonly TimeSpan _ttl = TimeSpan.FromMinutes(2);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<EspnScheduleService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, (DateTimeOffset Fetched, IReadOnlyList<ScheduledGame> Games)> _cache = new(StringComparer.Ordinal);
    private int _preferred;

    /// <summary>
    /// Initializes a new instance of the <see cref="EspnScheduleService"/> class.
    /// </summary>
    /// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public EspnScheduleService(IHttpClientFactory httpClientFactory, ILogger<EspnScheduleService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Gets the games of the given leagues on the schedule days that overlap a time window. ESPN groups games
    /// by US Eastern day, so the days are counted in <paramref name="zone"/>.
    /// </summary>
    /// <param name="leagues">The leagues.</param>
    /// <param name="from">The window start.</param>
    /// <param name="to">The window end.</param>
    /// <param name="zone">The schedule time zone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The games. A league or day that fails to load is left out and logged.</returns>
    public async Task<IReadOnlyList<ScheduledGame>> GetGamesAsync(
        IEnumerable<League> leagues,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeZoneInfo zone,
        CancellationToken cancellationToken)
    {
        var first = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(from, zone).DateTime);
        var last = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(to, zone).DateTime);
        var tasks = new List<Task<IReadOnlyList<ScheduledGame>>>();
        foreach (var league in leagues)
        {
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                tasks.Add(GetDayAsync(league, day, cancellationToken));
            }
        }

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results
            .SelectMany(r => r)
            .GroupBy(g => g.League + "|" + g.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    private async Task<string> FetchAsync(string path, CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(15);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(_userAgent);
        var start = Volatile.Read(ref _preferred);
        HttpRequestException? last = null;
        for (var i = 0; i < _baseUrls.Length; i++)
        {
            var index = (start + i) % _baseUrls.Length;
            try
            {
                var json = await client.GetStringAsync(new Uri(_baseUrls[index] + path), cancellationToken).ConfigureAwait(false);
                if (index != start)
                {
                    Volatile.Write(ref _preferred, index);
                    _logger.LogInformation("Sports Hub: using {Host} for schedules", new Uri(_baseUrls[index]).Host);
                }

                return json;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogDebug("Sports Hub: {Host} failed: {Error}", new Uri(_baseUrls[index]).Host, ex.Message);
                last = ex;
            }
        }

        throw last ?? new HttpRequestException("No schedule host configured.");
    }

    private async Task<IReadOnlyList<ScheduledGame>> GetDayAsync(League league, DateOnly day, CancellationToken cancellationToken)
    {
        var path = EspnScoreboard.PathFor(league) + "&dates=" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cache.TryGetValue(path, out var hit) && DateTimeOffset.UtcNow - hit.Fetched < _ttl)
            {
                return hit.Games;
            }
        }
        finally
        {
            _lock.Release();
        }

        IReadOnlyList<ScheduledGame> games;
        try
        {
            var json = await FetchAsync(path, cancellationToken).ConfigureAwait(false);
            games = EspnScoreboard.Parse(json, league);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning("Sports Hub: could not load the {League} schedule for {Day}: {Error}", league.DisplayName(), day, ex.Message);
            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Keep showing the last good copy rather than nothing.
                return _cache.TryGetValue(path, out var stale) ? stale.Games : [];
            }
            finally
            {
                _lock.Release();
            }
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cache[path] = (DateTimeOffset.UtcNow, games);
        }
        finally
        {
            _lock.Release();
        }

        return games;
    }
}
