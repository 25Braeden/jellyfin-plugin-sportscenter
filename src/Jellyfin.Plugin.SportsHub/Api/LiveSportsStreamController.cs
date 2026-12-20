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
    private readonly StreamResolver _resolver;
    private readonly ILogger<LiveSportsStreamController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSportsStreamController"/> class.
    /// </summary>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="logger">The logger.</param>
    public LiveSportsStreamController(StreamTickets tickets, SportsSnapshotService snapshots, UserChannelAccess access, StreamResolver resolver, ILogger<LiveSportsStreamController> logger)
    {
        _tickets = tickets;
        _snapshots = snapshots;
        _access = access;
        _resolver = resolver;
        _logger = logger;
    }

    /// <summary>
    /// Redirects Jellyfin to the channel a ticket names.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A redirect.</returns>
    [HttpGet("stream")]
    [HttpHead("stream")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetStream([FromQuery] string? ticket, CancellationToken cancellationToken)
    {
        if (!LocalRequests.IsFromThisServer(HttpContext) || LocalRequests.IsForwarded(HttpContext)
            || _tickets.Read(ticket) is not { } named
            || GameKey.Parse(named.ExternalId) is not { Group: { } group } key
            || _access.UserIn(group) is not { } user
            || !_access.VisibleChannelIds(user).Contains(named.ChannelId))
        {
            return NotFound();
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var match = snapshot.Games.FirstOrDefault(key.Names);
        var found = match is null
            ? null
            : await _resolver.ResolveSourceAsync(match, new HashSet<string>(StringComparer.Ordinal) { named.ChannelId }, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return NotFound();
        }

        _logger.LogInformation("Sports Hub: Live Sports -> {Game} on {Source}", match!.Game.Title, found.Value.Airing.ChannelName);

        // Not Redirect(): ASP.NET logs the address it redirects to.
        Response.Headers.Location = found.Value.Source.Path;
        return StatusCode(StatusCodes.Status302Found);
    }
}
