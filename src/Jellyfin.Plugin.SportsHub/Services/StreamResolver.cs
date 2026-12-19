using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Finds the real stream URL behind a league channel right now.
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
    /// Gets the stream URL of the best working airing of an entry's game.
    /// </summary>
    /// <param name="entry">What the league channel shows now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The URL, or <c>null</c> when no airing's channel has an HTTP stream.</returns>
    public async Task<(string Url, GuideProgram Airing)?> ResolveAsync(SlotEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var found = await ResolveSourceAsync(entry.Match, null, cancellationToken).ConfigureAwait(false);
        return found is null ? null : (found.Value.Source.Path, found.Value.Airing);
    }

    /// <summary>
    /// Gets the tuner's media source for the best working airing of a game.
    /// </summary>
    /// <param name="match">The game.</param>
    /// <param name="allowedChannelIds">When set, only airings on these channels are tried.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The media source (its path is an HTTP URL) and the airing, or <c>null</c>.</returns>
    public async Task<(MediaSourceInfo Source, GuideProgram Airing)?> ResolveSourceAsync(MatchedGame match, IReadOnlySet<string>? allowedChannelIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(match);
        foreach (var airing in match.Airings)
        {
            if ((allowedChannelIds is not null && !allowedChannelIds.Contains(airing.ChannelId))
                || !Guid.TryParse(airing.ChannelId, out var channelId)
                || _libraryManager.GetItemById(channelId) is not LiveTvChannel channel
                || string.IsNullOrEmpty(channel.ExternalId))
            {
                continue;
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
                        return (source, airing);
                    }
                }
            }
        }

        return null;
    }
}
