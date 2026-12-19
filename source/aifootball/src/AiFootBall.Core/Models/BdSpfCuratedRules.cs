namespace AiFootBall.Core.Models;

public static class BdSpfCuratedRules
{
    public const int MaxCuratedPicks = 4;
    public const decimal BdNetReturnRate = 0.65m;
    /// <summary>65% 返奖率实得 EV 门槛。0.80 避免与 Overconfident(15pp) 数学死锁（1.0 会逼 Odds≥2.8 且 Edge≥19pp）。</summary>
    public const decimal DefaultMinNetEv = 0.80m;
    /// <summary>精选层模型概率下限（与竞彩 55% 精选技能隔离；这里只做稳当精选 NET+门禁）。</summary>
    public const decimal DefaultMinModelProb = 50m;
    public const decimal DefaultOverconfidentEdgePts = 15m;
    public const decimal DefaultExtremeDivergenceEdgePts = 20m;
    public const decimal DefaultBetfairHotRatio = 75m;
    public const decimal DefaultPnlOverheated = -60m;
    public const decimal CuratedMaxAbsHandicap = 1m;

    public static BdSpfCuratedOptions DefaultOptions { get; } = new();

    public static decimal ComputeNetEv(decimal modelProbPct, decimal odds)
        => Math.Round(modelProbPct / 100m * odds * BdNetReturnRate, 4);

    public static decimal ComputeModelEdge(decimal? modelProbPct, decimal? marketProbPct)
        => modelProbPct is decimal m && marketProbPct is decimal k
            ? Math.Round(m - k, 2)
            : 0m;

    public static string HandicapOutcomeName(decimal? handicap, char side)
    {
        if (side == '1' && handicap is 0m) return "平局";
        return side switch
        {
            '3' => "让胜",
            '1' => "让平",
            _ => "让负"
        };
    }

    public static BdSpfCuratedLayerResult Evaluate(
        IEnumerable<BdSpfPick> serialCandidates,
        BdSpfCuratedOptions? options = null)
    {
        options ??= DefaultOptions;
        var audits = new List<BdSpfCuratedAudit>();
        var passed = new List<(BdSpfCuratedPick Pick, int SortKey)>();

        foreach (var src in serialCandidates)
        {
            if (src.Kind == "reverse") continue;

            var audit = EvaluateOne(src, options);
            audits.Add(audit);
            if (audit.CuratedPick is { } cp && audit.RejectReasons.Count == 0)
            {
                var riskCount = cp.RiskFlags.Count;
                var sortKey = riskCount * 1_000_000
                              - (int)((cp.NetEv ?? 0) * 10_000)
                              - (int)((cp.HandicapModelProb ?? 0) * 100)
                              + (int)(Math.Abs(src.Handicap ?? 0) * 10);
                passed.Add((cp, sortKey));
            }
        }

        var selected = passed
            .OrderBy(x => x.SortKey)
            .Take(options.MaxCuratedPicks)
            .Select(x => x.Pick)
            .ToList();

        foreach (var p in selected)
            p.CuratedReason = BuildCuratedReason(p);

        return new BdSpfCuratedLayerResult
        {
            CuratedPicks = selected,
            Audit = audits
        };
    }

