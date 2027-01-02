namespace AiFootBall.Core.Models;

public static class BoardCuratedDisplay
{
    /// <summary>精选展示场次上限；0 表示不限（2026-12-29 Skye 确认取消 4 场上限）。API <c>meta.maxPicks</c> 同步为 0。</summary>
    public const int MaxCuratedPicks = 0;
    public const decimal OddsDriftRelativeThreshold = 0.10m;
    public const decimal BdModelMarketHardBlockPp = 15m;
    public const decimal BdModelMarketPreferMaxPp = 5m;

    /// <summary>
    /// 北单精选实付净期望下限（p × odds × 0.65）。2027-01-01 生产全量去重（n=236）：
    /// NetEv65 &lt; 0.60 仅 33/79 (41.8%, RoiNet65 0.575)，&gt;= 0.60 为 76/157 (48.4%, RoiNet65 0.746)。
    /// display=all 仍保留观察。
    /// </summary>
    public const decimal MinBdCuratedNetEv65 = 0.60m;

    /// <summary>
    /// 竞彩总进球（JQ）精选默认过滤的大球摊平盘口线（500 赛前 OU 终盘 >= 3.25）。
    /// 2025-01-01 ~ 2027-01-02 实测（n=5,255）：&lt;3.25 峰值 25.7%~26.7%，而 &gt;=3.25 最高单格仅 19.1%（4+ 占 50%~58%）。
    /// display=all 与 FbMilkPick 后台仍全量保留记账对照。
    /// </summary>
    public const decimal MaxJqCuratedOuLine = 3.25m;

    /// <summary>
    /// 默认精选赔率硬上限（2026-12-31 生产全量去重：Odds >= 10 合计 71 中 1 / 命中率 1.4% / ROI ~0.14，
    /// 模型在高赔段虚高约 3 倍；display=all 仍保留观察）。
    /// </summary>
    public const decimal MaxCuratedOdds = 10.0m;

    /// <summary>
    /// 竞彩胜平负进入精选的模型概率下限（%）。Skye 2026-12-23 已确认用于精选。
    /// 2027-01-02：北单让球精选同步使用同一 55% 硬地板。
    /// </summary>
    public const decimal CuratedMinSpfNspfModelPct = 55m;

    /// <summary>北单让球精选模型概率下限（%）。与竞彩胜平负同一 55% 硬地板。</summary>
    public const decimal MinBdCuratedModelPct = CuratedMinSpfNspfModelPct;

    /// <summary>
    /// 让球胜平负（NSPF，返奖率 87.8% 最高）独立精选下限（%）。
    /// 2026-12-31 修复数学互斥：NSPF 赔率门槛 ≥2.80/4.00 时加权概率上限仅 51.95%/45.36%，
    /// 原复用 55% 导致 0 条 NSPF 能进精选。
    /// </summary>
    public const decimal CuratedMinNspfModelPct = 22.0m;

    // 2026-12-28 实证调整（SQL2025TEST 去重：JQ 31.5%/ROI 1.206 vs BQ 13.6%/0.719 vs BF 6.3%/0.516）：
    // 同分时优先高命中率玩法 JQ，BQ 置末位。
    private static readonly string[] MilkCuratedPlayPriority =
    {
        JcPlayTypes.Jq, JcPlayTypes.Nspf, JcPlayTypes.Spf, JcPlayTypes.Bf, JcPlayTypes.Bq
    };

    private static readonly HashSet<string> ExtremeBqReversalCodes = new(StringComparer.Ordinal) { "3-0", "0-3", "3-1", "0-1" };

    // 2026-12-29 Cursor 大考复核：补上 12-23~12-28 生产数据后，BQ 1-0（平负）录得 8 中 0，
    // 全量去重跌至 25 中 2 / ROI 0.580，从默认精选移出止血（display=all 仍保留观察）。
    private static readonly HashSet<string> CuratedBlockedBqCodes = new(StringComparer.Ordinal) { "1-0" };

    // 2027-01-01 生产全量去重：Hcp = +1 在各 gap 分桶均偏弱（13/36 = 36.1%, RoiNet65 0.604），从默认精选移出（display=all 仍保留观察）。
    private static readonly HashSet<decimal> AllowedBdHandicaps = new() { 0m, -1m };

    public static bool IsCuratedLeagueBlocked(string? leagueName)
        => RecommendationLeagueScope.IsBlockedForRecommendation(leagueName);

