using System;
using System.Linq;
using System.Net;
using System.Net.Mime;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Configuration;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Controller;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// The league channels as an M3U playlist, an XMLTV guide and stream links, for Jellyfin's own M3U tuner and
/// XMLTV listings provider. Jellyfin fetches these without signing in, so each link carries the plugin's
/// access key, and stream links answer only this server by default.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("SportsHub/LeagueChannels")]
public class LeagueChannelsController : ControllerBase
{
    private readonly SportsSnapshotService _snapshots;
    private readonly StreamResolver _resolver;
    private readonly SlateVideo _slate;
    private readonly IServerApplicationHost _appHost;
    private readonly ILogger<LeagueChannelsController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LeagueChannelsController"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="slate">The empty-channel video.</param>
    /// <param name="appHost">Instance of the <see cref="IServerApplicationHost"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public LeagueChannelsController(SportsSnapshotService snapshots, StreamResolver resolver, SlateVideo slate, IServerApplicationHost appHost, ILogger<LeagueChannelsController> logger)
    {
        _snapshots = snapshots;
        _resolver = resolver;
        _slate = slate;
        _appHost = appHost;
        _logger = logger;
    }

    /// <summary>
    /// Gets the league channels as an M3U playlist.
    /// </summary>
    /// <param name="key">The access key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The playlist.</returns>
    [HttpGet("playlist.m3u")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetPlaylist([FromQuery] string? key, CancellationToken cancellationToken)
    {
        var config = Config();
        if (!KeyMatches(config, key))
        {
            return NotFound();
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var baseUrl = LocalBaseUrl();
        var m3u = LeagueLineupWriter.WriteM3u(
            snapshot.Channels,
            config.FirstChannelNumber,
            c => baseUrl + "/SportsHub/LeagueChannels/" + c.League.Slug() + "/" + c.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/stream?key=" + Uri.EscapeDataString(config.AccessKey));
        return Content(m3u, "audio/x-mpegurl", Encoding.UTF8);
    }

    /// <summary>
    /// Gets the league channels' guide as XMLTV.
    /// </summary>
    /// <param name="key">The access key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The guide.</returns>
    [HttpGet("guide.xml")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetGuide([FromQuery] string? key, CancellationToken cancellationToken)
    {
        var config = Config();
        if (!KeyMatches(config, key))
        {
            return NotFound();
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;
        var from = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero) - TimeSpan.FromHours(2);
        var xml = LeagueLineupWriter.WriteXmlTv(
            snapshot.Channels,
            from,
            now + SportsSnapshotService.LookAhead,
            SportsSnapshotService.Zone(config),
            m => m.Game.Home.LogoUrl);
        return Content(xml, MediaTypeNames.Application.Xml, Encoding.UTF8);
    }

    /// <summary>
    /// Redirects to the stream of the game a league channel shows right now.
    /// </summary>
    /// <param name="league">The league slug, such as "nba".</param>
    /// <param name="number">The channel number within the league.</param>
    /// <param name="key">The access key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A redirect, or a "no game on" video when nothing is on.</returns>
    [HttpGet("{league}/{number:int}/stream")]
    [HttpHead("{league}/{number:int}/stream")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetStream([FromRoute] string league, [FromRoute] int number, [FromQuery] string? key, CancellationToken cancellationToken)
    {
        var config = Config();
        if (!KeyMatches(config, key) || (config.StreamLinksLocalOnly && !IsFromThisServer(HttpContext)))
        {
            return NotFound();
        }

        if (!LeagueInfo.TryParseSlug(league, out var parsed))
        {
            return NotFound();
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var channel = snapshot.Channels.FirstOrDefault(c => c.League == parsed && c.Number == number);
        var entry = channel?.At(DateTimeOffset.UtcNow);
        if (channel is null || entry is null)
        {
            return await Slate(cancellationToken).ConfigureAwait(false);
        }

        var resolved = await _resolver.ResolveAsync(entry, cancellationToken).ConfigureAwait(false);
        if (resolved is null)
        {
            _logger.LogWarning("Sports Hub: {Channel} has no playable channel for {Game}", channel.Name, entry.Match.Game.Title);
            return await Slate(cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation("Sports Hub: {Channel} -> {Game} on {Source}", channel.Name, entry.Match.Game.Title, resolved.Value.Airing.ChannelName);
        return Redirect(resolved.Value.Url);
    }

    /// <summary>
    /// Gets whether a request comes from this machine (Jellyfin's own tuner fetching the stream).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Whether the caller is local.</returns>
    internal static bool IsFromThisServer(HttpContext context)
    {
        var remote = context.Connection.RemoteIpAddress;
        if (remote is null)
        {
            return false;
        }

        if (remote.IsIPv4MappedToIPv6)
        {
            remote = remote.MapToIPv4();
        }

        return IPAddress.IsLoopback(remote) || remote.Equals(context.Connection.LocalIpAddress);
    }

    private async Task<ActionResult> Slate(CancellationToken cancellationToken)
    {
        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "video/mp2t";
        if (!HttpMethods.IsHead(Request.Method))
        {
            await _slate.CopyToAsync(Response.Body, cancellationToken).ConfigureAwait(false);
        }

        return new EmptyResult();
    }

    private static PluginConfiguration Config() => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    private static bool KeyMatches(PluginConfiguration config, string? key)
    {
        if (string.IsNullOrEmpty(config.AccessKey) || string.IsNullOrEmpty(key))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(config.AccessKey), Encoding.UTF8.GetBytes(key));
    }

    private string LocalBaseUrl() => _appHost.GetApiUrlForLocalAccess(IPAddress.Loopback, false).TrimEnd('/');
}
