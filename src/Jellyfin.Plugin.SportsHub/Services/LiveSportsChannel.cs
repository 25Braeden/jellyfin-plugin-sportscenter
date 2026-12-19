using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// The "Live Sports" library: a Jellyfin channel (shown under Channels and on the home screen of every app,
/// including Roku and Android TV) with folders for live games, games starting soon and each league. Playing a
/// game plays the best channel airing it that the user may see.
/// </summary>
public sealed class LiveSportsChannel : IChannel, IRequiresMediaInfoCallback, IHasCacheKey
{
    private const string LiveFolder = "live";
    private const string SoonFolder = "soon";
    private const string GamePrefix = "game|";

    // How long ffmpeg looks at a stream before playing it. Without a limit Jellyfin probes an unknown
    // live stream for minutes; live TV channels use a few seconds too.
    private const int AnalyzeDurationMs = 3000;

    private readonly SportsSnapshotService _snapshots;
    private readonly UserChannelAccess _access;
    private readonly StreamResolver _resolver;
    private readonly IUserManager _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSportsChannel"/> class.
    /// </summary>
    /// <param name="snapshots">The snapshot service.</param>
    /// <param name="access">The channel access service.</param>
    /// <param name="resolver">The stream resolver.</param>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    public LiveSportsChannel(SportsSnapshotService snapshots, UserChannelAccess access, StreamResolver resolver, IUserManager userManager)
    {
        _snapshots = snapshots;
        _access = access;
        _resolver = resolver;
        _userManager = userManager;
    }

    /// <inheritdoc />
    public string Name => "Live Sports";

    /// <inheritdoc />
    public string Description => "Live and upcoming NBA, NFL and college games on your Live TV channels.";

    /// <inheritdoc />
    public string DataVersion => "1";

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

        List<ChannelItemInfo> items;
        if (string.IsNullOrEmpty(query.FolderId))
        {
            items = [Folder(LiveFolder, "On now", null), Folder(SoonFolder, "Starting soon", null)];
            foreach (var league in LeagueInfo.All.Where(l => watchable.Any(m => m.Game.League == l)))
            {
                items.Add(Folder(league.Slug(), league.DisplayName(), LeagueLineupWriter.LogoUrl(league)));
            }
        }
        else
        {
            IEnumerable<MatchedGame> games = query.FolderId switch
            {
                LiveFolder => watchable.Where(m => m.Game.State == GameState.Live),
                SoonFolder => watchable.Where(m => m.Game.State == GameState.Scheduled && m.Game.Start < now + TimeSpan.FromHours(12)),
                _ => LeagueInfo.TryParseSlug(query.FolderId, out var league) ? watchable.Where(m => m.Game.League == league) : [],
            };
            items = games.OrderBy(m => m.Game.State == GameState.Live ? 0 : 1).ThenBy(m => m.Game.Start).Select(m => GameItem(m, now)).ToList();
        }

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
        var match = snapshot.Games.FirstOrDefault(m => parts.Length == 3 && m.Game.League.Slug() == parts[1] && m.Game.Id == parts[2]);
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
    public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
        => Task.FromResult(new DynamicImageResponse { HasImage = false });

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedChannelImages() => [];

    private static ChannelItemInfo Folder(string id, string name, string? image) => new()
    {
        Id = id,
        Name = name,
        Type = ChannelItemType.Folder,
        FolderType = ChannelFolderType.Container,
        ImageUrl = image,
        DateModified = DateTime.UtcNow,
    };

    private static ChannelItemInfo GameItem(MatchedGame m, DateTimeOffset now)
    {
        var g = m.Game;
        var live = g.State == GameState.Live;
        var title = Team(g.Away) + " at " + Team(g.Home);
        var name = live ? title + "  " + (g.Away.Score ?? "0") + "–" + (g.Home.Score ?? "0") : title;
        var when = live ? g.StatusDetail : TimeZoneInfo.ConvertTime(g.Start, SportsSnapshotService.Zone(Plugin.Instance?.Configuration ?? new Configuration.PluginConfiguration())).ToString("ddd h:mm tt", CultureInfo.InvariantCulture);
        return new ChannelItemInfo
        {
            Id = GamePrefix + g.League.Slug() + "|" + g.Id,
            Name = name,
            Overview = g.League.DisplayName() + " · " + when + " · " + m.Primary.ChannelName + (g.Note is null ? string.Empty : " · " + g.Note)
                + (g.Venue is null ? string.Empty : ". " + g.Venue + "."),
            Type = ChannelItemType.Media,
            MediaType = ChannelMediaType.Video,
            ContentType = ChannelMediaContentType.Clip,
            IsLiveStream = true,
            ImageUrl = g.Home.LogoUrl ?? g.Away.LogoUrl,
            StartDate = g.Start.UtcDateTime,
            PremiereDate = g.Start.UtcDateTime,
            DateCreated = g.Start.UtcDateTime,
            DateModified = now.UtcDateTime,
            Genres = ["Sports", g.League.DisplayName()],
            Tags = live ? ["Live"] : [],
        };
    }

    private static string Team(TeamInfo t) => t.Rank is int r ? "#" + r.ToString(CultureInfo.InvariantCulture) + " " + t.ShortName : t.ShortName;
}
