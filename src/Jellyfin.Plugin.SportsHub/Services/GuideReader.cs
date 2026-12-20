using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using SportsHub.Core;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Reads league programs from Jellyfin's Live TV guide.
/// </summary>
public sealed class GuideReader
{
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="GuideReader"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    public GuideReader(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Gets programs whose guide categories name one of the leagues and that overlap a time window. Programs on
    /// Sports Hub's own league channels are left out.
    /// </summary>
    /// <param name="leagues">The leagues.</param>
    /// <param name="from">The window start.</param>
    /// <param name="to">The window end.</param>
    /// <param name="firstChannelNumber">The configured number before the first league channel.</param>
    /// <returns>The programs.</returns>
    public IReadOnlyList<GuideProgram> GetPrograms(IReadOnlyCollection<League> leagues, DateTimeOffset from, DateTimeOffset to, int firstChannelNumber)
    {
        if (leagues.Count == 0)
        {
            return [];
        }

        var tagged = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.LiveTvProgram],
            MinEndDate = from.UtcDateTime,
            MaxStartDate = to.UtcDateTime,
            Genres = leagues.Select(l => l.DisplayName()).ToArray(),
            DtoOptions = new DtoOptions(true),
        }).OfType<LiveTvProgram>().ToList();

        // Some stations (often a team's home-city station) list a game as plain "Sports" with no league category.
        // Their titles still say "NFL Football", so look those up too; they are only matched when their text names
        // the game.
        var seen = tagged.Select(p => p.Id).ToHashSet();
        var untagged = new List<LiveTvProgram>();
        foreach (var word in LeagueCategories.TitleWords)
        {
            // Jellyfin compares NameContains with the item's lower-case CleanName, case-sensitively ("nfl football").
            foreach (var item in _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.LiveTvProgram],
                MinEndDate = from.UtcDateTime,
                MaxStartDate = to.UtcDateTime,
                NameContains = word.ToLowerInvariant(),
                DtoOptions = new DtoOptions(true),
            }).OfType<LiveTvProgram>())
            {
                var league = LeagueCategories.Find(item.Genres ?? []) is null ? LeagueCategories.FromTitle(item.Name) : null;
                if (league is { } l && leagues.Contains(l) && seen.Add(item.Id))
                {
                    untagged.Add(item);
                }
            }
        }

        var channels = new Dictionary<Guid, LiveTvChannel?>();
        var result = new List<GuideProgram>(tagged.Count + untagged.Count);
        foreach (var (item, fromTitle) in tagged.Select(i => (i, false)).Concat(untagged.Select(i => (i, true))))
        {
            if (!channels.TryGetValue(item.ChannelId, out var channel))
            {
                channel = _libraryManager.GetItemById(item.ChannelId) as LiveTvChannel;
                channels[item.ChannelId] = channel;
            }

            if (channel is null || IsLeagueChannel(channel, firstChannelNumber))
            {
                continue;
            }

            result.Add(new GuideProgram
            {
                Id = item.Id.ToString("N", CultureInfo.InvariantCulture),
                ChannelId = channel.Id.ToString("N", CultureInfo.InvariantCulture),
                ChannelName = channel.Name ?? string.Empty,
                ChannelNumber = channel.Number,
                Title = item.Name ?? string.Empty,
                EpisodeTitle = item.EpisodeTitle,
                Overview = item.Overview,
                Genres = item.Genres ?? [],
                Start = new DateTimeOffset(DateTime.SpecifyKind(item.StartDate, DateTimeKind.Utc)),
                End = new DateTimeOffset(DateTime.SpecifyKind(item.EndDate ?? item.StartDate.AddHours(3), DateTimeKind.Utc)),
                IsLive = item.IsLive,
                LeagueFromTitle = fromTitle,
            });
        }

        return result;
    }

    /// <summary>
    /// Gets whether a channel is one of Sports Hub's own league channels, by its name ("NBA 2") and number.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="firstChannelNumber">The configured number before the first league channel.</param>
    /// <returns>Whether it is a league channel.</returns>
    public static bool IsLeagueChannel(LiveTvChannel channel, int firstChannelNumber)
    {
        ArgumentNullException.ThrowIfNull(channel);
        if (!int.TryParse(channel.Number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            || number <= firstChannelNumber
            || number > firstChannelNumber + (LeagueInfo.All.Count * 10))
        {
            return false;
        }

        var name = channel.Name ?? string.Empty;
        return LeagueInfo.All.Any(l => name.StartsWith(l.DisplayName() + " ", StringComparison.OrdinalIgnoreCase));
    }
}
