namespace AiFootBall.Core.Models;

/// <summary>
/// 北单双概率已结算样本的只读验收评估（纯函数）。
/// 不写库、不改 <see cref="BdTicketAcceptance.Current"/>、不宣布 PositiveExpectationProven。
/// edge 分档边界为「候选口径，待用户确认」。
/// </summary>
public static class BdDualProbAcceptanceEval
{
    /// <summary>输入一行双概率已结算注（概率为 0~100 百分数）。</summary>
    public sealed record BetRow(
        long PickId,
        DateTime? PickDate,
        string? Kind,
        long? MatchId,
        string? MatchNo,
        string? HomeTeam,
        string? AwayTeam,
        char? HandicapSide,
        char? Side,
        decimal? Handicap,
        decimal HandicapModelProb,
        decimal HandicapMarketProb,
        bool? Hit,
        decimal? FinalOdds,
        decimal? ResultSp,
        decimal? HandicapOdds);

    public sealed record BucketStat(
        string Label,
        decimal? EdgeMinExclusive,
        decimal? EdgeMaxInclusive,
        int N,
        int Hits,
        int HitMissingFinalOdds,
        decimal HitRatePct,
        decimal RoiFinal,
        decimal? AvgPxSp,
        int AvgPxSpN,
        bool SmallN);

    public sealed record SignBucketStat(
        string Label,
        int N,
        int Hits,
        decimal HitRatePct,
        decimal RoiFinal,
        decimal? AvgPxSp,
        int AvgPxSpN);

    public sealed record Summary
    {
        public int SampleCount { get; init; }
        public int SteadyCount { get; init; }
        public int ReverseCount { get; init; }
        public int OtherKindCount { get; init; }
        public int Hits { get; init; }
        public int HitMissingFinalOdds { get; init; }
        public int FinalOddsVsResultSpChecked { get; init; }
        public int FinalOddsVsResultSpMismatch { get; init; }
        public decimal HitRatePct { get; init; }
        /// <summary>RoiFinal 口径：命中开奖 SP 合计 ÷ 全部已结算注；缺 FinalOdds 的命中不进分子（与 ISNULL 数值等同），并单独计数。</summary>
        public decimal RoiFinal { get; init; }
        /// <summary>avg(模型概率小数 × 开奖 SP)；仅对有开奖 SP 的命中注；N 见 AvgPxSpN。</summary>
        public decimal? AvgPxSp { get; init; }
        public int AvgPxSpN { get; init; }
        public decimal EdgeMean { get; init; }
        public bool SampleBelowFloor { get; init; }
        public int MinFloor { get; init; } = BdTicketAcceptance.MinDualProbSettledSamples;
        public string SampleFloorNote { get; init; } = "";
        public IReadOnlyList<SignBucketStat> SignBuckets { get; init; } = Array.Empty<SignBucketStat>();
        public IReadOnlyList<BucketStat> IntervalBuckets { get; init; } = Array.Empty<BucketStat>();
        public IReadOnlyList<BucketStat> QuantileBuckets { get; init; } = Array.Empty<BucketStat>();
        public string ObservedRoiOrderSign { get; init; } = "";
        public string ObservedRoiOrderIntervals { get; init; } = "";
        public string MonotonicityNote { get; init; } =
            "是否算单调的判定标准尚未由用户确认；样本不足时结论为「无法判定」。本工具只描述观察到的 ROI 顺序。";
        public string PositiveExpectationNote { get; init; } =
            "只报告 ROI 与 avg(p×SP) 数值；不自行宣布 PositiveExpectationProven=true。";
        public string BucketBoundaryNote { get; init; } =
            "分档边界为候选口径，待用户确认（非已确认验收口径）。";
        /// <summary>始终 false：本工具不下验收通过结论。</summary>
        public bool DeclaresAcceptancePass { get; init; }
        /// <summary>始终 null：本工具不改冻结证据。</summary>
        public bool? DeclaresPositiveExpectationProven { get; init; }
    }

    /// <summary>edge（百分点）= ModelProb − MarketProb。概率已是 0~100。</summary>
    public static decimal EdgePoints(decimal modelProbPct, decimal marketProbPct)
        => modelProbPct - marketProbPct;

    public static decimal ModelProbDecimal(decimal modelProbPct) => modelProbPct / 100m;

    /// <summary>推荐方向：HandicapSide 优先，否则 Side。</summary>
    public static char? ResolveSide(char? handicapSide, char? side)
        => handicapSide is char hs ? hs : side;