    private static BdSpfCuratedAudit EvaluateOne(BdSpfPick src, BdSpfCuratedOptions options)
    {
        var rejects = new List<string>();
        var flags = new List<string>();

        var model = src.HandicapModelProb;
        var market = src.HandicapMarketProb;
        var odds = src.HandicapOdds ?? src.Odds ?? 0m;
        var edge = ComputeModelEdge(model, market);

        decimal? netEv = null;
        if (model is decimal mp && odds > 1m)
            netEv = ComputeNetEv(mp, odds);

        var absHcp = src.Handicap is decimal h ? Math.Abs(h) : 0m;
        if (!options.AllowDeepHandicapInCurated && absHcp > options.CuratedMaxAbsHandicap)
            rejects.Add($"深盘|让球|={absHcp:0.#}，默认不进稳当精选（仍保留采样池）");

        if (model is not decimal modelPct || modelPct < options.MinModelProb)
            rejects.Add($"低置信：模型概率{(model.HasValue ? $"{model:0.#}%" : "缺失")} < {options.MinModelProb:0.#}%");

        if (netEv is not decimal ev)
            rejects.Add("无法计算 NetEv（缺模型概率或有效赔率）");
        else if (ev < options.MinNetEv)
            rejects.Add($"NetEv={ev:0.####} < {options.MinNetEv:0.####}（65% 返奖率实得期望不足）");

        if (edge >= options.OverconfidentEdgePts)
        {
            flags.Add("Overconfident");
            rejects.Add($"过信：ModelEdge={edge:0.#}pp >= {options.OverconfidentEdgePts:0.#}pp");
        }
        else if (Math.Abs(edge) >= options.ExtremeDivergenceEdgePts)
        {
            flags.Add("ExtremeDivergence");
            rejects.Add($"极端分歧：|ModelEdge|={Math.Abs(edge):0.#}pp >= {options.ExtremeDivergenceEdgePts:0.#}pp");
        }

        var hasBf = src.RatioHome is > 0 || src.RatioAway is > 0
                    || src.PnlIdxHome is not null || src.PnlIdxAway is not null;
        var betfairPending = !hasBf;
        if (betfairPending)
            flags.Add("BetfairPending");
        else if (IsBetfairOverheated(src, options))
        {
            flags.Add("BetfairOverheated");
            rejects.Add("必发过热 / 推荐方向盈亏指数显著为负");
        }

        var pick = CloneCurated(src, netEv, edge, flags, betfairPending);

        return new BdSpfCuratedAudit
        {
            MatchId = src.MatchId,
            MatchNo = src.MatchNo,
            CuratedPick = pick,
            RejectReasons = rejects
        };
    }

    private static bool IsBetfairOverheated(BdSpfPick src, BdSpfCuratedOptions options)
    {
        var side = src.HandicapSide ?? src.Side;
        if (side == '3')
        {
            if (src.RatioHome is decimal rh && rh >= options.BetfairHotRatio) return true;
            if (src.PnlIdxHome is decimal ph && ph <= options.PnlOverheated) return true;
        }
        else if (side == '0')
        {
            if (src.RatioAway is decimal ra && ra >= options.BetfairHotRatio) return true;
            if (src.PnlIdxAway is decimal pa && pa <= options.PnlOverheated) return true;
        }
        else if (side == '1' && src.RatioHome is decimal rh2 && rh2 >= options.BetfairHotRatio)
            return true;

        return false;
    }

    private static BdSpfCuratedPick CloneCurated(
        BdSpfPick src,
        decimal? netEv,
        decimal edge,
        List<string> flags,
        bool betfairPending)
    {
        return new BdSpfCuratedPick
        {
            MatchId = src.MatchId,
            MatchNo = src.MatchNo,
            LeagueName = src.LeagueName,
            HomeTeam = src.HomeTeam,
            AwayTeam = src.AwayTeam,
            MatchTime = src.MatchTime,
            Side = src.Side,
            SideName = src.SideName,
            Odds = src.Odds,
            Handicap = src.Handicap,
            HandicapSide = src.HandicapSide,
            HandicapSideName = HandicapOutcomeName(src.Handicap, src.HandicapSide ?? src.Side),
            HandicapProbability = src.HandicapProbability,
            HandicapModelProb = src.HandicapModelProb,
            HandicapMarketProb = src.HandicapMarketProb,
            HandicapOdds = src.HandicapOdds,
            RatioHome = src.RatioHome,
            RatioAway = src.RatioAway,
            PnlIdxHome = src.PnlIdxHome,
            PnlIdxAway = src.PnlIdxAway,
            Kind = src.Kind,
            Confidence = src.Confidence,
            Reason = src.Reason,
            NetEv = netEv,
            ModelEdge = edge,
            RiskFlags = flags,
            BetfairPending = betfairPending
        };
    }

    private static string BuildCuratedReason(BdSpfCuratedPick p)
    {
        var bits = new List<string> { "稳当精选" };
        if (p.NetEv is decimal ev) bits.Add($"NetEv={ev:0.###}");
        if (p.ModelEdge is decimal e) bits.Add($"Edge={e:0.#}pp");
        if (p.HandicapModelProb is decimal mp) bits.Add($"模型 {mp:0.#}%");
        if (p.RiskFlags.Contains("BetfairPending"))
            bits.Add("必发待临场核对");
        return string.Join("；", bits);
    }
}

public sealed class BdSpfCuratedOptions
{
    public int MaxCuratedPicks { get; init; } = BdSpfCuratedRules.MaxCuratedPicks;
    public decimal MinNetEv { get; init; } = BdSpfCuratedRules.DefaultMinNetEv;
    public decimal MinModelProb { get; init; } = BdSpfCuratedRules.DefaultMinModelProb;
    public decimal OverconfidentEdgePts { get; init; } = BdSpfCuratedRules.DefaultOverconfidentEdgePts;
    public decimal ExtremeDivergenceEdgePts { get; init; } = BdSpfCuratedRules.DefaultExtremeDivergenceEdgePts;
    public decimal BetfairHotRatio { get; init; } = BdSpfCuratedRules.DefaultBetfairHotRatio;
    public decimal PnlOverheated { get; init; } = BdSpfCuratedRules.DefaultPnlOverheated;
    public decimal CuratedMaxAbsHandicap { get; init; } = BdSpfCuratedRules.CuratedMaxAbsHandicap;
    public bool AllowDeepHandicapInCurated { get; init; }
}

public sealed class BdSpfCuratedLayerResult
{
    public List<BdSpfCuratedPick> CuratedPicks { get; init; } = new();
    public List<BdSpfCuratedAudit> Audit { get; init; } = new();
}

public sealed class BdSpfCuratedAudit
{
    public long MatchId { get; set; }
    public string MatchNo { get; set; } = "";
    public BdSpfCuratedPick? CuratedPick { get; set; }
    public List<string> RejectReasons { get; set; } = new();
}

public sealed class BdSpfCuratedPick : BdSpfPick
{
    public decimal? NetEv { get; set; }
    public decimal? ModelEdge { get; set; }
    public List<string> RiskFlags { get; set; } = new();
    public bool BetfairPending { get; set; }
    public string? CuratedReason { get; set; }
    public List<string> RejectReasons { get; set; } = new();
}
