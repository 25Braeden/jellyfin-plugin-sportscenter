using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SportsHub.Api;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// The "Live Sports" library: a Jellyfin channel (shown under Channels and on the home screen of every app,
/// including Roku and Android TV) with folders for live games, games starting soon and each league. Playing a
/// game plays the best channel airing it that the user may see.
/// Jellyfin keeps one list of items per folder for everyone and deletes what the last list left out, so the library
/// always lists every access group's games; <see cref="LiveSportsFilter"/> shows each user their own.
/// </summary>
public sealed class LiveSportsChannel : IChannel, IRequiresMediaInfoCallback, IHasCacheKey
{
    /// <summary>The library's name.</summary>
    internal const string LibraryName = "Live Sports";

    private const string LiveFolder = "live";
    private const string SoonFolder = "soon";

    // Jellyfin keeps a folder's first picture in its metadata folder and goes back to it. Before 0.2 folders had no
    // prefix, so the prefix also makes Jellyfin replace those folders, old pictures included.
    private const string FolderPrefix = "folder|";

    // How long ffmpeg looks at a stream before playing it. Without a limit Jellyfin probes an unknown
    // live stream for minutes; live TV channels use a few seconds too.
    private const int AnalyzeDurationMs = 3000;

    private readonly SportsSnapshotService _snapshots;
    private readonly UserChannelAccess _access;
    private readonly StreamResolver _resolver;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly TileService _tiles;
    private readonly StreamTickets _tickets;
    private readonly IServerApplicationHost _appHost;
    private readonly ILogger<LiveSportsChannel> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSportsChannel"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="tiles">The picture service.</param>
    /// <param name="tickets">The stream ticket service.</param>
    /// <param name="appHost">Instance of the <see cref="IServerApplicationHost"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public LiveSportsChannel(
        SportsSnapshotService snapshots,
        UserChannelAccess access,
        StreamResolver resolver,
        IUserManager userManager,
        ILibraryManager libraryManager,
        TileService tiles,
        StreamTickets tickets,
        IServerApplicationHost appHost,
        ILogger<LiveSportsChannel> logger)
    {
        _snapshots = snapshots;
        _access = access;
        _resolver = resolver;
        _userManager = userManager;
        _libraryManager = libraryManager;
        _tiles = tiles;
        _tickets = tickets;
        _appHost = appHost;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => LibraryName;

    /// <inheritdoc />
    public string Description => "Live and upcoming NBA, NFL and college games on your Live TV channels.";

    /// <inheritdoc />
    public string DataVersion => "3";

    /// <inheritdoc />
    public string HomePageUrl => "https://github.com/25Braeden";

    /// <inheritdoc />
    public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;

    /// <inheritdoc />
    public InternalChannelFeatures GetChannelFeatures() => new()
    {
        ContentTypes = [ChannelMediaContentType.Clip],
        MediaTypes = [ChannelMediaType.Video],
    };

    /// <inheritdoc />
    public bool IsEnabledFor(string userId)
        => Guid.TryParse(userId, out var id)
            && _userManager.GetUserById(id) is { } user
            && user.HasPermission(PermissionKind.EnableLiveTvAccess);

    /// <inheritdoc />
    public string? GetCacheKey(string? userId)
    {
        // The list is the same for everyone. It changes every few minutes (when the snapshot is rebuilt), so scores
        // stay fresh, and when an administrator changes who may see what.
        var minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 180;
        return "all|" + minute.ToString(CultureInfo.InvariantCulture) + "|" + string.Join(',', _access.Groups().Keys);
    }

    /// <inheritdoc />
    public async Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;
        var groups = _access.Groups().Select(g => (Group: g.Key, Visible: _access.VisibleChannelIds(g.Value))).ToList();
        var watchable = groups.SelectMany(g => Watchable(snapshot, g.Visible)).Distinct().ToList();

        var folder = query.FolderId?.Replace(FolderPrefix, string.Empty, StringComparison.Ordinal);
        List<ChannelItemInfo> items;
        if (string.IsNullOrEmpty(folder))
        {
            items =
            [
                Folder(LiveFolder, "On now", await _tiles.FolderAsync(TileSymbol.Live, "On now", null, cancellationToken).ConfigureAwait(false)),
                Folder(SoonFolder, "Starting soon", await _tiles.FolderAsync(TileSymbol.Clock, "Starting soon", null, cancellationToken).ConfigureAwait(false)),
            ];
            foreach (var league in LeagueInfo.All.Where(l => watchable.Any(m => m.Game.League == l)))
            {
                var logo = LeagueLineupWriter.LogoUrl(league);
                var tile = await _tiles.FolderAsync(TileSymbol.Logo, league.DisplayName(), logo, cancellationToken).ConfigureAwait(false);
                items.Add(Folder(league.Slug(), league.DisplayName(), tile ?? logo));
            }
        }
        else
        {
            IEnumerable<MatchedGame> games = folder switch
            {
                LiveFolder => watchable.Where(m => m.Game.State == GameState.Live),
                SoonFolder => watchable.Where(m => m.Game.State == GameState.Scheduled && m.Game.Start < now + TimeSpan.FromHours(12)),
                _ => LeagueInfo.TryParseSlug(folder, out var league) ? watchable.Where(m => m.Game.League == league) : [],
            };
            var zone = SportsSnapshotService.Zone(Plugin.Instance?.Configuration ?? new Configuration.PluginConfiguration());
            var perGame = await Task.WhenAll(games
                .OrderBy(m => m.Game.State == GameState.Live ? 0 : 1)
                .ThenBy(m => m.Game.Start)
                .Select(async m => (Match: m, Tile: await _tiles.GameAsync(m.Game, zone, now, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
            items =
            [
                .. from game in perGame
                   from g in groups
                   let airing = game.Match.Airings.FirstOrDefault(a => g.Visible.Contains(a.ChannelId))
                   where airing is not null
                   select GameItem(game.Match, airing, new GameKey(game.Match.Game.League.Slug(), game.Match.Game.Id, folder, g.Group), zone, game.Tile),
            ];
        }

        await UpdateStoredItemsAsync(items, cancellationToken).ConfigureAwait(false);
        return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
    }

    /// <inheritdoc />
    public async Task<IEnumerable<MediaSourceInfo>> GetChannelItemMediaInfo(string id, CancellationToken cancellationToken)
    {
        // Jellyfin doesn't say who asks, and gives everyone the same answer for five minutes. The item's access group does.
        if (GameKey.Parse(id) is not { Group: { } group } key || _access.UserIn(group) is not { } user)
        {
            return [];
        }

        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var match = snapshot.Games.FirstOrDefault(key.Names);
        var found = match is null ? null : await _resolver.ResolveSourceAsync(match, _access.VisibleChannelIds(user), cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return [];
        }

        var tuner = found.Value.Source;
        return
        [
            new MediaSourceInfo
            {
                Id = ("sportshub" + id).GetHashCode(StringComparison.Ordinal).ToString("x8", CultureInfo.InvariantCulture),
                Name = found.Value.Airing.ChannelName,

                // Never the provider's address: it often holds the account's password, and Jellyfin logs and sends it.
                Path = LocalRequests.BaseUrl(_appHost) + LiveSportsStreamController.StreamPath + _tickets.Create(id, found.Value.Airing.ChannelId),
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
            },
        ];
    }

    /// <inheritdoc />
    public async Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
    {
        var tile = await _tiles.FolderAsync(TileSymbol.Screen, LibraryName, null, cancellationToken).ConfigureAwait(false);
        return tile is null
            ? new DynamicImageResponse { HasImage = false }
            : new DynamicImageResponse { HasImage = true, Path = tile, Protocol = MediaProtocol.File, Format = ImageFormat.Png };
    }

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedChannelImages() => [ImageType.Primary];

    /// <summary>
    /// Gets the games that aren't over on a set of channels.
    /// </summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <param name="visible">The channel ids.</param>
    /// <returns>The games.</returns>
    internal static IEnumerable<MatchedGame> Watchable(SportsSnapshot snapshot, IReadOnlySet<string> visible)
        => snapshot.Games.Where(m => m.Game.State != GameState.Final && m.Airings.Any(a => visible.Contains(a.ChannelId)));

    /// <summary>
    /// Gets the league a folder is for.
    /// </summary>
    /// <param name="externalId">The folder's external id.</param>
    /// <returns>The league slug, or <c>null</c> for other folders and games.</returns>
    internal static string? LeagueOfFolder(string? externalId)
        => externalId?.StartsWith(FolderPrefix, StringComparison.Ordinal) == true && LeagueInfo.TryParseSlug(externalId[FolderPrefix.Length..], out var league)
            ? league.Slug()
            : null;

    private static ChannelItemInfo Folder(string id, string name, string? image) => new()
    {
        Id = FolderPrefix + id,
        Name = name,
        Type = ChannelItemType.Folder,
        FolderType = ChannelFolderType.Container,
        ImageUrl = image,
        DateModified = DateTime.UtcNow,
    };

    private static ChannelItemInfo GameItem(MatchedGame m, GuideProgram airing, GameKey key, TimeZoneInfo zone, string? tile)
    {
        var g = m.Game;
        var live = g.State == GameState.Live;
        var title = TileText.TeamName(g.Away) + " at " + TileText.TeamName(g.Home);
        var name = live ? title + "  " + (g.Away.Score ?? "0") + "–" + (g.Home.Score ?? "0") : title;
        var when = live ? g.StatusDetail : TimeZoneInfo.ConvertTime(g.Start, zone).ToString("ddd h:mm tt", CultureInfo.InvariantCulture);
        return new ChannelItemInfo
        {
            Id = key.ToString(),
            Name = name,
            Overview = g.League.DisplayName() + " · " + when + " · " + airing.ChannelName + (g.Note is null ? string.Empty : " · " + g.Note)
                + (g.Venue is null ? string.Empty : ". " + g.Venue + "."),
            Type = ChannelItemType.Media,
            MediaType = ChannelMediaType.Video,
            ContentType = ChannelMediaContentType.Clip,
            IsLiveStream = true,
            ImageUrl = tile ?? g.Home.LogoUrl ?? g.Away.LogoUrl,
            StartDate = g.Start.UtcDateTime,
            PremiereDate = g.Start.UtcDateTime,
            DateCreated = g.Start.UtcDateTime,
            DateModified = g.Start.UtcDateTime,
            Genres = ["Sports", g.League.DisplayName()],
            Tags = live ? ["Live"] : [],
        };
    }

    private static ItemImageInfo Picture(string path) => new()
    {
        Path = path,
        Type = ImageType.Primary,
        DateModified = File.GetLastWriteTimeUtc(path),
        Width = TileRenderer.Width,
        Height = TileRenderer.Height,
    };

    /// <summary>
    /// Brings items Jellyfin already has up to date. Jellyfin sets a channel item's name, text and picture only
    /// when it first sees the item (ChannelManager.GetChannelItemEntityAsync), so scores would never change.
    /// </summary>
    private async Task UpdateStoredItemsAsync(List<ChannelItemInfo> items, CancellationToken cancellationToken)
    {
        try
        {
            var wanted = items.ToDictionary(i => i.Id, StringComparer.Ordinal);
            var library = _libraryManager.GetNewItemId("Channel " + LibraryName, typeof(Channel));
            if (_libraryManager.GetItemById(library) is { } self
                && !self.HasImage(ImageType.Primary, 0)
                && await _tiles.FolderAsync(TileSymbol.Screen, LibraryName, null, cancellationToken).ConfigureAwait(false) is { } picture)
            {
                self.SetImage(Picture(picture), 0);
                await self.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken).ConfigureAwait(false);
            }

            foreach (var id in _libraryManager.GetItemIds(new InternalItemsQuery { ChannelIds = [library] }))
            {
                if (_libraryManager.GetItemById(id) is not { ExternalId: { Length: > 0 } externalId } item || !wanted.TryGetValue(externalId, out var info))
                {
                    continue;
                }

                var changed = false;
                if (info.Type == ChannelItemType.Media && (item.Name != info.Name || item.Overview != info.Overview))
                {
                    item.Name = info.Name;
                    item.Overview = info.Overview;
                    changed = true;
                }

                if (Path.IsPathRooted(info.ImageUrl) && item.GetImageInfo(ImageType.Primary, 0)?.Path != info.ImageUrl)
                {
                    item.SetImage(Picture(info.ImageUrl), 0);
                    changed = true;
                }

                if (changed)
                {
                    await item.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken).ConfigureAwait(false);
                }
            }
        }
#pragma warning disable CA1031 // An old score is better than no list of games.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _logger.LogWarning(ex, "Sports Hub: could not update the Live Sports library's scores");
        }
    }
}
