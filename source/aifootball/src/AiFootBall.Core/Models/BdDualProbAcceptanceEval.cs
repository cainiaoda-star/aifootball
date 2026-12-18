namespace AiFootBall.Core.Models;

/// <summary>
/// 北单双概率已结算样本的只读验收评估（纯函数）。
/// 2026-12-15 17:17 用户接受建议口径（「按照你的建议来」）：正负主分档、单调不递减、
/// 正期望四项、缺 FinalOdds 按历史 ResultSp 只读入账。非验收通过；不改 200 / EvaluatePassed / 冻结证据。
/// 2026-12-15：用户授权安排开奖 SP 覆盖率正式阈值 95%（非用户逐字给出的数字）。
/// </summary>
public static class BdDualProbAcceptanceEval
{
    /// <summary>实现建议：每档最少注数；未由用户确认为正式门槛。</summary>
    public const int SuggestedMinPerBucket = 20;

    /// <summary>
    /// 开奖 SP 覆盖率正式阈值：有开奖 SP 入账的命中数 ÷ 全部命中数 ≥ 95% 视为「覆盖够」。
    /// 来源：2026-12-15 用户授权安排的正式阈值 95%（非用户逐字给出）。
    /// 理由：缺 SP 命中按 0 计入 RoiFinal，观测值是真实值下界；若缺 SP 的 SP 与已入账相近，
    /// 真实值约≈观测÷覆盖率。95% 时低估约 5.3%（90% 时约 11%）；再要求 98%/100% 则少数
    /// 长期缺失 ResultSp 会使判定长期无法进行。比较使用未四舍五入比值。
    /// </summary>
    public const decimal MinPaySpCoverage = 0.95m;

    /// <summary>覆盖率正式阈值已确定（2026-12-15 用户授权安排 95%）。</summary>
    public const bool CoverageThresholdUserConfirmed = true;

    public const string PaySourceFinalOdds = "FinalOdds";
    public const string PaySourceHistoryResultSp = "HistoryResultSp";
    public const string PaySourceMissing = "Missing";
    public const string PaySourceAmbiguous = "Ambiguous";
    public const string PaySourceNotHit = "NotHit";

    public const string VerdictMonotonic = "单调";
    public const string VerdictNonMonotonic = "不单调";
    public const string VerdictInconclusive = "无法判定";

