using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Finds which Live TV channels a user may see, using Jellyfin's own rules (Live TV permission, parental
/// controls and blocked tags, which is how LiveTvAccess limits channels per user).
/// </summary>
public sealed class UserChannelAccess
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private Guid _libraryItemId;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserChannelAccess"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    public UserChannelAccess(ILibraryManager libraryManager, IUserManager userManager)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
    }

    /// <summary>
    /// Gets the item id of the Live Sports library.
    /// </summary>
    public Guid LibraryItemId
    {
        get
        {
            // The same id Jellyfin gives a plugin channel (Jellyfin.LiveTv/Channels/ChannelManager.cs, GetInternalChannelId).
            if (_libraryItemId == Guid.Empty)
            {
                _libraryItemId = _libraryManager.GetNewItemId("Channel " + LiveSportsChannel.LibraryName, typeof(Channel));
            }

            return _libraryItemId;
        }
    }

    /// <summary>
    /// Gets the id Jellyfin gives a game's item in the Live Sports library, whether or not it has made the item yet.
    /// </summary>
    /// <param name="externalId">The item's external id.</param>
    /// <returns>The item id.</returns>
    public Guid GameItemId(string externalId)

        // Jellyfin.LiveTv/Channels/ChannelManager.cs, GetIdToHash.
        => _libraryManager.GetNewItemId(externalId + LiveSportsChannel.LibraryName + "16", typeof(Video));

    /// <summary>
    /// Gets the id Jellyfin gives a folder of the Live Sports library.
    /// </summary>
    /// <param name="folder">The folder, such as "live".</param>
    /// <returns>The item id.</returns>
    public Guid FolderItemId(string folder)
        => _libraryManager.GetNewItemId(LiveSportsChannel.FolderPrefix + folder + LiveSportsChannel.LibraryName + "16", typeof(Folder));

    /// <summary>
    /// Gets a user's access group: users whose Live TV channels Jellyfin filters by the same rules. It covers every
    /// rule <see cref="VisibleChannelIds"/> applies (InternalItemsQuery.SetUser), and only changes when an
    /// administrator changes the user's access.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The group, or <c>null</c> for a user without Live TV.</returns>
    public string? GroupOf(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.HasPermission(PermissionKind.EnableLiveTvAccess) || user.HasPermission(PermissionKind.IsDisabled))
        {
            return null;
        }

        var rules = new InternalItemsQuery(user);
        var text = JsonSerializer.Serialize(new object?[]
        {
            rules.MaxParentalRating?.Score,
            rules.MaxParentalRating?.SubScore,
            rules.BlockUnratedItems.Select(i => i.ToString()).Order(StringComparer.Ordinal),
            rules.ExcludeInheritedTags.Order(StringComparer.Ordinal),
            rules.IncludeInheritedTags.Order(StringComparer.Ordinal),
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    /// <summary>
    /// Gets every access group with one of its users.
    /// </summary>
    /// <returns>The groups.</returns>
    public IReadOnlyDictionary<string, User> Groups()
    {
        var groups = new SortedDictionary<string, User>(StringComparer.Ordinal);
        foreach (var user in _userManager.GetUsers())
        {
            if (GroupOf(user) is { } group)
            {
                groups.TryAdd(group, user);
            }
        }

        return groups;
    }

    /// <summary>
    /// Gets a user of an access group.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <returns>The user, or <c>null</c> when nobody has that access now.</returns>
    public User? UserIn(string group) => Groups().GetValueOrDefault(group);

    /// <summary>
    /// Gets the id of the Live Sports library for a user who may open it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The id (32 hex characters), or <c>null</c>.</returns>
    public string? LibraryId(User user)
    {
        var id = LibraryItemId;
        return _libraryManager.GetItemById(id) is Channel channel && channel.IsVisible(user)
            ? id.ToString("N", CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// Gets the ids (32 hex characters) of the channels the user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The channel ids.</returns>
    public IReadOnlySet<string> VisibleChannelIds(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.HasPermission(PermissionKind.EnableLiveTvAccess))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        return _libraryManager
            .GetItemIds(new InternalItemsQuery(user) { IncludeItemTypes = [BaseItemKind.LiveTvChannel] })
            .Select(id => id.ToString("N", CultureInfo.InvariantCulture))
            .ToHashSet(StringComparer.Ordinal);
    }
}
