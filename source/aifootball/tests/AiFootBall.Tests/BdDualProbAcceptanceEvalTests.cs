using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>双概率验收评估口径锁定（2026-12-15 17:17 接受建议）。不连生产库。</summary>
[Collection("BdAcceptanceEvidence")]
public class BdDualProbAcceptanceEvalTests
{
    private static BdDualProbAcceptanceEval.BetRow Bet(
        long id, decimal model, decimal market, bool hit, decimal? finalOdds,
        string kind = "steady", decimal? resultSp = null, decimal? handicapOdds = 9.99m,
        decimal? resolvedPaySp = null, string? paySource = null)
        => new(id, DateTime.Today, kind, id, id.ToString(), "H", "A", '3', '3', 0m,
            model, market, hit, finalOdds, resultSp, handicapOdds, resolvedPaySp, paySource);

    [Fact]
    public void Edge_Is_Model_Minus_Market_In_Percentage_Points()
    {
        Assert.Equal(5.5m, BdDualProbAcceptanceEval.EdgePoints(50.0m, 44.5m));
        Assert.Equal(0.485m, BdDualProbAcceptanceEval.ModelProbDecimal(48.5m));
    }

    [Fact]
    public void Missing_FinalOdds_Uses_Unique_ResultSp()
    {
        var (pay, src) = BdDualProbAcceptanceEval.ResolvePaySp(
            hit: true, finalOdds: null, handicapOddsIgnored: 9.99m, resultSpCandidates: new[] { 2.40m });
        Assert.Equal(2.40m, pay);
        Assert.Equal(BdDualProbAcceptanceEval.PaySourceHistoryResultSp, src);

        var row = Bet(1, 50m, 40m, true, null, resultSp: 2.40m);
        var s = BdDualProbAcceptanceEval.Evaluate(new[] { row });
        Assert.Equal(1, s.HitsWithPaySp);
        Assert.Equal(2.40m, s.RoiFinal); // 1 settled, pay 2.4
        Assert.Equal(1, s.PaySources.HistoryResultSp);
    }

    [Fact]
    public void Missing_FinalOdds_And_No_ResultSp_Excluded_From_Numerator()
    {
        var rows = new[]
        {
            Bet(1, 50m, 40m, true, 4m),
            Bet(2, 50m, 40m, true, null, resultSp: null),
            Bet(3, 50m, 40m, false, null)
        };
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.Equal(1, s.HitMissingPaySp);
        Assert.Equal(FinalPriceMath.Roi(3, 4m), s.RoiFinal);
        Assert.Equal(1, s.PaySources.Missing);
    }

    [Fact]
    public void HandicapOdds_Never_Used_As_PaySp()
    {
        var (pay, src) = BdDualProbAcceptanceEval.ResolvePaySp(
            true, null, handicapOddsIgnored: 3.33m, resultSpCandidates: Array.Empty<decimal>());
        Assert.Null(pay);
        Assert.Equal(BdDualProbAcceptanceEval.PaySourceMissing, src);
        Assert.NotEqual(3.33m, pay);
    }

    [Fact]
    public void Ambiguous_ResultSp_Candidates_Marked()
    {
        var (pay, src) = BdDualProbAcceptanceEval.ResolvePaySp(
            true, null, null, new[] { 2.1m, 2.5m });
        Assert.Null(pay);
        Assert.Equal(BdDualProbAcceptanceEval.PaySourceAmbiguous, src);

        var row = Bet(1, 50m, 40m, true, null, resolvedPaySp: null,
            paySource: BdDualProbAcceptanceEval.PaySourceAmbiguous);
        var s = BdDualProbAcceptanceEval.Evaluate(new[] { row });
        Assert.Equal(1, s.HitAmbiguousPaySp);
        Assert.Equal(0m, s.RoiFinal);
    }

    [Theory]
    [InlineData(-5.0, 0)]
    [InlineData(0.0, 1)]
    [InlineData(5.0, 2)]
    [InlineData(5.01, 3)]
    public void Contrast_Interval_Boundaries(decimal edge, int idx)
        => Assert.Equal(idx, BdDualProbAcceptanceEval.IntervalBucketIndex(edge));

    [Fact]
    public void Primary_Buckets_Are_Sign_Contrast_Marked()
    {
        var rows = new[]
        {
            Bet(1, 40m, 50m, false, null), // edge -10
            Bet(2, 55m, 45m, true, 2m)     // edge +10
        };
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.Equal(2, s.PrimarySignBuckets.Count);
        Assert.All(s.PrimarySignBuckets, b => Assert.Equal("primary", b.Role));
        Assert.All(s.ContrastIntervalBuckets, b => Assert.Equal("contrast", b.Role));
        Assert.All(s.ContrastQuantileBuckets, b => Assert.Equal("contrast", b.Role));
        Assert.Contains("edge<=0", s.PrimarySignBuckets[0].Label);
        Assert.Contains("edge>0", s.PrimarySignBuckets[1].Label);
    }