    public static decimal OddsDriftBasis(MilkCuratedInput item)
        => item.FirstSnapshotOdds is > 0m ? item.FirstSnapshotOdds.Value : item.BoardOdds;

    public static bool IsOddsDriftFirstVsLatest(MilkCuratedInput item)
    {
        if (item.LatestSnapshotOdds is not decimal latest || latest <= 0) return false;
        var basis = OddsDriftBasis(item);
        if (basis <= 0) return false;
        // 2026-12-27 修复：仅拦截不利方向的显著升水（市场抛弃该选项），不再对称误杀降水确认。
        var relUp = (latest - basis) / basis;
        return relUp >= OddsDriftRelativeThreshold;
    }

    public static string FormatOddsDriftReason(MilkCuratedInput item)
    {
        var basis = OddsDriftBasis(item);
        var latest = item.LatestSnapshotOdds ?? 0m;
        return $"odds-drift:first={item.FirstSnapshotOdds?.ToString("0.##") ?? "null"},board={item.BoardOdds:0.##},latest={latest:0.##},basis={basis:0.##}";
    }

    public static decimal? ModelMarketGapPp(decimal? modelPct, decimal? marketPct)
    {
        if (modelPct is not decimal m || marketPct is not decimal mk) return null;
        return m - mk;
    }

    public static bool IsBdHandicapAllowed(decimal? handicap)
    {
        if (handicap is not decimal h) return false;
        if (Math.Abs(h) >= 2m) return false;
        var rounded = Math.Round(h, 0, MidpointRounding.AwayFromZero);
        return AllowedBdHandicaps.Contains(rounded);
    }

    public static string BdHandicapSideLabel(decimal? handicap, char? handicapSide, string? handicapSideName)
    {
        if (handicap is decimal hh && Math.Round(hh, 0, MidpointRounding.AwayFromZero) == 0m)
        {
            return handicapSide switch
            {
                '3' => "\u80dc",
                '1' => "\u5e73\u5c40",
                '0' => "\u8d1f",
                _ => !string.IsNullOrWhiteSpace(handicapSideName) ? handicapSideName : ""
            };
        }
        if (!string.IsNullOrWhiteSpace(handicapSideName)) return handicapSideName;
        return handicapSide switch
        {
            '3' => "\u8ba9\u80dc",
            '1' => "\u8ba9\u5e73",
            '0' => "\u8ba9\u8d1f",
            _ => ""
        };
    }

    /// <summary>该玩法/选项是否视为已开售、可投注（精选准入）。</summary>
    public static bool IsPlayOnSale(MilkCuratedInput item)
        => item.MarketPriced && item.BoardOdds > 1m;

    /// <summary>
    /// 精选「有把握」：沿用引擎已落榜质量线 + 胜平负类校准下限（见 <see cref="CuratedMinSpfNspfModelPct"/>，待确认）。
    /// </summary>
    public static bool PassesCuratedConfidence(MilkCuratedInput item)
    {
        var floor = CuratedProbabilityFloor(item.PlayType);
        if (item.ModelProbability < floor) return false;
        if (string.Equals(item.PlayType, JcPlayTypes.Spf, StringComparison.OrdinalIgnoreCase)
            && !item.JcSpfBooked)
            return false;
        return true;
    }

    /// <summary>各玩法精选概率下限（%）。胜平负/让球与技能 55% 提案对齐；其余与引擎出票闸同源常数。</summary>
    public static decimal CuratedProbabilityFloor(string playType) => playType switch
    {
        JcPlayTypes.Bf => 5.0m,
        JcPlayTypes.Bq => 12.0m,
        JcPlayTypes.Jq => 10.0m,
        JcPlayTypes.Spf => CuratedMinSpfNspfModelPct,
        JcPlayTypes.Nspf => CuratedMinNspfModelPct,
        _ => 0m
    };

    /// <summary>
    /// 跨玩法公平排序分：优先联赛实证基线 EV（与模型概率量纲无关），其次混合期望 BaselineEv 缺失时用 EV。
    /// 不在精选层按裸 ModelProbability 横向比较。
    /// </summary>
    public static decimal CuratedRankScore(MilkCuratedInput item)
        => item.BaselineEv ?? item.ModelEv;

    public static int CuratedPlayTier(string playType)
    {
        var idx = Array.IndexOf(MilkCuratedPlayPriority, playType);
        return idx < 0 ? MilkCuratedPlayPriority.Length : idx;
    }

