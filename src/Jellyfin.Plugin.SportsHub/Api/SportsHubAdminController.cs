using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Configuration;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Common.Api;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.LiveTv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// Admin-only status and one-click setup of the league channels.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("SportsHub")]
public class SportsHubAdminController : ControllerBase
{
    private const string PlaylistPath = "/SportsHub/LeagueChannels/playlist.m3u";
    private const string GuidePath = "/SportsHub/LeagueChannels/guide.xml";

    private readonly SportsSnapshotService _snapshots;
    private readonly IServerApplicationHost _appHost;
    private readonly IConfigurationManager _config;
    private readonly ITunerHostManager _tunerHostManager;
    private readonly GameSources _sources;
    private readonly IListingsManager _listingsManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SportsHubAdminController"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="appHost">Instance of the <see cref="IServerApplicationHost"/> interface.</param>
    /// <param name="config">Instance of the <see cref="IConfigurationManager"/> interface.</param>
    /// <param name="tunerHostManager">Instance of the <see cref="ITunerHostManager"/> interface.</param>
    /// <param name="listingsManager">Instance of the <see cref="IListingsManager"/> interface.</param>
    /// <param name="sources">The game sources.</param>
    public SportsHubAdminController(
        SportsSnapshotService snapshots,
        IServerApplicationHost appHost,
        IConfigurationManager config,
        ITunerHostManager tunerHostManager,
        IListingsManager listingsManager,
        GameSources sources)
    {
        _snapshots = snapshots;
        _appHost = appHost;
        _config = config;
        _tunerHostManager = tunerHostManager;
        _listingsManager = listingsManager;
        _sources = sources;
    }

    /// <summary>
    /// Gets what Sports Hub found and what each league channel shows now.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status.</returns>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> GetStatus(CancellationToken cancellationToken)
    {
        _snapshots.Invalidate();
        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;
        var (playlistUrl, guideUrl) = Links();
        var options = LiveTvOptions();
        return new
        {
            snapshot.Built,
            snapshot.ScheduleGameCount,
            snapshot.GuideProgramCount,
            MatchedGameCount = snapshot.Games.Count,
            PlaylistUrl = playlistUrl,
            GuideUrl = guideUrl,
            TunerAdded = options.TunerHosts.Any(t => IsOurs(t.Url)),
            GuideAdded = options.ListingProviders.Any(p => IsOurs(p.Path)),
            Channels = snapshot.Channels.Select(c =>
            {
                var entry = c.At(now);
                return new
                {
                    c.Name,
                    Now = entry is null ? null : entry.Match.Game.Title,
                    Source = entry?.Match.Primary.ChannelName,
                    Quality = entry is null ? null : _sources.QualityLabel(entry.Match.Primary.ChannelId),
                    Starts = entry?.Start,
                    Games = c.Entries.Count,
                };
            }),
            Games = snapshot.Games.Select(g => new
            {
                League = g.Game.League.DisplayName(),
                g.Game.Title,
                g.Game.Start,
                State = g.Game.State.ToString(),
                g.Game.StatusDetail,
                Channel = g.Primary.ChannelName,
                Airings = g.Airings.Count,
            }),
        };
    }

    /// <summary>
    /// Adds the league channels to Live TV: an M3U tuner and an XMLTV guide that point at Sports Hub. Does
    /// nothing for a part that is already there. Jellyfin restarts its guide refresh afterwards.
    /// </summary>
    /// <returns>What was added.</returns>
    [HttpPost("Setup")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> Setup()
    {
        var options = LiveTvOptions();
        var (playlistUrl, guideUrl) = Links();
        var tuner = options.TunerHosts.FirstOrDefault(t => IsOurs(t.Url));
        var addedTuner = false;
        if (tuner is null)
        {
            // Copy stream settings (user agent etc.) from the existing M3U tuner: the league channels redirect
            // to the same provider's streams.
            var template = options.TunerHosts.FirstOrDefault(t => string.Equals(t.Type, "m3u", StringComparison.OrdinalIgnoreCase));
            var counts = SportsSnapshotService.ChannelCounts(Config());
            tuner = await _tunerHostManager.SaveTunerHost(
                new TunerHostInfo
                {
                    Type = "m3u",
                    Url = playlistUrl,
                    FriendlyName = "Sports Hub league channels",
                    // A stream limit above 0 makes Jellyfin open the stream itself instead of handing apps the link.
                    TunerCount = Math.Max(1, counts.Values.Sum()),
                    AllowStreamSharing = true,
                    AllowHWTranscoding = template?.AllowHWTranscoding ?? true,
                    AllowFmp4TranscodingContainer = template?.AllowFmp4TranscodingContainer ?? false,
                    FallbackMaxStreamingBitrate = template?.FallbackMaxStreamingBitrate ?? 30000000,
                    UserAgent = template?.UserAgent,
                    IgnoreDts = template?.IgnoreDts ?? true,
                    ReadAtNativeFramerate = template?.ReadAtNativeFramerate ?? false,
                },
                false).ConfigureAwait(false);
            addedTuner = true;
        }

        var addedGuide = false;
        if (!options.ListingProviders.Any(p => IsOurs(p.Path)))
        {
            await _listingsManager.SaveListingProvider(
                new ListingsProviderInfo
                {
                    Type = "xmltv",
                    Path = guideUrl,
                    EnableAllTuners = false,
                    EnabledTuners = [tuner.Id],
                },
                false,
                false).ConfigureAwait(false);
            addedGuide = true;
        }

        _snapshots.Invalidate();
        return new { AddedTuner = addedTuner, AddedGuide = addedGuide, TunerId = tuner.Id };
    }

    private static PluginConfiguration Config() => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    private static bool IsOurs(string? url)
        => url is not null && (url.Contains(PlaylistPath, StringComparison.OrdinalIgnoreCase) || url.Contains(GuidePath, StringComparison.OrdinalIgnoreCase));

    private LiveTvOptions LiveTvOptions() => _config.GetConfiguration<LiveTvOptions>("livetv");

    private (string Playlist, string Guide) Links()
    {
        var baseUrl = _appHost.GetApiUrlForLocalAccess(IPAddress.Loopback, false).TrimEnd('/');
        var key = Uri.EscapeDataString(Config().AccessKey);
        return (baseUrl + PlaylistPath + "?key=" + key, baseUrl + GuidePath + "?key=" + key);
    }
}
