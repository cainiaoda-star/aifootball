using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

public class BdHistoryExpectCompletionTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 0, 10, 0);

    [Fact]
    public void RobustMaxEnd_DropsOutlierFarFuture()
    {
        // 26121 类：多数截止在 12 月初，夹一笔 2027-01-06
        var ends = new DateTime?[]
        {
            new DateTime(2026, 12, 1, 8, 0, 0),
            new DateTime(2026, 12, 5, 10, 0, 0),
            new DateTime(2027, 1, 6, 3, 35, 0),
        };
        var robust = BdHistoryExpectCompletion.RobustMaxEnd(Now, ends);
        Assert.Equal(new DateTime(2026, 12, 5, 10, 0, 0), robust);
    }

    [Fact]
    public void RobustMaxEnd_DropsSpanOutlierPastMin()
    {
        var min = new DateTime(2026, 11, 1, 12, 0, 0);
        var ends = new DateTime?[]
        {
            min,
            min.AddDays(10),
            min.AddDays(BdHistoryExpectCompletion.MaxSpanDaysFromMinEnd + 1),
        };
        var robust = BdHistoryExpectCompletion.RobustMaxEnd(Now, ends);
        Assert.Equal(min.AddDays(10), robust);
    }

    [Fact]
    public void IsDone_False_WhenNullSpRatioHigh_EvenIfEndOld()
    {
        // 26117 打开前：截止早过，但 ResultSp 几乎全空
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: new DateTime(2026, 11, 24, 8, 50, 0),
            Cnt: 331,
            NullSp: 327,
            ScoredMissingSp: 0);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_True_WhenMostlyComplete_IgnoringOutlierEnd()
    {
        // 26121：NullSp 很少；稳健截止已过宽限期；异常未来 End 已在 RobustMaxEnd 剔除
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: new DateTime(2026, 12, 5, 10, 0, 0),
            Cnt: 115,
            NullSp: 1,
            ScoredMissingSp: 0);
        Assert.True(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_False_WhenScoredMissingSp()
    {
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: new DateTime(2026, 11, 20, 10, 0, 0),
            Cnt: 100,
            NullSp: 2,
            ScoredMissingSp: 2);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_False_WhenStillWithinOneDayOfRobustEnd()
    {
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: Now.AddHours(-12),
            Cnt: 50,
            NullSp: 0,
            ScoredMissingSp: 0);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_True_AllowsSmallCancelledNullSp_AfterGrace()
    {
        // 26119：5/308 ≈ 1.6% 空 SP（延期/取消），稳健截止已过宽限期 → 应算收完
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: new DateTime(2026, 11, 30, 7, 20, 0),
            Cnt: 308,
            NullSp: 5,
            ScoredMissingSp: 0);
        Assert.True(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_False_WhenNoRobustEnd()
    {
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: null,
            Cnt: 10,
            NullSp: 0,
            ScoredMissingSp: 0);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_True_WhenAllHaveSp_AfterOneDay()
    {
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: Now.AddDays(-2),
            Cnt: 100,
            NullSp: 0,
            ScoredMissingSp: 0);
        Assert.True(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_False_WithinGrace_EvenIfNullSpRatioLow()
    {
        // 26124 类：3/277 ≈ 1.1% ≤5%，但稳健截止仅 3 天前 → 宽限期内须续抓
        Assert.Equal(5, BdHistoryExpectCompletion.ShortGapGraceDays);
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: Now.AddDays(-3),
            Cnt: 277,
            NullSp: 3,
            ScoredMissingSp: 0);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_False_WithinGrace_AtGraceBoundaryDay()
    {
        // 恰好 ShortGapGraceDays 天前：robustMax >= now-5 → 仍在宽限窗口
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: Now.AddDays(-BdHistoryExpectCompletion.ShortGapGraceDays),
            Cnt: 200,
            NullSp: 1,
            ScoredMissingSp: 0);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_True_AfterGrace_WhenNullSpRatioAtOrBelow5Pct()
    {
        // 宽限期外（6 天前）且 5/100 = 5% 未超过 MaxNullSpRatio → 收完
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: Now.AddDays(-(BdHistoryExpectCompletion.ShortGapGraceDays + 1)),
            Cnt: 100,
            NullSp: 5,
            ScoredMissingSp: 0);
        Assert.True(BdHistoryExpectCompletion.IsDone(Now, input));
    }

    [Fact]
    public void IsDone_False_AfterGrace_WhenNullSpRatioAbove5Pct()
    {
        var input = new BdHistoryExpectCompletion.Input(
            RobustMaxEnd: Now.AddDays(-(BdHistoryExpectCompletion.ShortGapGraceDays + 1)),
            Cnt: 100,
            NullSp: 6,
            ScoredMissingSp: 0);
        Assert.False(BdHistoryExpectCompletion.IsDone(Now, input));
    }
}
