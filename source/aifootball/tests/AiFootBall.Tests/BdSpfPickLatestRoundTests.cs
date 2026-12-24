using AiFootBall.Core.Models;
using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

public sealed class BdSpfPickLatestRoundTests
{
    [Fact]
    public void KeepLatestCreatedAtRound_DropsEarlierSettledRound()
    {
        var early = new DateTime(2026, 12, 19, 11, 40, 8);
        var late = new DateTime(2026, 12, 19, 20, 40, 17);
        var rows = new List<BdSpfPickRow>
        {
            new() { MatchNo = "39", Kind = "steady", CreatedAt = early },
            new() { MatchNo = "1", Kind = "steady", CreatedAt = late },
            new() { MatchNo = "2", Kind = "steady", CreatedAt = late },
        };
        var kept = BdSpfPickLatestRound.KeepLatestCreatedAtRound(rows, r => r.CreatedAt);
        Assert.Equal(2, kept.Count);
        Assert.DoesNotContain(kept, r => r.MatchNo == "39");
        Assert.Contains(kept, r => r.MatchNo == "1");
        Assert.Contains(kept, r => r.MatchNo == "2");
    }

    [Fact]
    public void KeepLatestCreatedAtRound_SingleRound_Unchanged()
    {
        var t = new DateTime(2026, 12, 23, 20, 40, 20);
        var rows = new List<BdSpfPickRow>
        {
            new() { MatchNo = "1", CreatedAt = t },
            new() { MatchNo = "2", CreatedAt = t },
        };
        var kept = BdSpfPickLatestRound.KeepLatestCreatedAtRound(rows, r => r.CreatedAt);
        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void KeepLatestCreatedAtRound_OneSecondSpreadSameSave_KeepsSteadyAndReverse()
    {
        var t0 = new DateTime(2026, 11, 21, 11, 41, 23);
        var t1 = new DateTime(2026, 11, 21, 11, 41, 24);
        var rows = new List<BdSpfPickRow>
        {
            new() { MatchNo = "a", Kind = "steady", LeagueName = "罗甲", CreatedAt = t0 },
            new() { MatchNo = "b", Kind = "steady", LeagueName = "丹甲", CreatedAt = t0 },
            new() { MatchNo = "c", Kind = "reverse", CreatedAt = t1 },
            new() { MatchNo = "d", Kind = "steady", CreatedAt = t1 },
        };
        var kept = BdSpfPickLatestRound.KeepLatestCreatedAtRound(rows, r => r.CreatedAt);
        Assert.Equal(4, kept.Count);
        Assert.Contains(kept, r => r.MatchNo == "a");
        Assert.Contains(kept, r => r.MatchNo == "b");
    }

    [Fact]
    public void KeepLatestCreatedAtRound_OneSecondSpread_InScopeLeagueOnEarlierSecond_Kept()
    {
        var t0 = new DateTime(2026, 11, 21, 11, 41, 23);
        var t1 = new DateTime(2026, 11, 21, 11, 41, 24);
        var rows = new List<BdSpfPickRow>
        {
            new() { MatchNo = "1", Kind = "steady", LeagueName = "英超", CreatedAt = t0 },
            new() { MatchNo = "2", Kind = "steady", LeagueName = "德甲", CreatedAt = t1 },
        };
        var kept = BdSpfPickLatestRound.KeepLatestCreatedAtRound(rows, r => r.CreatedAt);
        Assert.Equal(2, kept.Count);
        Assert.Contains(kept, r => r.LeagueName == "英超");
    }
}