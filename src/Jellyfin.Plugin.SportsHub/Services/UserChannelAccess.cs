using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

    /// <summary>
    /// Initializes a new instance of the <see cref="UserChannelAccess"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    public UserChannelAccess(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Gets the id of the Live Sports library for a user who may open it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The id (32 hex characters), or <c>null</c>.</returns>
    public string? LibraryId(User user)
    {
        // The same id Jellyfin gives a plugin channel (Jellyfin.LiveTv/Channels/ChannelManager.cs, GetInternalChannelId).
        var id = _libraryManager.GetNewItemId("Channel " + LiveSportsChannel.LibraryName, typeof(Channel));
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
