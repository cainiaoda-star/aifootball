using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>北单结算准入：回溯窗口、延期跳过、同 MatchId 防重（2026-12-17）。无库。</summary>
public class BdSpfSettleEligibilityTests
{
    [Fact]
    public void DefaultLookback_Is30_Not7()
        => Assert.Equal(30, BdSpfSettleEligibility.DefaultLookbackDays);

    [Fact]
    public void Postponed_NullHistoryScores_Skipped()
        => Assert.False(BdSpfSettleEligibility.CanSettle(null, null, sameMatchKindAlreadySettled: false));

    [Fact]
    public void Postponed_PartialNullScore_Skipped()
    {
        Assert.False(BdSpfSettleEligibility.CanSettle(1, null, false));
        Assert.False(BdSpfSettleEligibility.CanSettle(null, 0, false));
    }

    [Fact]
    public void SameMatchKindAlreadySettled_Skipped_EvenWithScores()
        => Assert.False(BdSpfSettleEligibility.CanSettle(1, 0, sameMatchKindAlreadySettled: true));

    [Fact]
    public void ValidHistoryScores_AndNoDuplicate_CanSettle()
        => Assert.True(BdSpfSettleEligibility.CanSettle(1, 0, sameMatchKindAlreadySettled: false));
}
