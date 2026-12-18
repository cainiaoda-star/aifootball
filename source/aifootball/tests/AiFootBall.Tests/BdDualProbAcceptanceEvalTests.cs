using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>双概率验收评估口径锁定（2026-12-15 17:17 接受建议 + 覆盖率阈值 95%）。不连生产库。</summary>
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
    public void PositiveExpectation_Below_200_Even_With_High_Coverage_Is_Inconclusive()
    {
        // 当前 78 形态：覆盖率可高可低，样本不足优先 → 无法判定
        var rows = Enumerable.Range(1, 78).Select(i => Bet(i, 55m, 40m, true, 3m));
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.Equal(78, s.SampleCount);
        Assert.True(s.CoverageMeetsThreshold);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveSample, s.PositiveExpectationVerdict);
    }

    [Fact]
    public void PositiveExpectation_Zero_Hits_Coverage_Insufficient()
    {
        // 命中 0 → 覆盖率不足，不抛异常；满 200 时亦无法判定（覆盖率不足）而非未证明
        var rows = Enumerable.Range(1, 200).Select(i => Bet(i, 55m, 40m, false, null));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.True(s.SampleGe200);
        Assert.Equal(0, s.Hits);
        Assert.Equal(0m, s.FinalSpCoverageRatio);
        Assert.False(s.CoverageMeetsThreshold);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveCoverage, s.PositiveExpectationVerdict);
        Assert.Contains("覆盖率不足", s.PositiveExpectationDetail);
    }

    [Fact]
    public void PositiveExpectation_Coverage_Insufficient_Before_Roi_Is_Inconclusive()
    {
        // 200 注：100 命中里仅 94 有 SP（94%），RoiFinal 观测会偏低；仍应判覆盖率不足而非未证明
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(1000 + i, 50m, 40m, false, null));
        for (var i = 0; i < 94; i++)
            rows.Add(Bet(2000 + i, 50m, 40m, true, 2m));
        for (var i = 0; i < 6; i++)
            rows.Add(Bet(3000 + i, 50m, 40m, true, null, resultSp: null));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.Equal(200, s.SampleCount);
        Assert.Equal(100, s.Hits);
        Assert.Equal(94, s.HitsWithPaySp);
        Assert.False(s.CoverageMeetsThreshold);
        Assert.True(s.RoiFinal <= 1m);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveCoverage, s.PositiveExpectationVerdict);
    }

    [Fact]
    public void PositiveExpectation_Coverage_Enough_But_Roi_Avg_Not_Proven()
    {
        // 覆盖 100%，但全不中以外：200 注里极少命中 SP 很低 → Roi/avg 未同时 >1 → 未证明
        // 构造：190 不中 + 10 命中 SP=1.5（覆盖 100%），RoiFinal=15/200=0.075，avg=0.5*1.5=0.75
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 190; i++)
            rows.Add(Bet(1000 + i, 50m, 40m, false, null));
        for (var i = 0; i < 10; i++)
            rows.Add(Bet(2000 + i, 50m, 40m, true, 1.5m));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.True(s.SampleGe200);
        Assert.True(s.CoverageMeetsThreshold);
        Assert.False(s.RoiFinalGt1);
        Assert.False(s.AvgPxSpGt1);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpNotProven, s.PositiveExpectationVerdict);
    }

    [Fact]
    public void PositiveExpectation_Coverage_Exactly_95_Percent_Meets()
    {
        Assert.True(BdDualProbAcceptanceEval.CoverageMeets(100, 95));
        Assert.False(BdDualProbAcceptanceEval.CoverageMeets(100, 94));

        // 200 注：100 不中 + 95 有 SP + 5 缺 SP；覆盖恰好 95%；SP=4 → 净 Roi/净 Ev 同时 >1 → 证明
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(1000 + i, 50m, 40m, false, null));
        for (var i = 0; i < 95; i++)
            rows.Add(Bet(2000 + i, 80m, 40m, true, 4m));
        for (var i = 0; i < 5; i++)
            rows.Add(Bet(3000 + i, 50m, 40m, true, null, resultSp: null));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.Equal(100, s.Hits);
        Assert.Equal(95, s.HitsWithPaySp);
        Assert.Equal(0.95m, s.FinalSpCoverageRatio);
        Assert.True(s.CoverageMeetsThreshold);
        Assert.True(s.NetRoiFinalGt1);
        Assert.True(s.NetEvGt1);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpProven, s.PositiveExpectationVerdict);
        Assert.False(s.DeclaresAcceptancePass);
        Assert.Null(s.DeclaresPositiveExpectationProven);
    }

    [Fact]
    public void PositiveExpectation_Coverage_94_Percent_Insufficient()
    {
        Assert.False(BdDualProbAcceptanceEval.CoverageMeets(100, 94));
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        for (var i = 0; i < 100; i++)
            rows.Add(Bet(1000 + i, 50m, 40m, false, null));
        for (var i = 0; i < 94; i++)
            rows.Add(Bet(2000 + i, 50m, 40m, true, 3m));
        for (var i = 0; i < 6; i++)
            rows.Add(Bet(3000 + i, 50m, 40m, true, null, resultSp: null));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.Equal(0.94m, s.FinalSpCoverageRatio);
        Assert.False(s.CoverageMeetsThreshold);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveCoverage, s.PositiveExpectationVerdict);
    }

    [Fact]
    public void PositiveExpectation_Rounding_Trap_9496_Is_Insufficient()
    {
        // 2362/2488 ≈ 0.9493569… 展示可近 94.9%；另一构造：2374/2500=0.9496 → 展示 95.0% 但未四舍五入 < 0.95
        Assert.False(BdDualProbAcceptanceEval.CoverageMeets(2500, 2374)); // 0.9496
        Assert.Equal(95.0m, Math.Round(2374m * 100m / 2500m, 1)); // 展示陷阱

        // 用较小可构造集合：命中 2500 过大；用 2374 有 SP + 126 缺 SP = 2500 命中，再加非命中凑样本?
        // 只需覆盖率判定：hits=2500 过大；改用 hits=2500 的 CoverageMeets 已断言。
        // Evaluate 路径：hits=2500 太大；用 1000 命中中 949 有 SP = 0.949 < 0.95，Round(94.9,1)=94.9
        // 提示词要 94.95%~95% 之间：2374/2500=0.9496，Round→95.0
        var rows = new List<BdDualProbAcceptanceEval.BetRow>();
        // 样本凑满 200 即可测判定；但覆盖率按命中：构造 2500 命中太大。用 200 样本、全部命中、189 有 SP?
        // 189/200=0.945。需要 ≈94.96%：找 n,k 使 k/n ∈ (0.9495, 0.95)
        // 2374/2500=0.9496。用 Evaluate 小规模：只测 CoverageMeets + 一个 Evaluate 用命中数较少但比值落入陷阱区间。
        // 9496/10000 太大。119/125 = 0.952。118/124 = 0.95161。
        // 94/99 ≈ 0.949494…；95/100=0.95。
        // 2374/2500 已在 CoverageMeets 断言。Evaluate：造 200 样本中 200 命中、189 有 SP？0.945。
        // 找 n<=200 命中：k/n in [0.9495, 0.95): n=200 → k=189 或 190。189/200=0.945。
        // n 必须较大。用 2500 命中不现实。提示词允许「例如命中数使比值约 94.96%」。
        // 构造：样本 = 2500 命中全中（再加 0 非命中）太大。改为直接 CoverageMeets + Evaluate 用 1250 命中?
        // 1187/1250 = 0.9496。样本至少 1250。
        for (var i = 0; i < 1187; i++)
            rows.Add(Bet(10000 + i, 50m, 40m, true, 3m));
        for (var i = 0; i < (1250 - 1187); i++)
            rows.Add(Bet(20000 + i, 50m, 40m, true, null, resultSp: null));
        // 凑满 >=200 已满足；样本=1250
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.Equal(1250, s.Hits);
        Assert.Equal(1187, s.HitsWithPaySp);
        Assert.Equal(1187m / 1250m, s.FinalSpCoverageRatio); // 0.9496
        Assert.Equal(95.0m, s.FinalSpCoveragePct); // 展示陷阱
        Assert.False(s.CoverageMeetsThreshold);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpInconclusiveCoverage, s.PositiveExpectationVerdict);
    }

    [Fact]
    public void PositiveExpectation_Full_Coverage_High_Roi_Is_Proven_Eval_Only()
    {
        // 原「阈值未确认」用例：200 全中 SP=3 → 评估层面证明正期望；仍不宣布验收通过
        Assert.True(BdDualProbAcceptanceEval.CoverageThresholdUserConfirmed);
        Assert.Equal(0.95m, BdDualProbAcceptanceEval.MinPaySpCoverage);
        var rows = Enumerable.Range(1, 200).Select(i => Bet(i, 80m, 40m, true, 3m));
        var s = BdDualProbAcceptanceEval.Evaluate(rows, suggestedMinPerBucket: 1);
        Assert.True(s.SampleGe200);
        Assert.True(s.CoverageMeetsThreshold);
        Assert.True(s.RoiFinalGt1);
        Assert.True(s.AvgPxSpGt1);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpProven, s.PositiveExpectationVerdict);
        Assert.Equal("无法判定（覆盖率不足）", BdDualProbAcceptanceEval.PosExpInconclusiveCoverage);
        Assert.Null(s.DeclaresPositiveExpectationProven);
        Assert.False(s.DeclaresAcceptancePass);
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
