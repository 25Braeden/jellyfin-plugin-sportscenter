using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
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
/// </summary>
public sealed class LiveSportsChannel : IChannel, IRequiresMediaInfoCallback, IHasCacheKey
{
    /// <summary>The library's name.</summary>
    internal const string LibraryName = "Live Sports";

    private const string LiveFolder = "live";
    private const string SoonFolder = "soon";
    private const string GamePrefix = "game|";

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
    /// <param name="logger">The logger.</param>
    public LiveSportsChannel(
        SportsSnapshotService snapshots,
        UserChannelAccess access,
        StreamResolver resolver,
        IUserManager userManager,
        ILibraryManager libraryManager,
        TileService tiles,
        ILogger<LiveSportsChannel> logger)
    {
        _snapshots = snapshots;
        _access = access;
        _resolver = resolver;
        _userManager = userManager;
        _libraryManager = libraryManager;
        _tiles = tiles;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => LibraryName;

    /// <inheritdoc />
    public string Description => "Live and upcoming NBA, NFL and college games on your Live TV channels.";

    /// <inheritdoc />
    public string DataVersion => "2";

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
        // Changes every few minutes (when the snapshot is rebuilt) and per user, so scores and access stay fresh.
        var minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 180;
        return (userId ?? string.Empty) + "|" + minute.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var user = _userManager.GetUserById(query.UserId);
        var visible = user is null ? new HashSet<string>(StringComparer.Ordinal) : _access.VisibleChannelIds(user);
        var now = DateTimeOffset.UtcNow;
        var watchable = snapshot.Games
            .Where(m => m.Game.State != GameState.Final && m.Airings.Any(a => visible.Contains(a.ChannelId)))
            .ToList();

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
            items = [.. await Task.WhenAll(games
                .OrderBy(m => m.Game.State == GameState.Live ? 0 : 1)
                .ThenBy(m => m.Game.Start)
                .Select(async m => GameItem(m, folder, zone, await _tiles.GameAsync(m.Game, zone, now, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false)];
        }

        await UpdateStoredItemsAsync(items, cancellationToken).ConfigureAwait(false);
        return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
    }

    /// <inheritdoc />
    public async Task<IEnumerable<MediaSourceInfo>> GetChannelItemMediaInfo(string id, CancellationToken cancellationToken)
    {
        if (id is null || !id.StartsWith(GamePrefix, StringComparison.Ordinal))
        {
            return [];
        }

        var parts = id.Split('|');
        var snapshot = await _snapshots.GetAsync(cancellationToken).ConfigureAwait(false);
        var match = snapshot.Games.FirstOrDefault(m => parts.Length >= 3 && m.Game.League.Slug() == parts[1] && m.Game.Id == parts[2]);
        if (match is null)
        {
            return [];
        }

        var found = await _resolver.ResolveSourceAsync(match, null, cancellationToken).ConfigureAwait(false);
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
                Path = tuner.Path,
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

    private static ChannelItemInfo Folder(string id, string name, string? image) => new()
    {
        Id = FolderPrefix + id,
        Name = name,
        Type = ChannelItemType.Folder,
        FolderType = ChannelFolderType.Container,
        ImageUrl = image,
        DateModified = DateTime.UtcNow,
    };

    private static ChannelItemInfo GameItem(MatchedGame m, string folder, TimeZoneInfo zone, string? tile)
    {
        var g = m.Game;
        var live = g.State == GameState.Live;
        var title = TileText.TeamName(g.Away) + " at " + TileText.TeamName(g.Home);
        var name = live ? title + "  " + (g.Away.Score ?? "0") + "–" + (g.Home.Score ?? "0") : title;
        var when = live ? g.StatusDetail : TimeZoneInfo.ConvertTime(g.Start, zone).ToString("ddd h:mm tt", CultureInfo.InvariantCulture);
        return new ChannelItemInfo
        {
            // Jellyfin keeps an item in one folder only, so a game needs an item per folder it is listed in.
            Id = GamePrefix + g.League.Slug() + "|" + g.Id + "|" + folder,
            Name = name,
            Overview = g.League.DisplayName() + " · " + when + " · " + m.Primary.ChannelName + (g.Note is null ? string.Empty : " · " + g.Note)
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
