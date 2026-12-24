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
        Assert.All(kept, r => Assert.Equal(late, r.CreatedAt));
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
}