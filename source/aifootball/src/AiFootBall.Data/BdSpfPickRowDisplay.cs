using AiFootBall.Core.Models;

namespace AiFootBall.Data;

/// <summary>北单读榜行到展示模型（不写库）。</summary>
public sealed class BdSpfPickRow
{
    public string Kind { get; set; } = "steady";
    public long MatchId { get; set; }
    public string MatchNo { get; set; } = "";
    public string? LeagueName { get; set; }
    public string? HomeTeam { get; set; }
    public string? AwayTeam { get; set; }
    public DateTime? MatchTime { get; set; }
    public string Side { get; set; } = "3";
    public string? SideName { get; set; }
    public decimal? Odds { get; set; }
    public decimal? Handicap { get; set; }
    public string? HandicapSide { get; set; }
    public string? HandicapSideName { get; set; }
    public decimal? HandicapProbability { get; set; }
    public decimal? HandicapOdds { get; set; }
    public DateTime? HandicapOddsCapturedAt { get; set; }
    public decimal? HandicapModelProb { get; set; }
    public decimal? HandicapMarketProb { get; set; }
    public decimal? FinalOdds { get; set; }
    public DateTime? FinalAt { get; set; }
    public string? FinalSource { get; set; }
    public decimal? HitProbability { get; set; }
    public decimal? MarketProb { get; set; }
    public decimal? RatioHome { get; set; }
    public decimal? RatioAway { get; set; }
    public decimal? PnlIdxHome { get; set; }
    public decimal? PnlIdxAway { get; set; }
    public string? Reason { get; set; }
    public int? Confidence { get; set; }
    public string? ActualScore { get; set; }
    public bool? Hit { get; set; }
    public DateTime? SettledAt { get; set; }
    public DateTime? CreatedAt { get; set; }
}

public static class BdSpfPickRowDisplay
{
    public static BdSpfPick ToPick(BdSpfPickRow r)
    {
        var handicapSide = string.IsNullOrEmpty(r.HandicapSide) ? (char?)null : r.HandicapSide[0];
        var side = r.Side.Length > 0 ? r.Side[0] : '3';
        var pick = new BdSpfPick
        {
            MatchId = r.MatchId,
            MatchNo = r.MatchNo,
            LeagueName = r.LeagueName,
            HomeTeam = r.HomeTeam ?? "",
            AwayTeam = r.AwayTeam ?? "",
            MatchTime = r.MatchTime,
            Side = side,
            SideName = r.SideName ?? "",
            Odds = r.Odds,
            Handicap = r.Handicap,
            HandicapSide = handicapSide,
            HandicapSideName = r.HandicapSideName,
            HandicapProbability = r.HandicapProbability,
            HandicapOdds = r.HandicapOdds,
            HandicapOddsCapturedAt = r.HandicapOddsCapturedAt,
            HandicapModelProb = r.HandicapModelProb,
            HandicapMarketProb = r.HandicapMarketProb,
            FinalOdds = r.FinalOdds,
            FinalAt = r.FinalAt,
            FinalSource = r.FinalSource,
            HitProbability = r.HitProbability,
            MarketProb = r.MarketProb,
            RatioHome = r.RatioHome,
            RatioAway = r.RatioAway,
            PnlIdxHome = r.PnlIdxHome,
            PnlIdxAway = r.PnlIdxAway,
            Kind = r.Kind == "reverse" ? "reverse" : "steady",
            Confidence = r.Confidence ?? 0,
            Reason = r.Reason ?? "",
            ActualScore = r.ActualScore,
            Hit = r.Hit,
            SettledAt = r.SettledAt,
            ReversalRiskTag = ReversalRiskProfile.EvaluateRiskTag(r.LeagueName, null, null)
        };
        ApplyDisplayLabels(pick);
        return pick;
    }

    /// <summary>POST 预览/落库后响应：只改展示字段，不入库。</summary>
    public static void ApplyDisplayToDay(BdSpfPickDay day)
    {
        foreach (var p in day.Steady) ApplyDisplayLabels(p);
        foreach (var p in day.Reverse) ApplyDisplayLabels(p);
    }

    public static void ApplyDisplayLabels(BdSpfPick pick)
    {
        pick.SideName = BoardCuratedDisplay.BdHandicapSideLabel(pick.Handicap, pick.Side, pick.SideName);
        pick.HandicapSideName = BoardCuratedDisplay.BdHandicapSideLabel(
            pick.Handicap, pick.HandicapSide, pick.HandicapSideName);
        pick.Reason = FormatReasonForDisplay(pick.Reason, pick.Handicap);
    }

    /// <summary>盘口 0 时把理由前缀「让0」改为「不让球」（仅展示，存库仍为「让0」）。</summary>
    public static string FormatReasonForDisplay(string? reason, decimal? handicap)
    {
        if (string.IsNullOrEmpty(reason)) return reason ?? "";
        if (handicap is not decimal h || Math.Round(h, 0, MidpointRounding.AwayFromZero) != 0m)
            return reason;
        if (reason.StartsWith("让0", StringComparison.Ordinal))
            return "不让球" + reason[2..];
        if (reason.StartsWith("让+0", StringComparison.Ordinal))
            return "不让球" + reason[3..];
        if (reason.StartsWith("让-0", StringComparison.Ordinal))
            return "不让球" + reason[3..];
        return reason;
    }
}