    public static CuratedFilterResult<MilkPick> FilterMilkPicks(IReadOnlyList<MilkPick> source, IReadOnlyList<MilkCuratedInput>? inputs = null)
    {
        inputs ??= source.Select(p => FromMilkPick(p)).ToList();
        var (shownIdx, excludedIdx) = FilterMilkWithIndices(inputs);
        var shown = shownIdx.Select(i => source[i]).ToList();
        var excluded = excludedIdx.Select(e => new CuratedExcluded<MilkPick>(source[e.Index], e.ReasonCode, e.Reason)).ToList();
        return new CuratedFilterResult<MilkPick>(shown, excluded);
    }

    public static (List<int> ShownIndices, List<(int Index, string ReasonCode, string Reason)> ExcludedIndices) FilterMilkWithIndices(
        IReadOnlyList<MilkCuratedInput> source)
    {
        var shown = new List<int>();
        var excluded = new List<(int Index, string ReasonCode, string Reason)>();
        var candidates = new List<(int InputIndex, MilkCuratedInput Item, int HasBaselineTier, decimal Score, int Tier, decimal Prob)>();

        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            if (item.Voided) { excluded.Add((i, "voided", "voided")); continue; }
            if (!IsPlayOnSale(item))
            { excluded.Add((i, "not-on-sale", "not-on-sale")); continue; }
            if (string.Equals(item.PlayType, JcPlayTypes.Spf, StringComparison.OrdinalIgnoreCase) && !item.JcSpfBooked)
            { excluded.Add((i, "no-spf", "spf-not-booked")); continue; }
            if (!PassesCuratedConfidence(item))
            { excluded.Add((i, "below-floor", "below-curated-floor")); continue; }
            // 2026-12-26 修复 P0-1 / A1：不再硬挡 ModelOverconfident（保留高估标记供展示），
            // 避免与 MinEvPaybackRatio = 1.05m 撞车导致 BF 精选 0 存活、BQ/SPF/NSPF 仅单点存活。
            if (IsCuratedLeagueBlocked(item.LeagueName))
            { excluded.Add((i, "league", "league-blocked")); continue; }
            if (IsOddsDriftFirstVsLatest(item))
            { excluded.Add((i, "odds-drift", FormatOddsDriftReason(item))); continue; }
            // 2026-12-28~29 实证止血：半全场高赔反转/先赢后丢分档（胜负 3-0 / 负胜 0-3 / 胜平 3-1 / 负平 0-1）
            // 生产全量去重 0/16（均赔 17~35），从精选剔除（display=all 仍保留供复盘追踪）。
            if (string.Equals(item.PlayType, JcPlayTypes.Bq, StringComparison.OrdinalIgnoreCase)
                && ExtremeBqReversalCodes.Contains(item.OptionCode))
            { excluded.Add((i, "bq-extreme-reversal", $"bq-extreme-reversal:{item.OptionCode}")); continue; }
            if (string.Equals(item.PlayType, JcPlayTypes.Bq, StringComparison.OrdinalIgnoreCase)
                && CuratedBlockedBqCodes.Contains(item.OptionCode))
            { excluded.Add((i, "bq-blocked-curated", $"bq-blocked-curated:{item.OptionCode}")); continue; }
            // 2026-12-29 实证止血：BF（比分）理论返奖率 0.710 最低，截至 2026-12-28 生产全量去重 89 中 7 / ROI 0.677
            // （主力 1:0/0:1/0:2 合计 59 中 2 / ROI 0.263），移出默认精选（display=all 仍保留观察）。
            if (string.Equals(item.PlayType, JcPlayTypes.Bf, StringComparison.OrdinalIgnoreCase))
            { excluded.Add((i, "bf-excluded-curated", "bf-excluded-curated")); continue; }
            // 2026-12-31 赔率上限止血：在玩法/反转档特定原因之后兜底拦截所有 >=10 倍高赔（生产去重 71 中 1）；
            // 同时检查 BoardOdds 与 LatestSnapshotOdds，避免 9.50→10.40 涨幅 <10% 同时绕过 drift 与 high-odds。
            var effectiveOdds = Math.Max(item.BoardOdds, item.LatestSnapshotOdds ?? 0m);
            if (effectiveOdds >= MaxCuratedOdds)
            { excluded.Add((i, "high-odds", $"odds>={MaxCuratedOdds:0.##}")); continue; }
            // 2027-01-02 用户拍板：页面精选采用最新 OU 条件过滤（display=all 仍保留后台记账对照）。
            if (string.Equals(item.PlayType, JcPlayTypes.Jq, StringComparison.OrdinalIgnoreCase)
                && item.PreKickOuLine is decimal ou && ou >= MaxJqCuratedOuLine)
            { excluded.Add((i, "jq-high-ou-flat", $"jq-high-ou-flat:{ou:0.##}")); continue; }

            // 2026-12-27 调整 P2-B：不把 HasBaselineTier 作为第一主键（避免无基线的 BF/NSPF 被低分 JQ/BQ 硬压饿死），
            // 仅在 CuratedRankScore 相同时优先实证基线注。
            var hasBaselineTier = item.BaselineEv is not null ? 0 : 1;
            candidates.Add((i, item, hasBaselineTier, CuratedRankScore(item), CuratedPlayTier(item.PlayType), item.ModelProbability));
        }

