using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xunit;

namespace SportsHub.Core.Tests;

public class StreamQualityTests
{
    // Measured on 2026-12-19, Trail Blazers at Hornets and that evening's CBS stations.
    private static readonly StreamQuality _local = new(720, 29.97, 3.35, "h264", 9.7);
    private static readonly StreamQuality _team = new(1080, 29.97, 4.5, "h264", 1.1);
    private static readonly StreamQuality _tiny = new(432, 29.97, 0.69, "h264", 9.9);
    private static readonly StreamQuality _best = new(1080, 59.94, 5.54, "h264", 5.6);

    private static readonly ScheduledGame _game = new()
    {
        Id = "1",
        League = League.Nba,
        Start = DateTimeOffset.UnixEpoch,
        Away = new TeamInfo { DisplayName = "Portland Trail Blazers", Nickname = "Trail Blazers" },
        Home = new TeamInfo { DisplayName = "Charlotte Hornets", Nickname = "Hornets" },
    };

    [Fact]
    public void Better_streams_score_higher()
    {
        Assert.True(_team.Score > _local.Score);
        Assert.True(_local.Score > 0);
        Assert.True(_tiny.Score < 0);
        Assert.True((_best with { StartSeconds = 1 }).Score > _team.Score);
        Assert.Equal("1080p, 30 fps, 4.5 Mb/s", _team.Label);
    }

    [Fact]
    public void A_team_channel_beats_a_local_station_before_any_test()
    {
        var ranker = new ChannelRanker();
        Assert.True(ranker.Score(_game, Airing("NBA TEAMS: PORTLAND TRAIL BLAZERS")) > ranker.Score(_game, Airing("USA Locals: WA | Tacoma | CW KSTW", "Live: NBA Basketball")));
    }

    [Fact]
    public void A_test_decides_between_similar_names()
    {
        var measured = new Dictionary<string, int> { ["ch-CBS INDIANAPOLIS WTTV"] = _tiny.Score, ["ch-CBS CLEVELAND WOIO 19"] = _best.Score };
        var ranker = new ChannelRanker(quality: id => measured.GetValueOrDefault(id));
        var order = new[] { "CBS INDIANAPOLIS WTTV", "CBS BOISE ID KBOI", "CBS CLEVELAND WOIO 19" }.OrderByDescending(n => ranker.Score(_game, Airing(n)));
        Assert.Equal(["CBS CLEVELAND WOIO 19", "CBS BOISE ID KBOI", "CBS INDIANAPOLIS WTTV"], order);
    }

    [Fact]
    public void Reads_the_bitrate_from_the_videos_own_clock()
    {
        // Two seconds of 30 pictures a second, 12,500 bytes each: 3 Mb/s.
        var packets = string.Join(',', Enumerable.Range(0, 61).Select(i =>
            "{\"codec_type\":\"video\",\"pts_time\":\"" + (i / 30.0).ToString(CultureInfo.InvariantCulture) + "\",\"size\":\"12500\"},{\"codec_type\":\"audio\",\"pts_time\":\"900\",\"size\":\"9\"}"));
        var quality = ProbeOutput.Read("{\"packets\":[" + packets + "],\"streams\":[{\"codec_type\":\"audio\"},{\"codec_type\":\"video\",\"codec_name\":\"h264\",\"height\":720,\"avg_frame_rate\":\"0/0\"}]}", 1);
        Assert.NotNull(quality);
        Assert.Equal((720, 3.0, 30.0), (quality.Height, Math.Round(quality.MegabitsPerSecond, 0), Math.Floor(quality.FramesPerSecond)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"packets\":[],\"streams\":[]}")]
    [InlineData("{\"packets\":[],\"streams\":[{\"codec_type\":\"video\",\"height\":720}]}")]
    public void No_video_is_no_quality(string json) => Assert.Null(ProbeOutput.Read(json, 1));

    private static GuideProgram Airing(string channel, string title = "NBA")
        => Samples.Program(channel, "2026-12-19T23:00:00Z", "2026-12-20T01:30:00Z", title, string.Empty, Samples.Nba);
}
