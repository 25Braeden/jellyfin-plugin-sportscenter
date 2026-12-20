using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Search;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// Guards the games of the Live Sports library. Jellyfin has no access rule for a plugin's items: it streams them to
/// anyone who knows the id, signed in or not, and sends their stream address to the app. So every request is checked:
/// one that names a game needs a signed-in user of the game's access group, lists leave out other groups' games, and
/// stream addresses are removed from answers.
/// </summary>
public sealed class LiveSportsFilter : IAsyncActionFilter
{
    private const string UserIdClaim = "Jellyfin-UserId";
    private const string ApiKeyClaim = "Jellyfin-IsApiKey";

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly UserChannelAccess _access;
    private readonly SportsSnapshotService _snapshots;
    private readonly GameSources _sources;
    private readonly ILogger<LiveSportsFilter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSportsFilter"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="sources">The game sources.</param>
    /// <param name="logger">The logger.</param>
    public LiveSportsFilter(ILibraryManager libraryManager, IUserManager userManager, UserChannelAccess access, SportsSnapshotService snapshots, GameSources sources, ILogger<LiveSportsFilter> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _access = access;
        _snapshots = snapshots;
        _sources = sources;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var action = context.ActionDescriptor as ControllerActionDescriptor;
        var (signedIn, user, exempt) = Caller(context.HttpContext.User);
        var games = GamesNamed(context.ActionArguments);

        // A list of ids is a list: games of others are left out of the answer instead.
        if (games.Count > 0 && !exempt && !IsList(action) && !IsOpen(action, signedIn) && !games.All(g => MayPlay(user, g)))
        {
            _logger.LogInformation("Sports Hub: refused {Action} of a Live Sports game for {User}", action?.ActionName, user?.Username ?? "someone not signed in");
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
            return;
        }

        var page = IsLiveSports(context.ActionArguments) ? Page.Take(context.ActionArguments) : null;
        var executed = await next().ConfigureAwait(false);
        if (executed.Exception is null && executed.Result is ObjectResult { Value: { } value } result)
        {
            var viewer = context.ActionArguments.TryGetValue("userId", out var asked) && asked is Guid id && id != Guid.Empty ? _userManager.GetUserById(id) : user;
            result.Value = await CleanAsync(value, viewer, exempt && viewer is null, games.Count > 0, page, context.HttpContext.RequestAborted).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Gets whether an action only serves pictures, or pieces of a stream that is already running: some players fetch
    /// those without signing in, and their random file name is the secret (LiveTvAccess does the same for channels).
    /// </summary>
    private static bool IsOpen(ControllerActionDescriptor? action, bool signedIn)
        => action?.ControllerName == "Image" || (action?.ControllerName == "HlsSegment" && !signedIn);

    private static bool IsList(ControllerActionDescriptor? action)
        => action is { ControllerName: "Items", ActionName: "GetItems" or "GetItemsByUserIdLegacy" };

    private static IEnumerable<Guid> Ids(object? value, bool lookInside)
    {
        switch (value)
        {
            case null:
                break;
            case Guid id:
                yield return id;
                break;
            case string text:
                if (Guid.TryParse(text, out var parsed))
                {
                    yield return parsed;
                }

                break;
            case IEnumerable list:
                foreach (var id in list.Cast<object?>().SelectMany(v => Ids(v, false)))
                {
                    yield return id;
                }

                break;
            default:
                // A request body, such as the one that opens a stream.
                if (lookInside && value.GetType().Namespace?.StartsWith("System", StringComparison.Ordinal) != true)
                {
                    foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (property.CanRead && property.GetIndexParameters().Length == 0 && property.Name.Contains("Id", StringComparison.Ordinal))
                        {
                            foreach (var id in Ids(property.GetValue(value), false))
                            {
                                yield return id;
                            }
                        }
                    }
                }

                break;
        }
    }

    private static MediaSourceInfo WithoutAddress(MediaSourceInfo source)
    {
        // Sources in answers are Jellyfin's own copies (MediaInfoHelper.GetPlaybackInfo), so they can be changed.
        source.Path = null;
        source.EncoderPath = null;
        source.RequiredHttpHeaders = new Dictionary<string, string>();
        return source;
    }

    private (bool SignedIn, User? User, bool Exempt) Caller(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return (false, null, false);
        }

        var user = Guid.TryParse(principal.FindFirstValue(UserIdClaim), out var id) && id != Guid.Empty ? _userManager.GetUserById(id) : null;
        var apiKey = bool.TryParse(principal.FindFirstValue(ApiKeyClaim), out var isKey) && isKey;
        return (true, user, apiKey || user?.HasPermission(PermissionKind.IsAdministrator) == true);
    }

    private List<GameKey> GamesNamed(IDictionary<string, object?> arguments)
        => arguments.Values
            .SelectMany(v => Ids(v, true))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(Game)
            .OfType<GameKey>()
            .ToList();

    private GameKey? Game(Guid id)
        => _libraryManager.GetItemById(id) is Video item && item.ChannelId == _access.LibraryItemId ? GameKey.Parse(item.ExternalId) : null;

    private bool MayPlay(User? user, GameKey game)
        => user is not null && game.Group is not null && _access.GroupOf(user) == game.Group && _access.LibraryId(user) is not null;