        var curatedMatchIds = new HashSet<long>();
        foreach (var c in candidates
                     .OrderByDescending(x => x.Score)
                     .ThenBy(x => x.HasBaselineTier)
                     .ThenBy(x => x.Tier)
                     .ThenByDescending(x => x.Prob)
                     .ThenBy(x => x.InputIndex))
        {
            if (c.Item.MatchId is long mid && mid > 0)
            {
                if (!curatedMatchIds.Add(mid))
                {
                    excluded.Add((c.InputIndex, "same-match", "same-match-curated"));
                    continue;
                }
            }
            shown.Add(c.InputIndex);
        }

        return (shown, excluded);
    }

    public static CuratedFilterResult<MilkCuratedInput> FilterMilk(IReadOnlyList<MilkCuratedInput> source)
    {
        var (shownIdx, excludedIdx) = FilterMilkWithIndices(source);
        var shown = shownIdx.Select(i => source[i]).ToList();
        var excluded = excludedIdx.Select(e => Exclude(source[e.Index], e.ReasonCode, e.Reason)).ToList();
        return new CuratedFilterResult<MilkCuratedInput>(shown, excluded);
    }

    /// <summary>北单精选实付净期望（p × odds × 0.65）；缺概率或赔率（&lt;= 1）时返回 null 不误拦旧数据。</summary>
    public static decimal? BdNetEv65(BdSpfPick pick)
    {
        var prob = pick.HandicapProbability ?? pick.HandicapModelProb;
        var odds = pick.HandicapOdds ?? pick.Odds;
        if (prob is not decimal p || p <= 0m || odds is not decimal o || o <= 1m) return null;
        return (p / 100m) * o * FinalPriceMath.BdPayoutFactor;
    }

    /// <summary>
    /// 北单精选模型−市场分层（2027-01-01 生产全量去重实证重排）：
    /// 0 = 双概率齐全且 5pp &lt;= gap &lt; 15pp（Hcp IN (0,-1) 为 22/34 = 64.7%, RoiBoard 1.834, RoiNet65 1.036）；
    /// 1 = 双概率齐全且 0 &lt;= gap &lt; 5pp（Hcp IN (0,-1) 为 12/26 = 46.2%, RoiBoard 1.035, RoiNet65 0.659）；
    /// 2 = 缺双概率；
    /// 3 = -15pp &lt; gap &lt; 0（模型低于市场，负 edge 置末位）。
    /// </summary>
    public static int BdModelMarketPreferTier(decimal? modelMarketGapPp)
    {
        if (modelMarketGapPp is not decimal g) return 2;
        if (g >= BdModelMarketPreferMaxPp) return 0;
        if (g >= 0m) return 1;
        return 3;
    }

    public static CuratedFilterResult<BdSpfPick> FilterBdSteady(IReadOnlyList<BdSpfPick> steady)
    {
        var shown = new List<BdSpfPick>();
        var excluded = new List<CuratedExcluded<BdSpfPick>>();
        var candidates = new List<(BdSpfPick Item, int Tier, decimal Prob, int InputIndex)>();

        for (var i = 0; i < steady.Count; i++)
        {
            var pick = steady[i];
            if (!IsBdHandicapAllowed(pick.Handicap))
            { excluded.Add(Exclude(pick, "handicap", "handicap")); continue; }
            if (IsCuratedLeagueBlocked(pick.LeagueName))
            { excluded.Add(Exclude(pick, "league", "league-blocked")); continue; }

            var gap = ModelMarketGapPp(pick.HandicapModelProb, pick.HandicapMarketProb);
            if (gap is decimal g && Math.Abs(g) >= BdModelMarketHardBlockPp)
            { excluded.Add(Exclude(pick, "model-market", "model-market")); continue; }
            // 2026-12-31 生产全量实证：北单 steady 模型低于市场（gap < 0）共 92 注，仅 43.5% / RoiBoard 0.665~0.877，
            // 从精选剔除（display=all 仍保留观察）。
            if (gap is decimal gn && gn < 0m)
            { excluded.Add(Exclude(pick, "model-market-negative", "model-market-negative")); continue; }

            var netEv65 = BdNetEv65(pick);
            if (netEv65 is decimal ev && ev < MinBdCuratedNetEv65)
            { excluded.Add(Exclude(pick, "bd-low-net-ev65", $"bd-low-net-ev65:{ev:0.###}")); continue; }

            // 2027-01-02：北单让球精选恢复 55% 硬地板。缺概率按低于地板处理。
            // 比分/半全场/总进球不走本过滤器，也不套用 55%。
            var modelProb = pick.HandicapProbability ?? pick.HandicapModelProb;
            if (modelProb is not decimal hp || hp < MinBdCuratedModelPct)
            { excluded.Add(Exclude(pick, "below-floor", "below-curated-floor")); continue; }

            var tier = BdModelMarketPreferTier(gap);
            var prob = pick.HandicapProbability ?? 0m;
            candidates.Add((pick, tier, prob, i));
        }

        var usedMatches = new HashSet<long>();
        var usedNoKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in candidates.OrderBy(x => x.Tier).ThenByDescending(x => x.Prob).ThenBy(x => x.InputIndex))
        {
            if (c.Item.MatchId > 0)
            {
                if (!usedMatches.Add(c.Item.MatchId))
                { excluded.Add(Exclude(c.Item, "same-match", "same-match-curated")); continue; }
            }
            else if (!string.IsNullOrWhiteSpace(c.Item.MatchNo))
            {
                var key = $"{c.Item.MatchNo.Trim()}|{c.Item.MatchTime:yyyyMMddHHmm}";
                if (!usedNoKeys.Add(key))
                { excluded.Add(Exclude(c.Item, "same-match", "same-match-curated")); continue; }
            }
            shown.Add(c.Item);
        }

        return new CuratedFilterResult<BdSpfPick>(shown, excluded);
    }

    public static MilkCuratedInput FromMilkPick(MilkPick p, decimal? openingOdds = null, decimal? latestOdds = null) => new(
        p.PlayType,
        p.LeagueName,
        p.ModelOverconfident,
        p.Odds,
        openingOdds,
        latestOdds,
        p.ModelProbability,
        p.JcSpfBooked,
        Voided: false,
        MarketPriced: p.MarketPriced,
        BaselineEv: p.BaselineEv,
        ModelEv: p.Ev,
        MatchId: p.MatchId,
        OptionCode: p.OptionCode);

    private static CuratedExcluded<T> Exclude<T>(T item, string code, string reason) => new(item, code, reason);
}

public readonly record struct MilkCuratedInput(
    string PlayType,
    string? LeagueName,
    bool ModelOverconfident,
    decimal BoardOdds,
    decimal? FirstSnapshotOdds,
    decimal? LatestSnapshotOdds,
    decimal ModelProbability,
    bool JcSpfBooked = true,
    bool Voided = false,
    bool MarketPriced = true,
    decimal? BaselineEv = null,
    decimal ModelEv = 0m,
    long? MatchId = null,
    string OptionCode = "",
    decimal? PreKickOuLine = null);

public sealed class CuratedFilterResult<T>
{
    public CuratedFilterResult(IReadOnlyList<T> shown, IReadOnlyList<CuratedExcluded<T>> excluded)
    {
        Shown = shown;
        Excluded = excluded;
    }

    public IReadOnlyList<T> Shown { get; }
    public IReadOnlyList<CuratedExcluded<T>> Excluded { get; }
}

public sealed class CuratedExcluded<T>
{
    public CuratedExcluded(T item, string reasonCode, string reason)
    {
        Item = item;
        ReasonCode = reasonCode;
        Reason = reason;
    }

    public T Item { get; }
    public string ReasonCode { get; }
    public string Reason { get; }
}