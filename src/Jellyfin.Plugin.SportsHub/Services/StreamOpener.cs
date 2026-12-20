using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Opens a game's stream, going down its channels until one sends something. One connection at a time, because a
/// provider may allow only a few.
/// </summary>
public sealed class StreamOpener : IDisposable
{
    /// <summary>How many channels are tried.</summary>
    internal const int MaxTries = 4;

    // Jellyfin opens a stream to look at it and again to play it; both should get the same channel.
    private static readonly TimeSpan _sameChannel = TimeSpan.FromMinutes(2);

    private readonly StreamResolver _resolver;
    private readonly ChannelQualityStore _quality;
    private readonly ILogger<StreamOpener> _logger;
    private readonly HttpClient _client;
    private readonly ConcurrentDictionary<string, (string ChannelId, DateTimeOffset At)> _last = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamOpener"/> class.
    /// </summary>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <param name="logger">The logger.</param>
    public StreamOpener(StreamResolver resolver, ChannelQualityStore quality, ILogger<StreamOpener> logger)
        : this(resolver, quality, logger, new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) })
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamOpener"/> class.
    /// </summary>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="handler">Sends the requests.</param>
    internal StreamOpener(StreamResolver resolver, ChannelQualityStore quality, ILogger<StreamOpener> logger, HttpMessageHandler handler)
    {
        _resolver = resolver;
        _quality = quality;
        _logger = logger;

        // Its own client: clients from Jellyfin's factory write the addresses they open to the log.
        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>Gets or sets how long a channel gets before the next is tried.</summary>
    internal TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets how long a slow channel gets when no other works.</summary>
    internal TimeSpan LastPatience { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Opens the best channel of a game that works.
    /// </summary>
    /// <param name="match">The game.</param>
    /// <param name="allowedChannelIds">When set, only these channels are tried.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stream, or <c>null</c> when none of the tried channels works.</returns>
    public async Task<OpenedSource?> OpenAsync(MatchedGame match, IReadOnlySet<string>? allowedChannelIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(match);
        var slow = new List<(MediaSourceInfo Source, GuideProgram Airing)>();
        var tries = 0;
        await foreach (var candidate in _resolver.SourcesAsync(match, Order(match), allowedChannelIds, cancellationToken).ConfigureAwait(false))
        {
            var (stream, timedOut) = await TryAsync(candidate.Source, candidate.Airing, Patience, cancellationToken).ConfigureAwait(false);
            if (stream is not null)
            {
                return Remember(match, stream);
            }

            if (timedOut)
            {
                slow.Add(candidate);
            }

            if (++tries == MaxTries)
            {
                break;
            }
        }

        foreach (var candidate in slow)
        {
            var (stream, _) = await TryAsync(candidate.Source, candidate.Airing, LastPatience, cancellationToken).ConfigureAwait(false);
            if (stream is not null)
            {
                return Remember(match, stream);
            }
        }

        return null;
    }

    /// <summary>
    /// Opens one channel and waits for its first data.
    /// </summary>
    /// <param name="source">The tuner's media source.</param>
    /// <param name="airing">The airing.</param>
    /// <param name="patience">How long to wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stream, or <c>null</c> and whether it was too slow rather than broken.</returns>
    public async Task<(OpenedSource? Stream, bool TimedOut)> TryAsync(MediaSourceInfo source, GuideProgram airing, TimeSpan patience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(airing);
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(patience);
        var clock = Stopwatch.StartNew();
        HttpResponseMessage? response = null;
        string problem;
        var timedOut = false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, source.Path);
            foreach (var header in source.RequiredHttpHeaders ?? [])
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timer.Token).ConfigureAwait(false);
            var type = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (!response.IsSuccessStatusCode)
            {
                problem = "answered " + (int)response.StatusCode;
            }
            else if (type.Contains("html", StringComparison.OrdinalIgnoreCase) || type.Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                problem = "sent a page instead of video";
            }
            else
            {
                var body = await response.Content.ReadAsStreamAsync(timer.Token).ConfigureAwait(false);
                var first = new byte[81920];
                var read = await body.ReadAsync(first, timer.Token).ConfigureAwait(false);
                if (read > 0)
                {
                    _quality.Started(airing.ChannelId);
                    var opened = new OpenedSource(airing, response, body, first.AsMemory(0, read), clock.Elapsed.TotalSeconds);
                    response = null;
                    return (opened, false);
                }

                problem = "sent nothing";
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            problem = "did not start in " + patience.TotalSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " seconds";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UriFormatException)
        {
            // The type only: messages can hold the provider's address.
            problem = "failed (" + ex.GetType().Name + ")";
        }
        finally
        {
            // Disposes the body too.
            response?.Dispose();
        }

        _quality.Failed(airing.ChannelId);
        _logger.LogInformation("Sports Hub: {Channel} {Problem}", airing.ChannelName, problem);
        return (null, timedOut);
    }

    /// <inheritdoc />
    public void Dispose() => _client.Dispose();

    // The snapshot's order, with channels that failed since it was built last.
    private IEnumerable<GuideProgram> Order(MatchedGame match)
    {
        var last = _last.TryGetValue(match.Game.Id, out var l) && DateTimeOffset.UtcNow - l.At < _sameChannel ? l.ChannelId : null;
        return match.Airings
            .OrderBy(a => _quality.FailedLately(a.ChannelId))
            .ThenByDescending(a => a.ChannelId == last);
    }

    private OpenedSource Remember(MatchedGame match, OpenedSource stream)
    {
        var now = DateTimeOffset.UtcNow;
        _last[match.Game.Id] = (stream.Airing.ChannelId, now);
        foreach (var old in _last.Where(l => now - l.Value.At >= _sameChannel).Select(l => l.Key).ToList())
        {
            _last.TryRemove(old, out _);
        }

        return stream;
    }
}