    /// <summary>
    /// Gets whether a list is of the Live Sports library or one of its folders.
    /// </summary>
    private bool IsLiveSports(IDictionary<string, object?> arguments)
        => new[] { "channelId", "parentId" }.Any(name => arguments.TryGetValue(name, out var value) && value is Guid id && id != Guid.Empty
            && (id == _access.LibraryItemId || _libraryManager.GetItemById(id)?.ChannelId == _access.LibraryItemId));

    private async Task<object> CleanAsync(object value, User? viewer, bool seesAll, bool aboutGame, Page? page, CancellationToken cancellationToken)
    {
        switch (value)
        {
            case PlaybackInfoResponse info when aboutGame:
                info.MediaSources = [.. info.MediaSources.Select(WithoutAddress)];
                return info;
            case BaseItemDto item when IsOurs(item.ChannelId):
                // Jellyfin only knows an item's sources once it plays. Apps that let people choose a version read them here.
                if (Game(item.Id) is not null
                    && await _sources.GetAsync(_libraryManager.GetItemById(item.Id)?.ExternalId, cancellationToken).ConfigureAwait(false) is { Count: > 1 } choices)
                {
                    item.MediaSources = [.. choices];
                    item.MediaSourceCount = choices.Count;
                }

                return WithoutSources(item);
            case QueryResult<BaseItemDto> list when page is not null || list.Items.Any(i => IsOurs(i.ChannelId)):
                var shown = await ShownAsync(list.Items, viewer, seesAll, cancellationToken).ConfigureAwait(false);
                var total = list.TotalRecordCount == 0 ? 0 : Math.Max(shown.Count, list.TotalRecordCount - (list.Items.Count - shown.Count));
                return page is null
                    ? new QueryResult<BaseItemDto>(list.StartIndex, total, shown)
                    : new QueryResult<BaseItemDto>(page.Start, total, page.Of(shown));
            case IEnumerable<BaseItemDto> items when items.Any(i => IsOurs(i.ChannelId)):
                return await ShownAsync(items, viewer, seesAll, cancellationToken).ConfigureAwait(false);
            case SearchHintResult hints when hints.SearchHints.Any(h => IsOurs(h.ChannelId)):
                var group = viewer is null ? null : _access.GroupOf(viewer);
                var found = hints.SearchHints.Where(h => !IsOurs(h.ChannelId) || seesAll || Game(h.Id) is not { } g || (group is not null && g.Group == group)).ToList();
                return new SearchHintResult(found, Math.Max(found.Count, hints.TotalRecordCount - (hints.SearchHints.Count - found.Count)));
            case IEnumerable<SessionInfoDto> sessions:
                foreach (var playing in sessions.Select(s => s.NowPlayingItem).Where(i => i is not null && IsOurs(i.ChannelId)))
                {
                    WithoutSources(playing!);
                }

                return value;
            default:
                return value;
        }
    }

    private bool IsOurs(Guid? channelId) => channelId is { } id && id == _access.LibraryItemId;

    private static BaseItemDto WithoutSources(BaseItemDto item)
    {
        item.Path = null;
        if (item.MediaSources is { } sources)
        {
            item.MediaSources = [.. sources.Select(WithoutAddress)];
        }

        return item;
    }

    /// <summary>
    /// Leaves out other groups' games and folders of leagues the viewer has no game of.
    /// </summary>
    private async Task<List<BaseItemDto>> ShownAsync(IEnumerable<BaseItemDto> items, User? viewer, bool seesAll, CancellationToken cancellationToken)
    {
        var group = viewer is null ? null : _access.GroupOf(viewer);
        IReadOnlySet<string>? leagues = null;
        var shown = new List<BaseItemDto>();
        foreach (var item in items)
        {
            if (IsOurs(item.ChannelId))
            {
                WithoutSources(item);
                if (!seesAll)
                {
                    var externalId = _libraryManager.GetItemById(item.Id)?.ExternalId;
                    if (GameKey.Parse(externalId) is { } game && (group is null || game.Group != group))
                    {
                        continue;
                    }

                    if (LiveSportsChannel.LeagueOfFolder(externalId) is { } league)
                    {
                        leagues ??= await LeaguesAsync(viewer, cancellationToken).ConfigureAwait(false);
                        if (!leagues.Contains(league))
                        {
                            continue;
                        }
                    }
                }
            }

            shown.Add(item);
        }

        return shown;
    }

    private async Task<IReadOnlySet<string>> LeaguesAsync(User? viewer, CancellationToken cancellationToken)
    {
        if (viewer is null)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        return LiveSportsChannel.Watchable(snapshot, _access.VisibleChannelIds(viewer)).Select(m => m.Game.League.Slug()).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The part of a list an app asked for. It is cut after other groups' games are left out, so pages stay full.
    /// </summary>
    private sealed record Page(int Start, int? Limit)
    {
        public static Page Take(IDictionary<string, object?> arguments)
        {
            int? Remove(string name)
            {
                if (!arguments.TryGetValue(name, out var value) || value is not int number)
                {
                    return null;
                }

                arguments[name] = null;
                return number;
            }

            return new Page(Math.Max(Remove("startIndex") ?? 0, 0), Remove("limit"));
        }

        public IReadOnlyList<BaseItemDto> Of(List<BaseItemDto> items)
            => [.. items.Skip(Start).Take(Limit is > 0 ? Limit.Value : int.MaxValue)];
    }
}
