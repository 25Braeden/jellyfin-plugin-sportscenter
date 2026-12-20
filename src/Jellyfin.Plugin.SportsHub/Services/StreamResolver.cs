using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Finds the real streams behind a game's channels.
/// </summary>
public sealed class StreamResolver
{
    private readonly ILibraryManager _libraryManager;
    private readonly ITunerHostManager _tunerHostManager;
    private readonly ILogger<StreamResolver> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamResolver"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="tunerHostManager">Instance of the <see cref="ITunerHostManager"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public StreamResolver(ILibraryManager libraryManager, ITunerHostManager tunerHostManager, ILogger<StreamResolver> logger)
    {
        _libraryManager = libraryManager;
        _tunerHostManager = tunerHostManager;
        _logger = logger;
    }

    /// <summary>
    /// Gets the tuner's media sources of a game's channels, one per channel, looking each up only when it is reached.
    /// </summary>
    /// <param name="match">The game.</param>
    /// <param name="order">Its airings in the order wanted, or <c>null</c> for best first.</param>
    /// <param name="allowedChannelIds">When set, only airings on these channels are returned.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Media sources whose path is an HTTP URL, with their airing.</returns>
    public async IAsyncEnumerable<(MediaSourceInfo Source, GuideProgram Airing)> SourcesAsync(
        MatchedGame match,
        IEnumerable<GuideProgram>? order,
        IReadOnlySet<string>? allowedChannelIds,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(match);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var airing in order ?? match.Airings)
        {
            if ((allowedChannelIds is null || allowedChannelIds.Contains(airing.ChannelId))
                && seen.Add(airing.ChannelId)
                && await SourceAsync(airing, cancellationToken).ConfigureAwait(false) is { } source)
            {
                yield return (source, airing);
            }
        }
    }

    private async Task<MediaSourceInfo?> SourceAsync(GuideProgram airing, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(airing.ChannelId, out var channelId)
            || _libraryManager.GetItemById(channelId) is not LiveTvChannel channel
            || string.IsNullOrEmpty(channel.ExternalId))
        {
            return null;
        }

        foreach (var host in _tunerHostManager.TunerHosts)
        {
            List<MediaSourceInfo> sources;
            try
            {
                sources = await host.GetChannelStreamMediaSources(channel.ExternalId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Sports Hub: {Host} has no stream for {Channel}", host.Name, channel.Name);
                continue;
            }

            foreach (var source in sources)
            {
                if (source.Path is { } path
                    && (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    return source;
                }
            }
        }

        return null;
    }
}
