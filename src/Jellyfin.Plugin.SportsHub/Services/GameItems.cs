using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Finds the Live Sports library's items for games. Jellyfin makes an item only when someone opens the folder it is in.
/// </summary>
public sealed class GameItems
{
    private static readonly TimeSpan _pause = TimeSpan.FromMinutes(1);

    private readonly UserChannelAccess _access;
    private readonly ILibraryManager _libraryManager;
    private readonly IChannelManager _channelManager;
    private readonly ILogger<GameItems> _logger;
    private long _madeAt = long.MinValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="GameItems"/> class.
    /// </summary>
    /// <param name="access">The channel access service.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="channelManager">Instance of the <see cref="IChannelManager"/> interface.</param>
    /// <param name="logger">The logger.</param>
    public GameItems(UserChannelAccess access, ILibraryManager libraryManager, IChannelManager channelManager, ILogger<GameItems> logger)
    {
        _access = access;
        _libraryManager = libraryManager;
        _channelManager = channelManager;
        _logger = logger;
    }

    /// <summary>
    /// Gets a live game's item.
    /// </summary>
    /// <param name="match">The game.</param>
    /// <param name="group">The viewer's access group.</param>
    /// <returns>The item id (32 hex characters), or <c>null</c> when Jellyfin has none yet.</returns>
    public string? Find(MatchedGame match, string? group)
    {
        ArgumentNullException.ThrowIfNull(match);
        if (group is null)
        {
            return null;
        }

        return new[] { LiveSportsChannel.LiveFolder, match.Game.League.Slug() }
            .Select(folder => _access.GameItemId(new GameKey(match.Game.League.Slug(), match.Game.Id, folder, group).ToString()))
            .Where(id => _libraryManager.GetItemById(id) is not null)
            .Select(id => id.ToString("N", CultureInfo.InvariantCulture))
            .FirstOrDefault();
    }

    /// <summary>
    /// Opens the "On now" folder in the background, at most once a minute, so Jellyfin makes the items of live games.
    /// </summary>
    public void MakeSoon()
    {
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _madeAt);
        if ((last == long.MinValue || now - last > _pause.TotalMilliseconds) && Interlocked.CompareExchange(ref _madeAt, now, last) == last)
        {
            _ = Task.Run(MakeAsync);
        }
    }

    private async Task MakeAsync()
    {
        try
        {
            if (_libraryManager.GetItemById(_access.LibraryItemId) is null)
            {
                return;
            }

            var folder = _access.FolderItemId(LiveSportsChannel.LiveFolder);
            if (_libraryManager.GetItemById(folder) is null)
            {
                await ListAsync(Guid.Empty).ConfigureAwait(false);
            }

            if (_libraryManager.GetItemById(folder) is not null)
            {
                await ListAsync(folder).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Without items the page plays the channels themselves.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.LogWarning(ex, "Sports Hub: could not list the live games for the sports page");
        }
    }

    private Task ListAsync(Guid folder)
        => _channelManager.GetChannelItemsInternal(
            new InternalItemsQuery { ChannelIds = [_access.LibraryItemId], ParentId = folder },
            new Progress<double>(),
            CancellationToken.None);
}
