namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// A channel the Sports home page offers for a game.
/// </summary>
/// <param name="ChannelId">The channel's Jellyfin id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Quality">What its last test measured, such as "1080p, 60 fps, 5.5 Mb/s", if it was tested.</param>
public sealed record HomeSource(string ChannelId, string Name, string? Quality);