    /// <summary>
    /// 候选区间分档（待用户确认）：(-∞,-5]、(-5,0]、(0,5]、(5,+∞)。
    /// 边界值：edge==-5 → 第一档；edge==0 → 第二档；edge==5 → 第三档。
    /// </summary>
    public static readonly (string Label, decimal? MinExcl, decimal? MaxIncl)[] CandidateIntervalBounds =
    {
        ("(-inf,-5]", null, -5m),
        ("(-5,0]", -5m, 0m),
        ("(0,5]", 0m, 5m),
        ("(5,+inf)", 5m, null)
    };

    public static int IntervalBucketIndex(decimal edge)
    {
        if (edge <= -5m) return 0;
        if (edge <= 0m) return 1;
        if (edge <= 5m) return 2;
        return 3;
    }

    public static Summary Evaluate(
        IEnumerable<BetRow> rows,
        int smallNThreshold = 20,
        int quantileParts = 4)
    {
        var list = rows.ToList();
        var n = list.Count;
        var below = n < BdTicketAcceptance.MinDualProbSettledSamples;

        var steady = list.Count(r => string.Equals(r.Kind, "steady", StringComparison.OrdinalIgnoreCase));
        var reverse = list.Count(r => string.Equals(r.Kind, "reverse", StringComparison.OrdinalIgnoreCase));
        var other = n - steady - reverse;

        int hits = 0, missSp = 0, spCheck = 0, spMismatch = 0;
        decimal finalOddsSum = 0m;
        decimal pxSum = 0m;
        int pxN = 0;
        decimal edgeSum = 0m;

        var enriched = new List<(BetRow Row, decimal Edge, bool Hit, bool HasFinalSp, decimal? PaySp)>();
        foreach (var r in list)
        {
            var edge = EdgePoints(r.HandicapModelProb, r.HandicapMarketProb);
            edgeSum += edge;
            var hit = r.Hit == true;
            if (hit) hits++;

            decimal? pay = null;
            if (hit)
            {
                if (r.FinalOdds is > 1m) pay = r.FinalOdds;
                else missSp++;

                if (r.FinalOdds is decimal fo && r.ResultSp is decimal rs)
                {
                    spCheck++;
                    if (fo != rs) spMismatch++;
                }
            }

            if (pay is decimal p)
            {
                finalOddsSum += p;
                pxSum += ModelProbDecimal(r.HandicapModelProb) * p;
                pxN++;
            }

            enriched.Add((r, edge, hit, pay is not null, pay));
        }

        var roi = FinalPriceMath.Roi(n, finalOddsSum);
        var hitRate = n <= 0 ? 0m : Math.Round(hits * 100m / n, 2);
        var avgPx = pxN > 0 ? Math.Round(pxSum / pxN, 4) : (decimal?)null;
        var edgeMean = n > 0 ? Math.Round(edgeSum / n, 4) : 0m;

        // Sign buckets (candidate)
        var pos = enriched.Where(x => x.Edge > 0).ToList();
        var nonPos = enriched.Where(x => x.Edge <= 0).ToList();
        var signBuckets = new[]
        {
            StatSign("edge>0 (candidate)", pos),
            StatSign("edge<=0 (candidate)", nonPos)
        };
        var signOrder = string.Join(" → ", signBuckets.Select(b => $"{b.Label}:{b.RoiFinal}"));

        // Interval buckets (candidate)
        var intervalBuckets = new List<BucketStat>();
        for (var i = 0; i < CandidateIntervalBounds.Length; i++)
        {
            var (label, minEx, maxIn) = CandidateIntervalBounds[i];
            var xs = enriched.Where(x => IntervalBucketIndex(x.Edge) == i).ToList();
            intervalBuckets.Add(StatInterval(label, minEx, maxIn, xs, smallNThreshold));
        }
        var intervalOrder = string.Join(" → ", intervalBuckets.Select(b => $"{b.Label}:{b.RoiFinal}"));

        // Quantile buckets (candidate): equal-count by edge ascending
        var quantileBuckets = BuildQuantileBuckets(enriched, quantileParts, smallNThreshold);

        return new Summary
        {
            SampleCount = n,
            SteadyCount = steady,
            ReverseCount = reverse,
            OtherKindCount = other,
            Hits = hits,
            HitMissingFinalOdds = missSp,
            FinalOddsVsResultSpChecked = spCheck,
            FinalOddsVsResultSpMismatch = spMismatch,
            HitRatePct = hitRate,
            RoiFinal = roi,
            AvgPxSp = avgPx,
            AvgPxSpN = pxN,
            EdgeMean = edgeMean,
            SampleBelowFloor = below,
            SampleFloorNote = below
                ? $"样本 {n} < {BdTicketAcceptance.MinDualProbSettledSamples}，样本不足；不下验收通过结论。"
                : $"样本 {n} ≥ {BdTicketAcceptance.MinDualProbSettledSamples}（仍须用户确认分档/单调/正期望标准后才能验收）。",
            SignBuckets = signBuckets,
            IntervalBuckets = intervalBuckets,
            QuantileBuckets = quantileBuckets,
            ObservedRoiOrderSign = signOrder,
            ObservedRoiOrderIntervals = intervalOrder,
            DeclaresAcceptancePass = false,
            DeclaresPositiveExpectationProven = null
        };
    }

