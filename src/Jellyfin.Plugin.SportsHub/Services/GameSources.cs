using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Api;
using MediaBrowser.Controller;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// The sources a viewer can choose from for a game in the Live Sports library: "best available" first, then each channel.
/// </summary>
public sealed class GameSources
{
    /// <summary>How many channels are offered.</summary>
    internal const int MaxChoices = 8;

    /// <summary>The name of the source that picks a channel by itself.</summary>
    internal const string AutomaticName = "Best available";

    // How long ffmpeg looks at a stream before playing it. Without a limit Jellyfin probes an unknown
    // live stream for minutes; live TV channels use a few seconds too.
    private const int AnalyzeDurationMs = 3000;

    private static readonly TimeSpan _keepOffer = TimeSpan.FromHours(12);

    private readonly SportsSnapshotService _snapshots;
    private readonly UserChannelAccess _access;
    private readonly StreamResolver _resolver;
    private readonly ChannelQualityStore _quality;
    private readonly StreamTickets _tickets;
    private readonly IServerApplicationHost _appHost;
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, IReadOnlySet<string> ChannelIds)> _offered = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="GameSources"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="quality">The channel quality store.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="appHost">Instance of the <see cref="IServerApplicationHost"/> interface.</param>
    public GameSources(
        SportsSnapshotService snapshots,
        UserChannelAccess access,
        StreamResolver resolver,
        ChannelQualityStore quality,
        StreamTickets tickets,
        IServerApplicationHost appHost)
    {
        _snapshots = snapshots;
        _access = access;
        _resolver = resolver;
        _quality = quality;
        _tickets = tickets;
        _appHost = appHost;
    }

    /// <summary>
    /// Gets the sources of a game item. Their addresses are internal links, never the provider's.
    /// </summary>
    /// <param name="externalId">The item's external id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sources; empty when the game or the access group is gone.</returns>
    public async Task<IReadOnlyList<MediaSourceInfo>> GetAsync(string? externalId, CancellationToken cancellationToken)
    {
        // Jellyfin doesn't say who asks, and gives everyone the same answer for five minutes. The item's access group does.
        if (externalId is null || GameKey.Parse(externalId) is not { Group: { } group } key || _access.UserIn(group) is not { } user)
        {
            return [];
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        if (snapshot.Games.FirstOrDefault(key.Names) is not { } match)
        {
            return [];
        }

        var found = new List<(MediaSourceInfo Source, GuideProgram Airing)>();
        var visible = _access.VisibleChannelIds(user);
        await foreach (var item in _resolver.SourcesAsync(match, Offer(match, group, visible), visible, cancellationToken).ConfigureAwait(false))
        {
            found.Add(item);
        }

        if (found.Count == 0)
        {
            return [];
        }

        // Jellyfin plays the source that has the item's own id unless the viewer chose another.
        var automatic = Link(
            found[0].Source,
            _access.GameItemId(externalId).ToString("N"),
            found.Count == 1 ? found[0].Airing.ChannelName : AutomaticName,
            _tickets.Create(externalId, string.Empty));
        return found.Count == 1
            ? [automatic]
            : [automatic, .. found.Select(f => Link(f.Source, SourceId(externalId, f.Airing.ChannelId), Name(f.Airing), _tickets.Create(externalId, f.Airing.ChannelId)))];
    }

    /// <summary>
    /// Gets the channels to offer for a game, best first.
    /// </summary>
    /// <param name="match">The game.</param>
    /// <param name="visible">The channels the viewer may see.</param>
    /// <returns>The airings, one per channel.</returns>
    public IReadOnlyList<GuideProgram> Choices(MatchedGame match, IReadOnlySet<string> visible)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(visible);
        return [.. match.Airings.Where(a => visible.Contains(a.ChannelId)).DistinctBy(a => a.ChannelId).Take(MaxChoices)];
    }

    /// <summary>
    /// Gets what the last test of a channel measured, in words.
    /// </summary>
    /// <param name="channelId">The channel id.</param>
    /// <returns>The words, or <c>null</c>.</returns>
    public string? QualityLabel(string channelId) => _quality.Quality(channelId)?.Label;

    private static string SourceId(string externalId, string channelId)
        => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(externalId + "|" + channelId)).AsSpan(0, 16)).ToString("N");

    private string Name(GuideProgram airing)
        => QualityLabel(airing.ChannelId) is { } label ? airing.ChannelName + " (" + label + ")" : airing.ChannelName;

    // The best channels now, plus any offered earlier: an app that is playing one asks for it again by id.
    private List<GuideProgram> Offer(MatchedGame match, string group, IReadOnlySet<string> visible)
    {
        var now = DateTimeOffset.UtcNow;
        var key = match.Game.Id + "|" + group;
        var ids = Choices(match, visible).Select(a => a.ChannelId).ToHashSet(StringComparer.Ordinal);
        if (_offered.TryGetValue(key, out var before))
        {
            ids.UnionWith(before.ChannelIds);
        }

        _offered[key] = (now, ids);
        foreach (var old in _offered.Where(o => now - o.Value.At > _keepOffer).Select(o => o.Key).ToList())
        {
            _offered.TryRemove(old, out _);
        }

        return match.Airings.Where(a => ids.Contains(a.ChannelId)).ToList();
    }

    private MediaSourceInfo Link(MediaSourceInfo tuner, string id, string name, string ticket) => new()
    {
        Id = id,
        Name = name,

        // Never the provider's address: it often holds the account's password, and Jellyfin logs and sends it.
        Path = LocalRequests.BaseUrl(_appHost) + LiveSportsStreamController.StreamPath + ticket,
        Protocol = MediaProtocol.Http,
        IsRemote = true,
        IsInfiniteStream = true,
        AnalyzeDurationMs = AnalyzeDurationMs,
        SupportsDirectPlay = false,
        SupportsDirectStream = true,
        SupportsTranscoding = true,
        RequiredHttpHeaders = tuner.RequiredHttpHeaders,
        IgnoreDts = tuner.IgnoreDts,
        ReadAtNativeFramerate = tuner.ReadAtNativeFramerate,
        UseMostCompatibleTranscodingProfile = tuner.UseMostCompatibleTranscodingProfile,
        FallbackMaxStreamingBitrate = tuner.FallbackMaxStreamingBitrate,
        MediaStreams = tuner.MediaStreams,
    };
}
