using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>双概率验收评估纯函数锁定测试：不连生产库。与改 Current 的测试串行，避免静态证据竞态。</summary>
[Collection("BdAcceptanceEvidence")]
public class BdDualProbAcceptanceEvalTests
{
    private static BdDualProbAcceptanceEval.BetRow Bet(
        long id, decimal model, decimal market, bool hit, decimal? finalOdds,
        string kind = "steady", decimal? resultSp = null)
        => new(id, DateTime.Today, kind, id, id.ToString(), "H", "A", '3', '3', 0m,
            model, market, hit, finalOdds, resultSp ?? finalOdds, 2.0m);

    [Fact]
    public void Edge_Is_Model_Minus_Market_In_Percentage_Points()
    {
        Assert.Equal(5.5m, BdDualProbAcceptanceEval.EdgePoints(50.0m, 44.5m));
        Assert.Equal(-2.9m, BdDualProbAcceptanceEval.EdgePoints(48.5m, 51.4m));
        Assert.Equal(0.485m, BdDualProbAcceptanceEval.ModelProbDecimal(48.5m));
    }

    [Theory]
    [InlineData(-5.0, 0)]   // 边界：-5 → 第一档
    [InlineData(-5.01, 0)]
    [InlineData(-4.99, 1)]
    [InlineData(0.0, 1)]    // 边界：0 → 第二档
    [InlineData(0.01, 2)]
    [InlineData(5.0, 2)]    // 边界：5 → 第三档
    [InlineData(5.01, 3)]
    public void Interval_Bucket_Boundary_Assignment(decimal edge, int expectIdx)
        => Assert.Equal(expectIdx, BdDualProbAcceptanceEval.IntervalBucketIndex(edge));

    [Fact]
    public void Roi_Hit_Uses_FinalOdds_Miss_Zero_Denom_All_Settled()
    {
        // 2 注：1 中 FinalOdds=3 → 合计 3；分母 2 → ROI 1.5
        var rows = new[]
        {
            Bet(1, 50m, 40m, hit: true, finalOdds: 3m),
            Bet(2, 50m, 40m, hit: false, finalOdds: null)
        };
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.Equal(2, s.SampleCount);
        Assert.Equal(1, s.Hits);
        Assert.Equal(0, s.HitMissingFinalOdds);
        Assert.Equal(1.5m, s.RoiFinal);
        Assert.Equal(FinalPriceMath.Roi(2, 3m), s.RoiFinal);
    }

    [Fact]
    public void Hit_Missing_FinalOdds_Counted_Separately_Not_Invented_As_Zero_Return_Line()
    {
        var rows = new[]
        {
            Bet(1, 50m, 40m, hit: true, finalOdds: 4m),
            Bet(2, 50m, 40m, hit: true, finalOdds: null), // 缺开奖 SP
            Bet(3, 50m, 40m, hit: false, finalOdds: null)
        };
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.Equal(2, s.Hits);
        Assert.Equal(1, s.HitMissingFinalOdds);
        // 分子只有 4，分母 3 → ROI 与 ISNULL 数值相同，但缺 SP 命中单独计数
        Assert.Equal(FinalPriceMath.Roi(3, 4m), s.RoiFinal);
        Assert.Equal(1, s.AvgPxSpN); // 只有有 SP 的命中进 avg(p×SP)
    }

