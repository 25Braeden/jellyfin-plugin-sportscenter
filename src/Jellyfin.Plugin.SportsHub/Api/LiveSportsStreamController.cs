using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// The stream behind a game in the Live Sports library. Only Jellyfin itself opens these links, while it plays a game
/// for a user that <see cref="LiveSportsFilter"/> let through, so the provider's address stays on the server.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("SportsHub/LiveSports")]
public class LiveSportsStreamController : ControllerBase
{
    /// <summary>The path of the stream link.</summary>
    internal const string StreamPath = "/SportsHub/LiveSports/stream?ticket=";

    private readonly StreamTickets _tickets;
    private readonly SportsSnapshotService _snapshots;
    private readonly UserChannelAccess _access;
    private readonly StreamOpener _opener;
    private readonly StreamActivity _activity;
    private readonly ILogger<LiveSportsStreamController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSportsStreamController"/> class.
    /// </summary>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="opener">The stream opener.</param>
    /// <param name="activity">The viewer activity.</param>
    /// <param name="logger">The logger.</param>
    public LiveSportsStreamController(StreamTickets tickets, SportsSnapshotService snapshots, UserChannelAccess access, StreamOpener opener, StreamActivity activity, ILogger<LiveSportsStreamController> logger)
    {
        _tickets = tickets;
        _snapshots = snapshots;
        _access = access;
        _opener = opener;
        _activity = activity;
        _logger = logger;
    }

    /// <summary>
    /// Sends Jellyfin the stream of the channel a ticket names, or of the best working one when it names none.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stream, or a redirect when it is a playlist.</returns>
    [HttpGet("stream")]
    [HttpHead("stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult> GetStream([FromQuery] string? ticket, CancellationToken cancellationToken)
    {
        if (!LocalRequests.IsFromThisServer(HttpContext) || LocalRequests.IsForwarded(HttpContext)
            || _tickets.Read(ticket) is not { } named
            || GameKey.Parse(named.ExternalId) is not { Group: { } group } key
            || _access.UserIn(group) is not { } user)
        {
            return NotFound();
        }

        var allowed = _access.VisibleChannelIds(user);
        if (named.ChannelId.Length > 0)
        {
            if (!allowed.Contains(named.ChannelId))
            {
                return NotFound();
            }

            // The viewer chose this channel, so no other is tried.
            allowed = new HashSet<string>(StringComparer.Ordinal) { named.ChannelId };
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        if (snapshot.Games.FirstOrDefault(key.Names) is not { } match || !match.Airings.Any(a => allowed.Contains(a.ChannelId)))
        {
            return NotFound();
        }

        if (HttpMethods.IsHead(Request.Method))
        {
            Response.ContentType = "video/mp2t";
            return Ok();
        }

        using var watching = _activity.Watching();
        using var stream = await _opener.OpenAsync(match, allowed, cancellationToken).ConfigureAwait(false);
        if (stream is null)
        {
            _logger.LogWarning("Sports Hub: no working channel for {Game}", match.Game.Title);
            return StatusCode(StatusCodes.Status502BadGateway);
        }

        _logger.LogInformation("Sports Hub: Live Sports -> {Game} on {Source}", match.Game.Title, stream.Airing.ChannelName);
        return await StreamRelay.SendAsync(Response, stream, cancellationToken).ConfigureAwait(false);
    }
}
