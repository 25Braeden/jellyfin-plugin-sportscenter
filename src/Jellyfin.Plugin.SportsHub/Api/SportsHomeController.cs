using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// The Sports home page for the Jellyfin website and desktop apps, and the data behind it.
/// </summary>
[ApiController]
[Route("SportsHub")]
public class SportsHomeController : ControllerBase
{
    // Jellyfin.Api.Constants.InternalClaimTypes.UserId.
    private const string UserIdClaim = "Jellyfin-UserId";

    private readonly SportsSnapshotService _snapshots;
    private readonly UserChannelAccess _access;
    private readonly IUserManager _userManager;
    private readonly GameSources _sources;
    private readonly GameItems _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="SportsHomeController"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="sources">The game sources.</param>
    /// <param name="items">The game items.</param>
    public SportsHomeController(SportsSnapshotService snapshots, UserChannelAccess access, IUserManager userManager, GameSources sources, GameItems items)
    {
        _snapshots = snapshots;
        _access = access;
        _userManager = userManager;
        _sources = sources;
        _items = items;
    }

    /// <summary>
    /// Gets the Sports home page. The page signs in with the Jellyfin website's saved login on the same server.
    /// </summary>
    /// <returns>The page.</returns>
    [HttpGet("Web")]
    [AllowAnonymous]
    [Produces(MediaTypeNames.Text.Html)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetPage()
    {
        var stream = typeof(SportsHomeController).Assembly.GetManifestResourceStream("Jellyfin.Plugin.SportsHub.Web.sports.html");
        if (stream is null)
        {
            return NotFound();
        }

        using var reader = new StreamReader(stream);
        return Content(reader.ReadToEnd(), MediaTypeNames.Text.Html);
    }

    /// <summary>
    /// Gets the script that puts the sports design inside Jellyfin's web app. It holds no data; the games come from
    /// <see cref="GetHome"/>, which needs a login.
    /// </summary>
    /// <returns>The script.</returns>
    [HttpGet("Web/client.js")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetClientScript()
    {
        // The page asks for it with a version that changes with its content.
        Response.Headers.CacheControl = "public, max-age=604800";
        return File(WebClientFilter.OpenScript(), "text/javascript; charset=utf-8");
    }

    /// <summary>
    /// Gets the games the signed-in user can watch: a featured game, live games by league and games starting soon.
    /// Only channels the user may see are offered.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The home page data.</returns>
    [HttpGet("Home")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SportsHome>> GetHome(CancellationToken cancellationToken)
    {
        var claim = User.FindFirst(UserIdClaim)?.Value;
        var user = Guid.TryParse(claim, out var userId) && userId != Guid.Empty ? _userManager.GetUserById(userId) : null;
        if (user is null)
        {
            return Forbid();
        }

        var visible = _access.VisibleChannelIds(user);
        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;

        var favorites = new FavoriteTeams(Plugin.Instance?.Configuration.FavoriteTeams);
        var group = _access.GroupOf(user);
        var games = new List<HomeGame>();
        foreach (var match in snapshot.Games)
        {
            var airing = match.Airings.FirstOrDefault(a => visible.Contains(a.ChannelId));
            if (airing is null || match.Game.State == GameState.Final || match.Game.Start > now + TimeSpan.FromHours(12))
            {
                continue;
            }

            var isLive = match.Game.State == GameState.Live;
            var offered = isLive ? _sources.Choices(match, visible) : [];
            var labels = ChannelLabel.ForList([.. offered.Select(a => a.ChannelName)]);
            HomeSource[] choices = [.. offered.Select((a, i) => new HomeSource(a.ChannelId, labels[i], _sources.QualityLabel(a.ChannelId)))];
            var leagueChannel = snapshot.Channels.FirstOrDefault(c => c.At(now)?.Match.Game.Id == match.Game.Id);
            var game = HomeGame.From(match, airing, match.Airings.Count, leagueChannel?.Name, isLive ? _items.Find(match, group) : null, choices);
            game.Favorite = favorites.Includes(match.Game);
            games.Add(game);
        }

        if (games.Any(g => g.State == "Live" && g.GameItemId is null))
        {
            _items.MakeSoon();
        }

        var live = games.Where(g => g.State == "Live").ToList();
        // A favorite team's live game comes first; otherwise the live game on the most channels (usually the biggest).
        var featured = live.OrderByDescending(g => g.Favorite).ThenByDescending(g => g.Airings).ThenBy(g => g.Start).FirstOrDefault()
            ?? games.OrderByDescending(g => g.Favorite).ThenBy(g => g.Start).FirstOrDefault();

        return new SportsHome
        {
            Generated = now,
            Featured = featured,
            LibraryId = _access.LibraryId(user),
            Live = LeagueInfo.All
                .Select(l => new LeagueRow(l.DisplayName(), live.Where(g => g.League == l.DisplayName()).OrderBy(g => g.Start).ToList()))
                .Where(r => r.Games.Count > 0)
                .ToList(),
            StartingSoon = games.Where(g => g.State == "Scheduled").OrderBy(g => g.Start).Take(20).ToList(),
        };
    }
}
