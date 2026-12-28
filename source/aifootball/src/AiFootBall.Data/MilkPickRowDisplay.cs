using AiFootBall.Core.Models;

namespace AiFootBall.Data;

/// <summary>读榜行到 API 展示模型的映射（不写库）。</summary>
public static class MilkPickRowDisplay
{
    public static MilkCuratedInput ToCuratedInput(MilkPickRow r) =>
        new(
            r.PlayType,
            r.LeagueName,
            r.ModelOverconfident,
            r.Odds,
            r.OpeningOdds,
            r.CurrentOdds,
            r.ModelProbability,
            r.JcSpfBooked,
            r.Voided,
            r.Odds > 1m,
            r.BaselineEv,
            r.Ev,
            r.MatchId,
            r.OptionCode);

    public static MilkPick ToPick(MilkPickRow r) => new()
    {
        MatchNo = r.MatchNo,
        MatchId = r.MatchId,
        LeagueName = r.LeagueName,
        HomeTeam = r.HomeTeam,
        AwayTeam = r.AwayTeam,
        MatchTime = r.MatchTime,
        PlayType = r.PlayType,
        OptionCode = r.OptionCode,
        OptionName = r.OptionName,
        Odds = r.Odds,
        ModelProbability = r.ModelProbability,
        Ev = r.Ev,
        ModelEv = r.ModelEv,
        CounterHigh = r.CounterHigh,
        BaselineProbability = r.BaselineProbability,
        BaselineEv = r.BaselineEv,
        ModelLowConfidence = r.ModelLowConfidence,
        ModelOverconfident = r.ModelOverconfident,
        DivergenceTag = r.DivergenceTag,
        DivergenceNote = r.DivergenceNote,
        HalfDrawRefined = r.HalfDrawRefined,
        FatigueTag = r.FatigueTag,
        ModelVsMarketRatio = r.ModelVsMarketRatio,
        HomePriceRich = r.HomePriceRich,
        ModelPctPure = r.ModelPctPure ?? 0m,
        ModelVersion = r.ModelVersion,
        JcSpfBooked = r.JcSpfBooked
    };
}