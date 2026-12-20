using System;
using System.Security.Cryptography;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SportsHub.Configuration;

/// <summary>
/// Sports Hub settings (Dashboard > Plugins > Sports Hub).
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets how many NBA channels to make (0 turns the league off).</summary>
    public int NbaChannels { get; set; } = 3;

    /// <summary>Gets or sets how many NFL channels to make.</summary>
    public int NflChannels { get; set; } = 2;

    /// <summary>Gets or sets how many college football channels to make.</summary>
    public int CollegeFootballChannels { get; set; } = 3;

    /// <summary>Gets or sets how many college basketball channels to make.</summary>
    public int CollegeBasketballChannels { get; set; } = 4;

    /// <summary>Gets or sets the number before the first league channel (NBA 1 is this plus 1).</summary>
    public int FirstChannelNumber { get; set; } = 9000;

    /// <summary>Gets or sets comma-separated words; channels whose names contain one are picked first.</summary>
    public string PreferredChannelWords { get; set; } = string.Empty;

    /// <summary>Gets or sets comma-separated words; channels whose names contain one are picked last.</summary>
    public string AvoidedChannelWords { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets comma-separated favorite teams, such as "Ravens, Maryland". Their live games are the featured
    /// game and get the first league channel.
    /// </summary>
    public string FavoriteTeams { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether channels of live games are tested briefly, while nobody is watching, to
    /// find the best picture.
    /// </summary>
    public bool TestSources { get; set; } = true;

    /// <summary>Gets or sets the time zone for game times in guide text and for the schedule day.</summary>
    public string TimeZoneId { get; set; } = "America/New_York";

    /// <summary>
    /// Gets or sets a value indicating whether Jellyfin's web app and the official phone apps show the sports design
    /// in the Live Sports library and a sports row on the home screen.
    /// </summary>
    public bool ShowInWebClient { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the league channel stream links answer only requests from this
    /// server itself (Jellyfin's own tuner). Keep this on: the links redirect to your provider's stream URLs.
    /// </summary>
    public bool StreamLinksLocalOnly { get; set; } = true;

    /// <summary>
    /// Gets or sets the secret in the league playlist and guide links. Generated on first use.
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// Makes a new random access key.
    /// </summary>
    /// <returns>32 hex characters.</returns>
    public static string NewAccessKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