    /// <summary>描述各档 ROI 从低 edge 到高 edge 是否严格递增；不作为用户确认的「单调」标准。</summary>
    public static string DescribeObservedMonotonicity(IReadOnlyList<BucketStat> bucketsSortedLowToHighEdge)
    {
        var usable = bucketsSortedLowToHighEdge.Where(b => b.N > 0).ToList();
        if (usable.Count < 2) return "无法判定（有效档不足 2）";
        var rois = usable.Select(b => b.RoiFinal).ToList();
        var nonDec = true;
        var nonInc = true;
        for (var i = 1; i < rois.Count; i++)
        {
            if (rois[i] < rois[i - 1]) nonDec = false;
            if (rois[i] > rois[i - 1]) nonInc = false;
        }
        if (nonDec && rois.Distinct().Count() > 1) return "观察到 ROI 随 edge 档非严格递减（候选描述，非用户确认标准）";
        if (nonInc && rois.Distinct().Count() > 1) return "观察到 ROI 随 edge 档非严格递增（候选描述，非用户确认标准）";
        if (rois.Distinct().Count() == 1) return "各档 ROI 相同（无法谈单调）";
        return "观察到 ROI 随 edge 档非单调（候选描述，非用户确认标准）";
    }

    private static SignBucketStat StatSign(string label, List<(BetRow Row, decimal Edge, bool Hit, bool HasFinalSp, decimal? PaySp)> xs)
    {
        var n = xs.Count;
        var hits = xs.Count(x => x.Hit);
        var sum = xs.Where(x => x.HasFinalSp).Sum(x => x.PaySp!.Value);
        var px = xs.Where(x => x.HasFinalSp).Select(x => ModelProbDecimal(x.Row.HandicapModelProb) * x.PaySp!.Value).ToList();
        return new SignBucketStat(
            label, n, hits,
            n <= 0 ? 0m : Math.Round(hits * 100m / n, 2),
            FinalPriceMath.Roi(n, sum),
            px.Count > 0 ? Math.Round(px.Average(), 4) : null,
            px.Count);
    }

    private static BucketStat StatInterval(
        string label, decimal? minEx, decimal? maxIn,
        List<(BetRow Row, decimal Edge, bool Hit, bool HasFinalSp, decimal? PaySp)> xs,
        int smallN)
    {
        var n = xs.Count;
        var hits = xs.Count(x => x.Hit);
        var miss = xs.Count(x => x.Hit && !x.HasFinalSp);
        var sum = xs.Where(x => x.HasFinalSp).Sum(x => x.PaySp!.Value);
        var px = xs.Where(x => x.HasFinalSp).Select(x => ModelProbDecimal(x.Row.HandicapModelProb) * x.PaySp!.Value).ToList();
        return new BucketStat(
            label, minEx, maxIn, n, hits, miss,
            n <= 0 ? 0m : Math.Round(hits * 100m / n, 2),
            FinalPriceMath.Roi(n, sum),
            px.Count > 0 ? Math.Round(px.Average(), 4) : null,
            px.Count,
            n > 0 && n < smallN);
    }

    private static List<BucketStat> BuildQuantileBuckets(
        List<(BetRow Row, decimal Edge, bool Hit, bool HasFinalSp, decimal? PaySp)> enriched,
        int parts,
        int smallN)
    {
        parts = Math.Clamp(parts, 2, 10);
        if (enriched.Count == 0) return new List<BucketStat>();
        var ordered = enriched.OrderBy(x => x.Edge).ThenBy(x => x.Row.PickId).ToList();
        var list = new List<BucketStat>();
        for (var q = 0; q < parts; q++)
        {
            var start = q * ordered.Count / parts;
            var end = (q + 1) * ordered.Count / parts;
            var slice = ordered.Skip(start).Take(end - start).ToList();
            var eMin = slice.Count > 0 ? slice.Min(x => x.Edge) : (decimal?)null;
            var eMax = slice.Count > 0 ? slice.Max(x => x.Edge) : (decimal?)null;
            var label = $"Q{q + 1}/{parts} edge[{eMin},{eMax}] (candidate)";
            list.Add(StatInterval(label, eMin is null ? null : eMin - 0.0001m, eMax, slice, smallN));
        }
        return list;
    }
}
