namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// What a folder's picture shows.
/// </summary>
public enum TileSymbol
{
    /// <summary>A logo.</summary>
    Logo,

    /// <summary>A broadcast dot, for games on now.</summary>
    Live,

    /// <summary>A clock, for games starting soon.</summary>
    Clock,

    /// <summary>A TV screen, for the library itself.</summary>
    Screen,
}
