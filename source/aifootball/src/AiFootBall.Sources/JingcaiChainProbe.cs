using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;

namespace AiFootBall.Sources;

/// <summary>
/// 隔离库里的三条竞彩链路用同一套出票规则选出选项。
/// 不调用采集，不调用北单，不读取资金限额，也不打开公开候选开关。
/// </summary>
public static class JingcaiChainProbe
{
    public const long MatchId = 99000020;
    public const string MatchNo = "链9001";
    public const decimal Handicap = -1m;

    public static IReadOnlyList<JingcaiOfficialSave.Quote> Quotes()
    {
        var raw = FullSupportDixonColes.Create(1.35, 1.05, ScorelineModel.DefaultRho);
        var scaled = TemperatureCalibrator.Apply(raw, 1.1);
        var list = new List<JingcaiOfficialSave.Quote>();
        void Add(string play, Margin margin, IReadOnlyList<string> codes, decimal odds, bool officialK, decimal handicap)
        {
            if (!margin.Ok) return;
            for (var i = 0; i < codes.Count && i < margin.Values.Length; i++)
                list.Add(new JingcaiOfficialSave.Quote(play, codes[i], odds, margin.Values[i], officialK, handicap, "captured-at"));
        }
        Add("SPF", PlayMargins.AggregateResult(scaled), JcPlayDomain.Spf, 8m, false, 0m);
        Add("NSPF", PlayMargins.AggregateHandicap(scaled, Handicap), JcPlayDomain.Nspf, 8m, true, Handicap);
        Add("JQ", PlayMargins.AggregateGoals(scaled), JcPlayDomain.Jq, 15m, false, 0m);
        Add("BF", PlayMargins.AggregateScores(scaled), JcPlayDomain.Bf, 40m, false, 0m);
        return list;
    }

    public static ProbeDecision Decide()
    {
        Chosen Take(string play, decimal odds, decimal handicap)
        {
            var line = JingcaiOfficialSave.Select(Quotes()).FirstOrDefault(x => x.Play == play);
            return line.Play == play
                ? new Chosen(play, line.Option, line.Odds, line.Probability, handicap)
                : new Chosen(play, "", odds, 0, handicap);
        }
        return new ProbeDecision(Take("SPF", 8m, 0m), Take("NSPF", 8m, Handicap), Take("JQ", 15m, 0m), Take("BF", 40m, 0m), false);
    }

    public readonly record struct Chosen(string Play, string Option, decimal Odds, double Probability, decimal Handicap);
    public readonly record struct ProbeDecision(Chosen Spf, Chosen Nspf, Chosen Jq, Chosen Bf, bool CandidateEnabled);
}
