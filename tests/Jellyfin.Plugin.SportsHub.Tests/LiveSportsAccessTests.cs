using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SportsHub.Api;
using Jellyfin.Plugin.SportsHub.Services;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SportsHub.Core;
using Xunit;

namespace Jellyfin.Plugin.SportsHub.Tests;

/// <summary>
/// A may see the sports channel, A2 has the same access as A, B's blocked tags hide it. The provider's address holds a password.
/// </summary>
public sealed class LiveSportsAccessTests : IDisposable
{
    private const string Secret = "http://provider.example/live/user/hunter2/1.ts";

    private static readonly Guid _library = Guid.NewGuid();
    private static readonly Guid _channel = Guid.NewGuid();

    private readonly string _folder = Directory.CreateTempSubdirectory("sportshub-tests").FullName;
    private readonly Dictionary<Guid, BaseItem> _items = [];
    private readonly User _a = NewUser("A");
    private readonly User _a2 = NewUser("A2");
    private readonly User _b = NewUser("B", "sports");
    private readonly User _admin = NewUser("admin");
    private readonly UserChannelAccess _access;
    private readonly SportsSnapshotService _snapshots;
    private readonly StreamTickets _tickets = new();
    private readonly StreamResolver _resolver;
    private readonly TileService _tiles;
    private readonly LiveSportsChannel _live;
    private readonly LiveSportsFilter _filter;

    public LiveSportsAccessTests()
    {
        _admin.SetPermission(PermissionKind.IsAdministrator, true);
        var users = new[] { _a, _a2, _b, _admin };
        var userManager = new Mock<IUserManager>();
        userManager.Setup(m => m.GetUsers()).Returns(users);
        userManager.Setup(m => m.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => users.FirstOrDefault(u => u.Id == id));

        _items[_library] = new Channel { Id = _library, Name = LiveSportsChannel.LibraryName };
        _items[_channel] = new LiveTvChannel { Id = _channel, Name = "ESPN", ExternalId = "m3u_1" };
        var library = new Mock<ILibraryManager>();
        library.Setup(m => m.GetNewItemId(It.IsAny<string>(), typeof(Channel))).Returns(_library);
        library.Setup(m => m.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.GetValueOrDefault(id));
        library.Setup(m => m.GetItemIds(It.IsAny<InternalItemsQuery>())).Returns((InternalItemsQuery q) =>
            q.IncludeItemTypes.Contains(BaseItemKind.LiveTvChannel) && !q.ExcludeInheritedTags.Contains("sports") ? [_channel] : []);

        var host = new Mock<ITunerHost>();
        host.Setup(h => h.GetChannelStreamMediaSources("m3u_1", It.IsAny<CancellationToken>())).ReturnsAsync([new MediaSourceInfo { Path = Secret }]);
        var tuners = new Mock<ITunerHostManager>();
        tuners.Setup(t => t.TunerHosts).Returns([host.Object]);
        var app = new Mock<IServerApplicationHost>();
        app.Setup(h => h.GetApiUrlForLocalAccess(It.IsAny<IPAddress>(), It.IsAny<bool>())).Returns("http://127.0.0.1:8096/");
        var paths = new Mock<IApplicationPaths>();
        paths.Setup(p => p.CachePath).Returns(_folder);
        paths.Setup(p => p.DataPath).Returns(_folder);

        _access = new UserChannelAccess(library.Object, userManager.Object);
        _snapshots = new SportsSnapshotService(null!, null!, NullLogger<SportsSnapshotService>.Instance);
        _resolver = new StreamResolver(library.Object, tuners.Object, NullLogger<StreamResolver>.Instance);
        var web = new Mock<IHttpClientFactory>();
        web.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(new Offline()));
        _tiles = new TileService(web.Object, paths.Object, NullLogger<TileService>.Instance);
        _live = new LiveSportsChannel(_snapshots, _access, _resolver, userManager.Object, library.Object, _tiles, _tickets, app.Object, NullLogger<LiveSportsChannel>.Instance);
        _filter = new LiveSportsFilter(library.Object, userManager.Object, _access, _snapshots, NullLogger<LiveSportsFilter>.Instance);