    [Fact]
    public void Monotonic_When_Pos_Roi_Ge_NonPos_And_Sample_Ge_200()
    {
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(1000 + i, 40m, 50m, false, null)); // edge<=0, ROI 0
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(2000 + i, 55m, 45m, true, 3m)); // edge>0, ROI 3
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 20);
        Assert.False(s.SampleBelowFloor);
        Assert.Equal(BdDualProbAcceptanceEval.VerdictMonotonic, s.MonotonicityVerdict);
    }

    [Fact]
    public void NonMonotonic_When_Pos_Roi_Lower()
    {
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(1000 + i, 40m, 50m, true, 3m)); // edge<=0 high ROI
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(2000 + i, 55m, 45m, false, null)); // edge>0 ROI 0
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 20);
        Assert.Equal(BdDualProbAcceptanceEval.VerdictNonMonotonic, s.MonotonicityVerdict);
    }

    [Fact]
    public void Monotonic_Inconclusive_When_Sample_Below_200()
    {
        var rows = Enumerable.Range(1, 50)
            .Select(i => Bet(i, i % 2 == 0 ? 55m : 40m, 45m, i % 3 == 0, i % 3 == 0 ? 2m : null));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.Equal(BdDualProbAcceptanceEval.VerdictInconclusive, s.MonotonicityVerdict);
        Assert.Contains("200", s.MonotonicityDetail);
    }

    [Fact]
    public void Monotonic_Inconclusive_When_Bucket_Too_Small()
    {
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 190; i++)
            rows.Add(Bet(1000 + i, 40m, 50m, false, null));
        for (var i = 0; i < 10; i++)
            rows.Add(Bet(2000 + i, 55m, 45m, true, 2m)); // edge>0 only 10 < 20
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 20);
        Assert.Equal(200, s.SampleCount);
        Assert.Equal(BdDualProbAcceptanceEval.VerdictInconclusive, s.MonotonicityVerdict);
        Assert.Contains("SuggestedMinPerBucket", s.MonotonicityDetail);
    }

    [Fact]
    public void PositiveExpectation_Below_200_Is_Inconclusive()
    {
        var rows = Enumerable.Range(1, 50).Select(i => Bet(i, 55m, 40m, true, 3m));
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveSample, s.PositiveExpectationVerdict);
        Assert.Null(s.DeclaresPositiveExpectationProven);
        Assert.False(s.DeclaresAcceptancePass);
    }

    [Fact]
    public void PositiveExpectation_Missing_Roi_Or_Avg_Not_Proven()
    {
        // 200 注全不中 → Roi=0 avg null
        var rows = Enumerable.Range(1, 200).Select(i => Bet(i, 55m, 40m, false, null));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.True(s.SampleGe200);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpNotProven, s.PositiveExpectationVerdict);
    }

    [Fact]
    public void PositiveExpectation_Coverage_Threshold_Unconfirmed_Blocks_Proven()
    {
        // 200 注全中 SP=3，模型 50% → avg(p×SP)=1.5，Roi=3；覆盖率 100%
        // 但阈值未确认 → 无法判定（覆盖率），不得宣布证明
        var rows = Enumerable.Range(1, 200).Select(i => Bet(i, 50m, 40m, true, 3m));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.True(s.SampleGe200);
        Assert.True(s.RoiFinalGt1);
        Assert.True(s.AvgPxSpGt1);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveCoverage, s.PositiveExpectationVerdict);
        Assert.Null(s.DeclaresPositiveExpectationProven);
        Assert.False(BdDualProbAcceptanceEval.CoverageThresholdUserConfirmed);
    }

    [Fact]
    public void Evaluate_Does_Not_Mutate_Frozen_Evidence()
    {
        BdTicketAcceptance.ReplaceEvidence(BdTicketAcceptance.WinSev25Data_20261214);
        var marker = BdTicketAcceptance.Current.DualProbSettledSamples;
        _ = BdDualProbAcceptanceEval.Evaluate(new[] { Bet(1, 50m, 40m, true, 2m) });
        Assert.Equal(marker, BdTicketAcceptance.Current.DualProbSettledSamples);
        Assert.Equal(200, BdTicketAcceptance.MinDualProbSettledSamples);
    }

    [Fact]
    public void Kind_Counts_Steady_And_Reverse()
    {
        var s = BdDualProbAcceptanceEval.Evaluate(new[]
        {
            Bet(1, 50m, 40m, true, 2m, "steady"),
            Bet(2, 50m, 40m, false, null, "reverse")
        });
        Assert.Equal(1, s.SteadyCount);
        Assert.Equal(1, s.ReverseCount);
    }
}