    public const string PosExpInconclusiveSample = "无法判定";
    public const string PosExpNotProven = "未证明";
    public const string PosExpInconclusiveCoverage = "无法判定（覆盖率不足）";
    public const string PosExpProven = "证明正期望";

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
        decimal? HandicapOdds,
        /// <summary>已解析的入账开奖 SP（由 ResolvePaySp / 离线工具填入）。</summary>
        decimal? ResolvedPaySp = null,
        /// <summary>开奖 SP 来源：FinalOdds / HistoryResultSp / Missing / Ambiguous / NotHit。</summary>
        string? PaySpSource = null);

    public sealed record BucketStat(
        string Label,
        string Role,
        decimal? EdgeMinExclusive,
        decimal? EdgeMaxInclusive,
        int N,
        int Hits,
        int HitPayMissingOrAmbiguous,
        decimal HitRatePct,
        decimal RoiFinal,
        decimal? AvgPxSp,
        int AvgPxSpN,
        bool SmallN);

    public sealed record SignBucketStat(
        string Label,
        string Role,
        int N,
        int Hits,
        decimal HitRatePct,
        decimal RoiFinal,
        decimal? AvgPxSp,
        int AvgPxSpN,
        bool SmallN);

    public sealed record PaySourceCounts(
        int FinalOdds,
        int HistoryResultSp,
        int Missing,
        int Ambiguous,
        int NotHit);

    public sealed record Summary
    {
        public int SampleCount { get; init; }
        public int SteadyCount { get; init; }
        public int ReverseCount { get; init; }
        public int OtherKindCount { get; init; }
        public int Hits { get; init; }
        public int HitsWithPaySp { get; init; }
        public int HitMissingPaySp { get; init; }
        public int HitAmbiguousPaySp { get; init; }
        public PaySourceCounts PaySources { get; init; } = new(0, 0, 0, 0, 0);
        /// <summary>有开奖 SP 入账的命中数 ÷ 全部命中数（%，展示用，保留 1 位小数）。</summary>
        public decimal FinalSpCoveragePct { get; init; }
        /// <summary>未四舍五入覆盖率比值 hitsWithPay/hits；命中为 0 时为 0。</summary>
        public decimal FinalSpCoverageRatio { get; init; }
        /// <summary>未四舍五入比值 ≥ MinPaySpCoverage(0.95)；命中为 0 时为 false。</summary>
        public bool CoverageMeetsThreshold { get; init; }
        public int FinalOddsVsResultSpChecked { get; init; }
        public int FinalOddsVsResultSpMismatch { get; init; }
        public decimal HitRatePct { get; init; }
        public decimal RoiFinal { get; init; }
        /// <summary>毛 RoiFinal × 65%；正期望判定用本字段（2026-12-18 用户授权净口径）。</summary>
        public decimal NetRoiFinal { get; init; }
        public decimal? AvgPxSp { get; init; }
        /// <summary>avg(p×SP) × 65%；正期望判定用本字段。</summary>
        public decimal? NetEv { get; init; }
        public int AvgPxSpN { get; init; }
        public decimal EdgeMean { get; init; }
        public bool SampleBelowFloor { get; init; }
        public int MinFloor { get; init; } = BdTicketAcceptance.MinDualProbSettledSamples;
        public string SampleFloorNote { get; init; } = "";
        /// <summary>主分档：edge&gt;0 / edge&lt;=0。</summary>
        public IReadOnlyList<SignBucketStat> PrimarySignBuckets { get; init; } = Array.Empty<SignBucketStat>();
        /// <summary>对照：±5 区间。</summary>
        public IReadOnlyList<BucketStat> ContrastIntervalBuckets { get; init; } = Array.Empty<BucketStat>();
        /// <summary>对照：四分位。</summary>
        public IReadOnlyList<BucketStat> ContrastQuantileBuckets { get; init; } = Array.Empty<BucketStat>();
        public string MonotonicityVerdict { get; init; } = VerdictInconclusive;
        public string MonotonicityDetail { get; init; } = "";
        public string PositiveExpectationVerdict { get; init; } = PosExpInconclusiveSample;
        public string PositiveExpectationDetail { get; init; } = "";
        public bool SampleGe200 { get; init; }
        public bool RoiFinalGt1 { get; init; }
        public bool AvgPxSpGt1 { get; init; }
        public bool NetRoiFinalGt1 { get; init; }
        public bool NetEvGt1 { get; init; }
        public string JudgmentBasisNote { get; init; } =
            "正期望判定口径：NetRoiFinal 与 NetEv（×65% 北单返奖率），2026-12-18 用户授权。";
        public int SuggestedMinPerBucketValue { get; init; } = BdDualProbAcceptanceEval.SuggestedMinPerBucket;
        public string SuggestedMinPerBucketNote { get; init; } =
            "SuggestedMinPerBucket 默认 20 为实现建议，未由用户确认为正式门槛。";
        public decimal MinPaySpCoverageValue { get; init; } = BdDualProbAcceptanceEval.MinPaySpCoverage;
        public string CoverageThresholdNote { get; init; } =
            "开奖 SP 覆盖率正式阈值 95%（2026-12-15 用户授权安排，非用户逐字）；用未四舍五入比值比较。";
        public string AcceptedPolicyNote { get; init; } =
            "2026-12-15 17:17 用户原话「按照你的建议来」接受建议口径；不是验收通过。";
        public bool DeclaresAcceptancePass { get; init; }
        public bool? DeclaresPositiveExpectationProven { get; init; }
    }

    public static decimal EdgePoints(decimal modelProbPct, decimal marketProbPct)
        => modelProbPct - marketProbPct;

    public static decimal ModelProbDecimal(decimal modelProbPct) => modelProbPct / 100m;

    public static char? ResolveSide(char? handicapSide, char? side)
        => handicapSide is char hs ? hs : side;

    /// <summary>
    /// 解析入账开奖 SP。Hit≠true → NotHit。
    /// FinalOdds&gt;1 → FinalOdds。否则用唯一 ResultSp 候选；0 个 Missing；多个不同 Ambiguous。
    /// 从不使用 HandicapOdds。
    /// </summary>
    public static (decimal? PaySp, string Source) ResolvePaySp(
        bool? hit,
        decimal? finalOdds,
        decimal? handicapOddsIgnored,
        IReadOnlyList<decimal>? resultSpCandidates)
    {
        _ = handicapOddsIgnored; // 明确不使用
        if (hit != true)
            return (null, PaySourceNotHit);
        if (finalOdds is > 1m)
            return (finalOdds, PaySourceFinalOdds);

        var vals = (resultSpCandidates ?? Array.Empty<decimal>())
            .Where(v => v > 1m)
            .Distinct()
            .ToList();
        if (vals.Count == 1)
            return (vals[0], PaySourceHistoryResultSp);
        if (vals.Count == 0)
            return (null, PaySourceMissing);
        return (null, PaySourceAmbiguous);
    }

    /// <summary>
    /// 候选区间（对照，非主判定）：(-∞,-5]、(-5,0]、(0,5]、(5,+∞)。
    /// </summary>
    public static readonly (string Label, decimal? MinExcl, decimal? MaxIncl)[] ContrastIntervalBounds =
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
        int? suggestedMinPerBucket = null,
        int quantileParts = 4)
    {
        var minBucket = suggestedMinPerBucket ?? SuggestedMinPerBucket;
        var list = rows.Select(EnsurePayResolved).ToList();
        var n = list.Count;
        var below = n < BdTicketAcceptance.MinDualProbSettledSamples;

        var steady = list.Count(r => string.Equals(r.Kind, "steady", StringComparison.OrdinalIgnoreCase));
        var reverse = list.Count(r => string.Equals(r.Kind, "reverse", StringComparison.OrdinalIgnoreCase));
        var other = n - steady - reverse;

        int hits = 0, hitsWithPay = 0, missPay = 0, ambPay = 0;
        int srcFo = 0, srcHist = 0, srcMiss = 0, srcAmb = 0, srcNotHit = 0;
        int spCheck = 0, spMismatch = 0;
        decimal finalOddsSum = 0m, pxSum = 0m, edgeSum = 0m;
        int pxN = 0;

        var enriched = new List<(BetRow Row, decimal Edge, bool Hit, decimal? PaySp, string Source)>();
        foreach (var r in list)
        {
            var edge = EdgePoints(r.HandicapModelProb, r.HandicapMarketProb);
            edgeSum += edge;
            var hit = r.Hit == true;
            if (hit) hits++;

            var source = r.PaySpSource ?? PaySourceMissing;
            var pay = r.ResolvedPaySp is > 1m ? r.ResolvedPaySp : null;
            switch (source)
            {
                case PaySourceFinalOdds: srcFo++; break;
                case PaySourceHistoryResultSp: srcHist++; break;
                case PaySourceMissing: if (hit) srcMiss++; else srcNotHit++; break;
                case PaySourceAmbiguous: srcAmb++; break;
                case PaySourceNotHit: srcNotHit++; break;
                default:
                    if (hit) srcMiss++;
                    else srcNotHit++;
                    break;
            }

            if (hit && pay is decimal p)
            {
                hitsWithPay++;
                finalOddsSum += p;
                pxSum += ModelProbDecimal(r.HandicapModelProb) * p;
                pxN++;
            }
            else if (hit && source == PaySourceAmbiguous) ambPay++;
            else if (hit) missPay++;

            if (hit && r.FinalOdds is decimal fo && r.ResultSp is decimal rs)
            {
                spCheck++;
                if (fo != rs) spMismatch++;
            }

            enriched.Add((r, edge, hit, pay, source));
        }

        var roi = FinalPriceMath.Roi(n, finalOddsSum);
        var netRoiFinal = FinalPriceMath.NetRoi(n, finalOddsSum);
        var hitRate = n <= 0 ? 0m : Math.Round(hits * 100m / n, 2);
        var avgPx = pxN > 0 ? Math.Round(pxSum / pxN, 4) : (decimal?)null;
        var netEv = avgPx is decimal ap ? Math.Round(ap * BdPayout.ReturnRate, 4) : (decimal?)null;
        var edgeMean = n > 0 ? Math.Round(edgeSum / n, 4) : 0m;
        // 展示用保留 1 位；判定用未四舍五入比值。命中 0 → 比值 0、不达标（勿当 100%）。
        var coverageRatio = hits <= 0 ? 0m : (decimal)hitsWithPay / hits;
        var coveragePct = Math.Round(coverageRatio * 100m, 1);
        var coverageMeets = CoverageMeets(hits, hitsWithPay);

        var nonPos = enriched.Where(x => x.Edge <= 0).ToList();
        var pos = enriched.Where(x => x.Edge > 0).ToList();
        var primary = new[]
        {
            StatSign("edge<=0 (primary)", "primary", nonPos, minBucket),
            StatSign("edge>0 (primary)", "primary", pos, minBucket)
        };

        var (monoVerdict, monoDetail) = JudgeMonotonicityPrimary(primary, n, minBucket);

        var intervals = new List<BucketStat>();
        for (var i = 0; i < ContrastIntervalBounds.Length; i++)
        {
            var (label, minEx, maxIn) = ContrastIntervalBounds[i];
            var xs = enriched.Where(x => IntervalBucketIndex(x.Edge) == i).ToList();
            intervals.Add(StatInterval(label + " (contrast)", "contrast", minEx, maxIn, xs, minBucket));
        }

        var quantiles = BuildQuantileBuckets(enriched, quantileParts, minBucket);

        var sampleGe200 = n >= BdTicketAcceptance.MinDualProbSettledSamples;
        var roiGt1 = roi > 1m;
        var avgGt1 = avgPx is > 1m;
        var netRoiGt1 = netRoiFinal > 1m;
        var netEvGt1 = netEv is > 1m;
        var (posVerdict, posDetail) = JudgePositiveExpectation(
            sampleGe200, coverageMeets, coverageRatio, coveragePct, netRoiGt1, netEvGt1, netRoiFinal, netEv);

        return new Summary
        {
            SampleCount = n,
            SteadyCount = steady,
            ReverseCount = reverse,
            OtherKindCount = other,
            Hits = hits,
            HitsWithPaySp = hitsWithPay,
            HitMissingPaySp = missPay,
            HitAmbiguousPaySp = ambPay,
            PaySources = new PaySourceCounts(srcFo, srcHist, srcMiss, srcAmb, srcNotHit),
            FinalSpCoveragePct = coveragePct,
            FinalSpCoverageRatio = coverageRatio,
            CoverageMeetsThreshold = coverageMeets,
            FinalOddsVsResultSpChecked = spCheck,
            FinalOddsVsResultSpMismatch = spMismatch,
            HitRatePct = hitRate,
            RoiFinal = roi,
            NetRoiFinal = netRoiFinal,
            AvgPxSp = avgPx,
            NetEv = netEv,
            AvgPxSpN = pxN,
            EdgeMean = edgeMean,
            SampleBelowFloor = below,
            SampleFloorNote = below
                ? $"样本 {n} < {BdTicketAcceptance.MinDualProbSettledSamples}，样本不足；无法判定 / 非验收。"
                : $"样本 {n} ≥ {BdTicketAcceptance.MinDualProbSettledSamples}。",
            PrimarySignBuckets = primary,
            ContrastIntervalBuckets = intervals,
            ContrastQuantileBuckets = quantiles,
            MonotonicityVerdict = monoVerdict,
            MonotonicityDetail = monoDetail,
            PositiveExpectationVerdict = posVerdict,
            PositiveExpectationDetail = posDetail,
            SampleGe200 = sampleGe200,
            RoiFinalGt1 = roiGt1,
            AvgPxSpGt1 = avgGt1,
            NetRoiFinalGt1 = netRoiGt1,
            NetEvGt1 = netEvGt1,
            SuggestedMinPerBucketValue = minBucket,
            DeclaresAcceptancePass = false,
            DeclaresPositiveExpectationProven = null
        };
    }

    /// <summary>
    /// 覆盖率是否够：命中为 0 → false；否则未四舍五入 hitsWithPay/hits ≥ MinPaySpCoverage。
    /// </summary>
    public static bool CoverageMeets(int hits, int hitsWithPay)
    {
        if (hits <= 0) return false;
        return (decimal)hitsWithPay / hits >= MinPaySpCoverage;
    }

    /// <summary>主分档单调：按 edge 低→高（先 &lt;=0 后 &gt;0），RoiFinal 不递减。</summary>
    public static (string Verdict, string Detail) JudgeMonotonicityPrimary(
        IReadOnlyList<SignBucketStat> primaryLowToHigh,
        int sampleCount,
        int minPerBucket = SuggestedMinPerBucket)
    {
        if (sampleCount < BdTicketAcceptance.MinDualProbSettledSamples)
            return (VerdictInconclusive, $"样本 {sampleCount} < 200，整体不下单调结论。");
        if (primaryLowToHigh.Count < 2)
            return (VerdictInconclusive, "主分档不足 2 档。");
        if (primaryLowToHigh.Any(b => b.N < minPerBucket))
            return (VerdictInconclusive,
                $"主分档存在注数 < SuggestedMinPerBucket({minPerBucket}) 的档（实现建议，未用户确认），无法判定。");

        var a = primaryLowToHigh[0].RoiFinal;
        var b = primaryLowToHigh[1].RoiFinal;
        var order = string.Join(" → ", primaryLowToHigh.Select(x => $"{x.Label}:{x.RoiFinal}"));
        if (b >= a)
            return (VerdictMonotonic, $"主分档 RoiFinal 不递减：{order}");
        return (VerdictNonMonotonic, $"主分档 RoiFinal 递减：{order}");
    }

    /// <summary>
    /// 正期望判定顺序：样本&lt;200 → 无法判定；覆盖率不足 → 无法判定（覆盖率不足）；
    /// NetRoiFinal/NetEv 未同时 &gt;1 → 未证明；四项都够 → 证明正期望（净口径 ×65%）。
    /// </summary>
    public static (string Verdict, string Detail) JudgePositiveExpectation(
        bool sampleGe200,
        bool coverageMeets,
        decimal coverageRatio,
        decimal coveragePctDisplay,
        bool netRoiGt1,
        bool netEvGt1,
        decimal netRoi,
        decimal? netEv)
    {
        var detail =
            $"样本>=200={sampleGe200}; 覆盖率比值={coverageRatio}（展示 {coveragePctDisplay}%）；阈值={MinPaySpCoverage}（95%）；覆盖够={coverageMeets}; NetRoiFinal={netRoi} (>1={netRoiGt1}); NetEv={netEv} (>1={netEvGt1})";
        if (!sampleGe200)
            return (PosExpInconclusiveSample, detail + "；样本不足 → 无法判定。");
        // 覆盖率检查在 ROI/avg 之前：覆盖不足时不论观测 ROI 高低均无法判定
        if (!coverageMeets)
            return (PosExpInconclusiveCoverage, detail + "；覆盖率不足 → 无法判定。");
        if (!netRoiGt1 || !netEvGt1)
            return (PosExpNotProven, detail + "；NetRoiFinal 或 NetEv 未同时 >1 → 未证明。");
        return (PosExpProven, detail);
    }

    private static BetRow EnsurePayResolved(BetRow r)
    {
        if (!string.IsNullOrEmpty(r.PaySpSource))
            return r;
        // 无显式来源时：仅用 FinalOdds；ResultSp 单值视为历史候选（测试便捷）
        var candidates = r.ResultSp is > 1m ? new[] { r.ResultSp.Value } : Array.Empty<decimal>();
        var (pay, src) = ResolvePaySp(r.Hit, r.FinalOdds, r.HandicapOdds, candidates);
        return r with { ResolvedPaySp = pay, PaySpSource = src };
    }

    private static SignBucketStat StatSign(
        string label, string role,
        List<(BetRow Row, decimal Edge, bool Hit, decimal? PaySp, string Source)> xs,
        int minBucket)
    {
        var n = xs.Count;
        var hits = xs.Count(x => x.Hit);
        var sum = xs.Where(x => x.PaySp is > 1m).Sum(x => x.PaySp!.Value);
        var px = xs.Where(x => x.PaySp is > 1m)
            .Select(x => ModelProbDecimal(x.Row.HandicapModelProb) * x.PaySp!.Value).ToList();
        return new SignBucketStat(
            label, role, n, hits,
            n <= 0 ? 0m : Math.Round(hits * 100m / n, 2),
            FinalPriceMath.Roi(n, sum),
            px.Count > 0 ? Math.Round(px.Average(), 4) : null,
            px.Count,
            n > 0 && n < minBucket);
    }

    private static BucketStat StatInterval(
        string label, string role, decimal? minEx, decimal? maxIn,
        List<(BetRow Row, decimal Edge, bool Hit, decimal? PaySp, string Source)> xs,
        int minBucket)
    {
        var n = xs.Count;
        var hits = xs.Count(x => x.Hit);
        var bad = xs.Count(x => x.Hit && x.PaySp is not > 1m);
        var sum = xs.Where(x => x.PaySp is > 1m).Sum(x => x.PaySp!.Value);
        var px = xs.Where(x => x.PaySp is > 1m)
            .Select(x => ModelProbDecimal(x.Row.HandicapModelProb) * x.PaySp!.Value).ToList();
        return new BucketStat(
            label, role, minEx, maxIn, n, hits, bad,
            n <= 0 ? 0m : Math.Round(hits * 100m / n, 2),
            FinalPriceMath.Roi(n, sum),
            px.Count > 0 ? Math.Round(px.Average(), 4) : null,
            px.Count,
            n > 0 && n < minBucket);
    }

    private static List<BucketStat> BuildQuantileBuckets(
        List<(BetRow Row, decimal Edge, bool Hit, decimal? PaySp, string Source)> enriched,
        int parts,
        int minBucket)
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
            var label = $"Q{q + 1}/{parts} edge[{eMin},{eMax}] (contrast)";
            list.Add(StatInterval(label, "contrast", eMin is null ? null : eMin - 0.0001m, eMax, slice, minBucket));
        }
        return list;
    }
}
