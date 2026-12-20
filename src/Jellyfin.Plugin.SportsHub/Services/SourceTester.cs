using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.LiveTv;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Briefly opens the best-ranked channels of live games, one at a time, and measures their picture, so the ranking rests
/// on more than channel names. Only while nobody is watching and nothing is recording.
/// </summary>
public sealed class SourceTester : BackgroundService
{
    /// <summary>How many of a game's channels should have a result.</summary>
    internal const int PerGame = 4;

    /// <summary>The most tests one game causes, when its first channels turn out poor.</summary>
    internal const int MaxPerGame = 10;

    private const long SampleBytes = 12_000_000;

    private static readonly TimeSpan _sampleTime = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan _idle = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _between = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _again = TimeSpan.FromHours(12);

    private readonly SportsSnapshotService _snapshots;
    private readonly StreamResolver _resolver;
    private readonly StreamOpener _opener;
    private readonly ChannelQualityStore _quality;
    private readonly StreamActivity _activity;
    private readonly ISessionManager _sessions;
    private readonly ILiveTvManager _liveTv;
    private readonly IMediaEncoder _encoder;
    private readonly IApplicationPaths _paths;
    private readonly ILogger<SourceTester> _logger;
    private readonly Dictionary<string, int> _tests = new(StringComparer.Ordinal);
    private readonly HashSet<string> _untestable = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="SourceTester"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="opener">The stream opener.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <param name="activity">The viewer activity.</param>
    /// <param name="sessions">Instance of the <see cref="ISessionManager"/> interface.</param>
    /// <param name="liveTv">Instance of the <see cref="ILiveTvManager"/> interface.</param>
    /// <param name="encoder">Instance of the <see cref="IMediaEncoder"/> interface.</param>
    /// <param name="paths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public SourceTester(
        SportsSnapshotService snapshots,
        StreamResolver resolver,
        StreamOpener opener,
        ChannelQualityStore quality,
        StreamActivity activity,
        ISessionManager sessions,
        ILiveTvManager liveTv,
        IMediaEncoder encoder,
        IApplicationPaths paths,
        ILogger<SourceTester> logger)
    {
        _snapshots = snapshots;
        _resolver = resolver;
        _opener = opener;
        _quality = quality;
        _activity = activity;
        _sessions = sessions;
        _liveTv = liveTv;
        _encoder = encoder;
        _paths = paths;
        _logger = logger;
    }

    /// <summary>
    /// Picks the next channel to test: every live game's first choice, then every second choice and so on. A poor result
    /// moves a channel down, so the next one gets its turn.
    /// </summary>
    /// <param name="games">The games.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <param name="tests">How many tests each game caused, by game id.</param>
    /// <param name="skip">Channels that can't be tested.</param>
    /// <param name="now">The time. A channel may show something else until its game starts.</param>
    /// <returns>The game and airing, or <c>null</c> when there is nothing to test.</returns>
    internal static (MatchedGame Match, GuideProgram Airing)? Next(
        IEnumerable<MatchedGame> games,
        ChannelQualityStore quality,
        IReadOnlyDictionary<string, int> tests,
        IReadOnlySet<string> skip,
        DateTimeOffset now)
    {
        var live = games
            .Where(m => m.Game.State == GameState.Live && tests.GetValueOrDefault(m.Game.Id) < MaxPerGame)
            .OrderByDescending(m => m.Airings.Count)
            .Select(m => (Match: m, Order: m.Airings
                .Where(a => a.Start <= now && now < a.End)
                .DistinctBy(a => a.ChannelId)
                .OrderBy(a => m.Airings.Take(m.ConfirmedCount).All(c => c.ChannelId != a.ChannelId))
                .Where(a => !skip.Contains(a.ChannelId) && !quality.FailedLately(a.ChannelId))
                .Take(PerGame)
                .ToList()))
            .ToList();
        for (var i = 0; i < PerGame; i++)
        {
            foreach (var (match, order) in live)
            {
                if (i < order.Count && !quality.TestedWithin(order[i].ChannelId, _again))
                {
                    return (match, order[i]);
                }
            }
        }

        return null;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var wait = _idle;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(wait, stoppingToken).ConfigureAwait(false);
                wait = await RunOneAsync(stoppingToken).ConfigureAwait(false) ? _between : _idle;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A failed test must not stop the server or later tests.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // The type only: messages can hold the provider's address.
                _logger.LogWarning("Sports Hub: a channel test failed ({Error})", ex.GetType().Name);
                wait = _idle;
            }
        }
    }

    private async Task<bool> RunOneAsync(CancellationToken stoppingToken)
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        if (!config.TestSources || await IsBusyAsync(stoppingToken).ConfigureAwait(false))
        {
            return false;
        }

        var snapshot = await _snapshots.GetAsync(stoppingToken).ConfigureAwait(false);
        foreach (var gone in _tests.Keys.Except(snapshot.Games.Select(g => g.Game.Id), StringComparer.Ordinal).ToList())
        {
            _tests.Remove(gone);
        }

        // The snapshot keeps its order for a few minutes; results since then count already.
        var games = snapshot.Games.Select(m => m with
        {
            Airings = [.. m.Airings.Take(m.ConfirmedCount).OrderByDescending(a => Rank(config, m, a)), .. m.Airings.Skip(m.ConfirmedCount).OrderByDescending(a => Rank(config, m, a))],
        });
        if (Next(games, _quality, _tests, _untestable, DateTimeOffset.UtcNow) is not { } next)
        {
            return false;
        }

        var test = _activity.TryStartTest(stoppingToken);
        if (test is null)
        {
            return false;
        }

        try
        {
            _tests[next.Match.Game.Id] = _tests.GetValueOrDefault(next.Match.Game.Id) + 1;
            await TestAsync(next.Match, next.Airing, test.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("Sports Hub: stopped testing {Channel} because someone is starting to watch", next.Airing.ChannelName);
            return false;
        }
        finally
        {
            _activity.EndTest();
        }

        return true;
    }

    private int Rank(PluginConfiguration config, MatchedGame match, GuideProgram airing)
        => SportsSnapshotService.Ranker(config, _quality).Score(match.Game, airing);

    private async Task<bool> IsBusyAsync(CancellationToken cancellationToken)
    {
        if (_sessions.Sessions.Any(s => s.NowPlayingItem is not null))
        {
            return true;
        }

        var recording = await _liveTv.GetTimers(new TimerQuery { IsActive = true }, cancellationToken).ConfigureAwait(false);
        return recording.Items.Count > 0;
    }

    private async Task TestAsync(MatchedGame match, GuideProgram airing, CancellationToken cancellationToken)
    {
        var only = new HashSet<string>(StringComparer.Ordinal) { airing.ChannelId };
        await foreach (var (source, _) in _resolver.SourcesAsync(match, null, only, cancellationToken).ConfigureAwait(false))
        {
            var (stream, _) = await _opener.TryAsync(source, airing, _opener.LastPatience, cancellationToken).ConfigureAwait(false);
            if (stream is null)
            {
                return;
            }

            StreamQuality? quality;
            using (stream)
            {
                if (stream.PlaylistAddress is not null)
                {
                    _untestable.Add(airing.ChannelId);
                    return;
                }

                quality = await MeasureAsync(stream, cancellationToken).ConfigureAwait(false);
            }

            if (quality is null)
            {
                _quality.Failed(airing.ChannelId);
                _logger.LogInformation("Sports Hub: tested {Channel}: no usable video", airing.ChannelName);
                return;
            }

            _quality.Tested(airing.ChannelId, quality);
            _logger.LogInformation("Sports Hub: tested {Channel}: {Quality}, started in {Start:0.0} s", airing.ChannelName, quality.Label, quality.StartSeconds);
            return;
        }

        // No tuner has a stream for it.
        _untestable.Add(airing.ChannelId);
    }

    private async Task<StreamQuality?> MeasureAsync(OpenedSource stream, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(_paths.CachePath, "sportshub");
        Directory.CreateDirectory(folder);
        var sample = Path.Combine(folder, "test.ts");
        try
        {
            var file = File.Create(sample);
            await using (file.ConfigureAwait(false))
            {
                using var enough = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                enough.CancelAfter(_sampleTime);
                try
                {
                    await stream.CopyToAsync(file, SampleBytes, enough.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // Enough.
                }
            }

            // The provider's connection isn't needed to read the sample.
            stream.Dispose();
            return ProbeOutput.Read(await ProbeAsync(sample, cancellationToken).ConfigureAwait(false), stream.StartSeconds);
        }
        finally
        {
            File.Delete(sample);
        }
    }

    private async Task<string> ProbeAsync(string path, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(_encoder.ProbePath) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[]
        {
            "-v", "quiet",
            "-show_entries", "stream=codec_type,codec_name,height,avg_frame_rate:packet=codec_type,pts_time,size",
            "-of", "json", path,
        })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = start };
        process.Start();
        try
        {
            return await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
        }
    }
}
