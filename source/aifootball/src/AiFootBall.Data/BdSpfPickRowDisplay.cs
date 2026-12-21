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
}

public static class BdSpfPickRowDisplay
{
    public static BdSpfPick ToPick(BdSpfPickRow r)
    {
        var handicapSide = string.IsNullOrEmpty(r.HandicapSide) ? (char?)null : r.HandicapSide[0];
        return new BdSpfPick
        {
            MatchId = r.MatchId,
            MatchNo = r.MatchNo,
            LeagueName = r.LeagueName,
            HomeTeam = r.HomeTeam ?? "",
            AwayTeam = r.AwayTeam ?? "",
            MatchTime = r.MatchTime,
            Side = r.Side.Length > 0 ? r.Side[0] : '3',
            SideName = r.SideName ?? "",
            Odds = r.Odds,
            Handicap = r.Handicap,
            HandicapSide = handicapSide,
            HandicapSideName = BoardCuratedDisplay.BdHandicapSideLabel(r.Handicap, handicapSide, r.HandicapSideName),
            HandicapProbability = r.HandicapProbability,
            HandicapOdds = r.HandicapOdds,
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
            Reason = r.Reason ?? ""
        };
    }
}