        var now = DateTimeOffset.UtcNow;
        var game = new ScheduledGame
        {
            Id = "401", League = League.Nba, Start = now.AddHours(-1), State = GameState.Live, Away = new TeamInfo { Nickname = "Lakers" }, Home = new TeamInfo { Nickname = "Suns" },
        };
        var airing = new GuideProgram { Id = "p", ChannelId = _channel.ToString("N"), ChannelName = "ESPN", Title = "NBA", Start = now.AddHours(-1), End = now.AddHours(2) };
        _snapshots.Use(new SportsSnapshot(now, [new MatchedGame(game, [airing], 1)], [], 1, 1));
    }

    private string GameId => new GameKey("nba", "401", "live", _access.GroupOf(_a)).ToString();

    public void Dispose()
    {
        _snapshots.Dispose();
        _tiles.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void Same_rules_mean_same_group()
    {
        Assert.Equal(_access.GroupOf(_a), _access.GroupOf(_a2));
        Assert.NotEqual(_access.GroupOf(_a), _access.GroupOf(_b));
        _a2.SetPermission(PermissionKind.EnableLiveTvAccess, false);
        Assert.Null(_access.GroupOf(_a2));
    }

    [Fact]
    public async Task The_library_lists_the_same_items_whoever_asks()
    {
        var lists = new List<string>();
        foreach (var user in new[] { _a, _b, _admin })
        {
            foreach (var folder in new[] { null, "folder|live", "folder|nba" })
            {
                var result = await _live.GetChannelItems(new InternalChannelItemQuery { UserId = user.Id, FolderId = folder }, CancellationToken.None);
                lists.Add(user.Username + folder + "=" + string.Join(',', result.Items.Select(i => i.Id)));
            }
        }

        Assert.Equal(lists.Take(3).Select(l => l["A".Length..]), lists.Skip(3).Take(3).Select(l => l["B".Length..]));
        Assert.Equal(lists.Take(3).Select(l => l["A".Length..]), lists.Skip(6).Select(l => l["admin".Length..]));
        Assert.Contains(GameId, lists[1], StringComparison.Ordinal);
        Assert.Equal(_live.GetCacheKey(_a.Id.ToString("N")), _live.GetCacheKey(_b.Id.ToString("N")));
    }

    [Fact]
    public async Task The_source_is_an_internal_link_without_the_providers_address()
    {
        var source = Assert.Single(await _live.GetChannelItemMediaInfo(GameId, CancellationToken.None));
        Assert.StartsWith("http://127.0.0.1:8096/SportsHub/LiveSports/stream?ticket=", source.Path, StringComparison.Ordinal);
        Assert.DoesNotContain("provider.example", System.Text.Json.JsonSerializer.Serialize(source), StringComparison.Ordinal);
        Assert.False(source.SupportsDirectPlay);
    }

    [Fact]
    public async Task No_source_for_old_items_or_a_group_without_the_channel()
    {
        Assert.Empty(await _live.GetChannelItemMediaInfo("game|nba|401|live", CancellationToken.None));
        Assert.Empty(await _live.GetChannelItemMediaInfo("game|nba|401|live|" + _access.GroupOf(_b), CancellationToken.None));
        Assert.Empty(await _live.GetChannelItemMediaInfo("game|nba|401|live|nobody", CancellationToken.None));
    }

    [Theory]
    [InlineData("127.0.0.1", null, 302)]
    [InlineData("127.0.0.1", "X-Forwarded-For", 404)]
    [InlineData("203.0.113.9", null, 404)]
    public async Task The_internal_link_answers_only_this_server(string from, string? header, int expected)
    {
        var (status, location) = await Open(_tickets.Create(GameId, _channel.ToString("N")), from, header);
        Assert.Equal(expected, status);
        Assert.Equal(expected == 302 ? Secret : string.Empty, location);
    }

    [Fact]
    public async Task The_internal_link_checks_access_again()
    {
        var channel = _channel.ToString("N");
        Assert.Equal(404, (await Open("x.y", "127.0.0.1", null)).Status);
        Assert.Equal(404, (await Open(_tickets.Create("game|nba|401|live|" + _access.GroupOf(_b), channel), "127.0.0.1", null)).Status);
        Assert.Equal(404, (await Open(_tickets.Create(GameId, Guid.NewGuid().ToString("N")), "127.0.0.1", null)).Status);
    }

    [Theory]
    [InlineData("nobody", "Videos", "GetVideoStream", true)]
    [InlineData("B", "Videos", "GetVideoStream", true)]
    [InlineData("B", "MediaInfo", "GetPostedPlaybackInfo", true)]
    [InlineData("B", "UserLibrary", "GetItem", true)]
    [InlineData("B", "HlsSegment", "GetHlsVideoSegmentLegacy", true)]
    [InlineData("A", "Videos", "GetVideoStream", false)]
    [InlineData("A2", "Videos", "GetVideoStream", false)]
    [InlineData("admin", "Videos", "GetVideoStream", false)]
    [InlineData("key", "Videos", "GetVideoStream", false)]
    [InlineData("nobody", "Image", "GetItemImage", false)]
    [InlineData("nobody", "HlsSegment", "GetHlsVideoSegmentLegacy", false)]
    public async Task Playing_needs_a_signed_in_user_of_the_games_group(string who, string controller, string action, bool refused)
    {
        var game = AddGame(GameId);
        var (result, ran) = await Call(who, controller, action, new() { ["itemId"] = game }, new OkResult());
        Assert.Equal(!refused, ran);
        Assert.Equal(refused ? 403 : 200, Assert.IsAssignableFrom<StatusCodeResult>(result).StatusCode);
    }

    [Fact]
    public async Task A_game_named_in_text_or_a_body_counts_too()
    {
        var game = AddGame(GameId);
        Assert.False((await Call("B", "Videos", "GetVideoStream", new() { ["itemId"] = Guid.NewGuid(), ["mediaSourceId"] = game.ToString("N") }, new OkResult())).Ran);
        Assert.False((await Call("B", "MediaInfo", "OpenLiveStream", new() { ["body"] = new Body { ItemId = game } }, new OkResult())).Ran);
    }

    [Fact]
    public async Task Nobody_may_play_an_item_from_before_the_update()
        => Assert.False((await Call("A", "Videos", "GetVideoStream", new() { ["itemId"] = AddGame("game|nba|401|live") }, new OkResult())).Ran);

    [Fact]
    public async Task A_user_who_loses_the_channel_loses_the_game()
    {
        var game = AddGame(GameId);
        _a.SetPreference(PreferenceKind.BlockedTags, ["sports"]);
        Assert.False((await Call("A", "Videos", "GetVideoStream", new() { ["itemId"] = game }, new OkResult())).Ran);
    }

    [Fact]
    public async Task Other_requests_are_left_alone()
    {
        var movie = Guid.NewGuid();
        _items[movie] = new Video { Id = movie };
        var source = new MediaSourceInfo { Path = "/media/movie.mkv" };
        var (result, ran) = await Call("B", "MediaInfo", "GetPlaybackInfo", new() { ["itemId"] = movie }, new ObjectResult(new PlaybackInfoResponse { MediaSources = [source] }));
        Assert.True(ran);
        Assert.Equal("/media/movie.mkv", Assert.Single(((PlaybackInfoResponse)((ObjectResult)result!).Value!).MediaSources).Path);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("admin")]
    public async Task Playback_info_has_no_address(string who)
    {
        var source = new MediaSourceInfo { Path = Secret, EncoderPath = Secret, RequiredHttpHeaders = new() { ["Referer"] = Secret } };
        var (result, _) = await Call(who, "MediaInfo", "GetPlaybackInfo", new() { ["itemId"] = AddGame(GameId) }, new ObjectResult(new PlaybackInfoResponse { MediaSources = [source] }));
        Assert.DoesNotContain("provider.example", System.Text.Json.JsonSerializer.Serialize(((ObjectResult)result!).Value), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("A", 1)]
    [InlineData("A2", 1)]
    [InlineData("B", 0)]
    [InlineData("admin", 1)]
    public async Task Lists_show_each_user_their_own_games(string who, int expected)
    {
        var dto = Dto(AddGame(GameId));
        dto.MediaSources = [new MediaSourceInfo { Path = Secret }];
        var (result, _) = await Call(who, "Channels", "GetChannelItems", new() { ["channelId"] = _library }, new ObjectResult(new QueryResult<BaseItemDto>(0, 1, [dto])));
        var list = (QueryResult<BaseItemDto>)((ObjectResult)result!).Value!;
        Assert.Equal((expected, expected), (list.Items.Count, list.TotalRecordCount));
        Assert.DoesNotContain("provider.example", System.Text.Json.JsonSerializer.Serialize(list), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pages_stay_full_when_other_groups_games_are_left_out()
    {
        var other = "game|nba|{0}|live|" + _access.GroupOf(_b);
        var mine = "game|nba|{0}|live|" + _access.GroupOf(_a);
        var all = Enumerable.Range(0, 6).Select(i => Dto(AddGame(string.Format(CultureInfo.InvariantCulture, i % 2 == 0 ? other : mine, i)))).ToList();
        var arguments = new Dictionary<string, object?> { ["channelId"] = _library, ["startIndex"] = 1, ["limit"] = 2 };
        var (result, _) = await Call("A", "Channels", "GetChannelItems", arguments, new ObjectResult(new QueryResult<BaseItemDto>(0, 6, all)));
        var list = (QueryResult<BaseItemDto>)((ObjectResult)result!).Value!;
        Assert.Equal([all[3].Id, all[5].Id], list.Items.Select(i => i.Id));
        Assert.Equal((1, 3), (list.StartIndex, list.TotalRecordCount));
        Assert.Null(arguments["limit"]);
    }

    [Theory]
    [InlineData("A", 2)]
    [InlineData("B", 1)]
    public async Task League_folders_show_only_with_a_game_to_watch(string who, int expected)
    {
        var folders = new[] { Dto(AddItem(new Folder(), "folder|live")), Dto(AddItem(new Folder(), "folder|nba")) };
        var (result, _) = await Call(who, "Channels", "GetChannelItems", new() { ["channelId"] = _library }, new ObjectResult(new QueryResult<BaseItemDto>(0, 2, folders)));
        Assert.Equal(expected, ((QueryResult<BaseItemDto>)((ObjectResult)result!).Value!).Items.Count);
    }

    private static User NewUser(string name, params string[] blockedTags)
    {
        var user = new User(name, "auth", "reset");
        user.AddDefaultPermissions();
        user.AddDefaultPreferences();
        user.SetPermission(PermissionKind.EnableLiveTvAccess, true);
        user.SetPermission(PermissionKind.EnableAllChannels, true);
        user.SetPreference(PreferenceKind.BlockedTags, blockedTags);
        return user;
    }

    private static BaseItemDto Dto(Guid id) => new() { Id = id, ChannelId = _library };

    private Guid AddGame(string externalId) => AddItem(new Video(), externalId);

    private Guid AddItem(BaseItem item, string externalId)
    {
        item.Id = Guid.NewGuid();
        item.ChannelId = _library;
        item.ExternalId = externalId;
        _items[item.Id] = item;
        return item.Id;
    }

    private async Task<(int Status, string Location)> Open(string ticket, string from, string? header)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(from);
        context.Connection.LocalIpAddress = IPAddress.Parse("192.0.2.1");
        if (header is not null)
        {
            context.Request.Headers[header] = "203.0.113.9";
        }

        var controller = new LiveSportsStreamController(_tickets, _snapshots, _access, _resolver, NullLogger<LiveSportsStreamController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };
        var result = await controller.GetStream(ticket, CancellationToken.None);
        return (Assert.IsAssignableFrom<StatusCodeResult>(result).StatusCode, context.Response.Headers.Location.ToString());
    }

    private async Task<(IActionResult? Result, bool Ran)> Call(string who, string controller, string action, Dictionary<string, object?> arguments, IActionResult answer)
    {
        var user = new[] { _a, _a2, _b, _admin }.FirstOrDefault(u => u.Username == who);
        var claims = who == "key"
            ? new[] { new Claim("Jellyfin-IsApiKey", "True") }
            : user is null ? [] : [new Claim("Jellyfin-UserId", user.Id.ToString("N"))];
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "test")) };
        var context = new ActionContext(http, new RouteData(), new ControllerActionDescriptor { ControllerName = controller, ActionName = action });
        var executing = new ActionExecutingContext(context, [], arguments, new object());
        var executed = new ActionExecutedContext(context, [], new object()) { Result = answer };
        var ran = false;
        await _filter.OnActionExecutionAsync(executing, () =>
        {
            ran = true;
            return Task.FromResult(executed);
        });
        return (ran ? executed.Result : executing.Result, ran);
    }

    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw new HttpRequestException("offline");
    }

    private sealed class Body
    {
        public Guid? ItemId { get; set; }
    }
}