    [Fact]
    public void Monotonic_Constructed_Data_Shows_Increasing_Roi_Order()
    {
        // 低 edge 全不中 ROI=0；高 edge 全中 SP=3 ROI=3
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 5; i++)
            rows.Add(Bet(100 + i, 40m, 50m, hit: false, finalOdds: null)); // edge=-10
        for (var i = 0; i < 5; i++)
            rows.Add(Bet(200 + i, 55m, 45m, hit: true, finalOdds: 3m)); // edge=+10
        var s = BdDualProbAcceptanceEval.Evaluate(rows, smallNThreshold: 1);
        Assert.Equal(2, s.SignBuckets.Count);
        Assert.True(s.SignBuckets[0].RoiFinal > s.SignBuckets[1].RoiFinal); // edge>0 ROI > edge<=0
        var desc = BdDualProbAcceptanceEval.DescribeObservedMonotonicity(s.IntervalBuckets);
        Assert.Contains("非严格递减", desc); // edge 升序档 ROI 升 → 非递减
    }

    [Fact]
    public void NonMonotonic_Constructed_Data_Observed()
    {
        // edge 升序：高 ROI → 低 ROI → 高 ROI
        var rows = new List<BdDualProbAcceptanceEval.BetRow>
        {
            Bet(1, 40m, 50m, true, 5m),  // edge -10 → 高回报
            Bet(2, 40m, 50m, true, 5m),
            Bet(3, 48m, 50m, false, null), // edge -2
            Bet(4, 48m, 50m, false, null),
            Bet(5, 52m, 50m, false, null), // edge +2
            Bet(6, 52m, 50m, false, null),
            Bet(7, 60m, 50m, true, 5m),  // edge +10
            Bet(8, 60m, 50m, true, 5m)
        };
        var s = BdDualProbAcceptanceEval.Evaluate(rows, smallNThreshold: 1);
        var desc = BdDualProbAcceptanceEval.DescribeObservedMonotonicity(s.IntervalBuckets);
        Assert.Contains("非单调", desc);
    }

    [Fact]
    public void Below_200_Marked_Insufficient_No_Pass_Declaration()
    {
        BdTicketAcceptance.ReplaceEvidence(BdTicketAcceptance.WinSev25Data_20261214);
        var rows = Enumerable.Range(1, 50).Select(i => Bet(i, 50m, 45m, i % 2 == 0, i % 2 == 0 ? 2.1m : null));
        var before = BdTicketAcceptance.Current.DualProbSettledSamples;
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.True(s.SampleBelowFloor);
        Assert.Equal(50, s.SampleCount);
        Assert.False(s.DeclaresAcceptancePass);
        Assert.Null(s.DeclaresPositiveExpectationProven);
        Assert.Contains("样本不足", s.SampleFloorNote);
        Assert.Equal(before, BdTicketAcceptance.Current.DualProbSettledSamples);
        Assert.False(BdTicketAcceptance.Current.Passed);
    }

    [Fact]
    public void Evaluate_Does_Not_Call_ReplaceEvidence_Semantics()
    {
        BdTicketAcceptance.ReplaceEvidence(BdTicketAcceptance.WinSev25Data_20261214);
        var marker = BdTicketAcceptance.Current.DualProbSettledSamples;
        var edgeFlag = BdTicketAcceptance.Current.EdgeBucketsMonotonicOrInconclusive;
        var pos = BdTicketAcceptance.Current.PositiveExpectationProven;
        _ = BdDualProbAcceptanceEval.Evaluate(new[] { Bet(1, 50m, 40m, true, 2m) });
        Assert.Equal(marker, BdTicketAcceptance.Current.DualProbSettledSamples);
        Assert.Equal(edgeFlag, BdTicketAcceptance.Current.EdgeBucketsMonotonicOrInconclusive);
        Assert.Equal(pos, BdTicketAcceptance.Current.PositiveExpectationProven);
    }

    [Fact]
    public void Kind_Counts_Steady_And_Reverse()
    {
        var rows = new[]
        {
            Bet(1, 50m, 40m, true, 2m, "steady"),
            Bet(2, 50m, 40m, false, null, "reverse"),
            Bet(3, 50m, 40m, false, null, "steady")
        };
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.Equal(2, s.SteadyCount);
        Assert.Equal(1, s.ReverseCount);
    }

    [Fact]
    public void AvgPxSp_Uses_Model_Decimal_Times_FinalOdds()
    {
        // 一命中：p=50% → 0.5 * 2.0 = 1.0
        var s = BdDualProbAcceptanceEval.Evaluate(new[] { Bet(1, 50m, 40m, true, 2.0m) });
        Assert.Equal(1.0m, s.AvgPxSp);
        Assert.Equal(1, s.AvgPxSpN);
    }

    [Fact]
    public void ResolveSide_Prefers_HandicapSide()
    {
        Assert.Equal('0', BdDualProbAcceptanceEval.ResolveSide('0', '3'));
        Assert.Equal('3', BdDualProbAcceptanceEval.ResolveSide(null, '3'));
    }
}
