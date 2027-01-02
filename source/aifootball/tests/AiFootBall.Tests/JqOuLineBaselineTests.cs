using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class JqOuLineBaselineTests
{
    [Theory]
    [InlineData(null, "none", "2")]
    [InlineData(0.0, "none", "2")]
    [InlineData(2.0, "<2.25", "1")]
    [InlineData(2.25, "2.25-2.75", "2")]
    [InlineData(2.50, "2.25-2.75", "2")]
    [InlineData(2.75, "2.75-3.25", "3")]
    [InlineData(3.00, "2.75-3.25", "3")]
    [InlineData(3.25, ">=3.25", "3")]
    [InlineData(3.75, ">=3.25", "3")]
    public void BucketAndTopOption_MatchEmpiricalDistributions(double? line, string expectedBucket, string expectedTop)
    {
        decimal? d = line.HasValue ? (decimal)line.Value : null;
        Assert.Equal(expectedBucket, JqOuLineBaseline.BucketName(d));
        Assert.Equal(expectedTop, JqOuLineBaseline.TopOptionCode(d));
    }

    [Fact]
    public void Pct_ClampsSevenPlus_AndFallsBackToJqAll()
    {
        Assert.Equal(22.31m, OptionBaseline.JqByOuLine(null, "2"));
        Assert.Equal(3.86m, OptionBaseline.JqByOuLine(null, "7"));
        Assert.Equal(3.86m, OptionBaseline.JqByOuLine(null, "9"));
        Assert.Equal(26.57m, OptionBaseline.JqByOuLine(3.00m, "3"));
        Assert.Equal(19.43m, OptionBaseline.JqByOuLine(3.00m, "2"));
        Assert.Null(OptionBaseline.JqByOuLine(2.50m, "invalid"));
        Assert.Null(OptionBaseline.JqByOuLine(2.50m, "-1"));
    }

    [Fact]
    public void FilterMilk_ExcludesFlatHighOuJqFromCurated_KeepsSharpAndNull()
    {
        var flat378 = new MilkCuratedInput(JcPlayTypes.Jq, "西甲", false, 4.05m, null, null, 20.16m, true, false, true, 0.856m, 0.816m, 1, "3", PreKickOuLine: 3.78m);
        var flat325 = new MilkCuratedInput(JcPlayTypes.Jq, "英超", false, 3.50m, null, null, 22.65m, true, false, true, 0.740m, 0.793m, 2, "3", PreKickOuLine: 3.25m);
        var sharp324 = new MilkCuratedInput(JcPlayTypes.Jq, "英超", false, 3.40m, null, null, 23.00m, true, false, true, 0.750m, 0.782m, 3, "3", PreKickOuLine: 3.24m);
        var sharp232 = new MilkCuratedInput(JcPlayTypes.Jq, "西甲", false, 3.10m, null, null, 25.51m, true, false, true, 0.692m, 0.791m, 4, "2", PreKickOuLine: 2.32m);
        var missing = new MilkCuratedInput(JcPlayTypes.Jq, "意甲", false, 3.05m, null, null, 26.26m, true, false, true, 0.680m, 0.801m, 5, "2", PreKickOuLine: null);

        var res = BoardCuratedDisplay.FilterMilk(new[] { flat378, flat325, sharp324, sharp232, missing });
        Assert.Equal(new long?[] { 3, 4, 5 }, res.Shown.Select(x => x.MatchId).ToArray());
        Assert.Equal(2, res.Excluded.Count(e => e.ReasonCode == "jq-high-ou-flat"));
    }

    [Fact]
    public void RankJqGlobalCapDecoupled_PrefersBaselineEvOverLowOdds2GoalProb()
    {
        var twoLowEv = new MilkPick { MatchId = 1, PlayType = JcPlayTypes.Jq, OptionCode = "2", Odds = 3.10m, ModelProbability = 26.26m, BaselineEv = 0.692m, Ev = 0.814m };
        var twoLowEv2 = new MilkPick { MatchId = 2, PlayType = JcPlayTypes.Jq, OptionCode = "2", Odds = 3.05m, ModelProbability = 25.90m, BaselineEv = 0.680m, Ev = 0.790m };
        var threeHighEv = new MilkPick { MatchId = 3, PlayType = JcPlayTypes.Jq, OptionCode = "3", Odds = 4.05m, ModelProbability = 20.16m, BaselineEv = 0.856m, Ev = 0.816m };
        var oneHighEv = new MilkPick { MatchId = 4, PlayType = JcPlayTypes.Jq, OptionCode = "1", Odds = 4.80m, ModelProbability = 17.50m, BaselineEv = 0.819m, Ev = 0.840m };

        var kept = MilkPickEngine.RankJqGlobalCapDecoupled(new[] { twoLowEv, twoLowEv2, threeHighEv, oneHighEv }).ToList();
        // 2027-01-02：取消全局 2 注硬上限，4 场符合条件全部放出，按 BaselineEv 降序排列。
        Assert.Equal(new long?[] { 3, 4, 1, 2 }, kept.Select(p => p.MatchId).ToArray());
    }

    [Fact]
    public void OptionBaseline_DropsGlobalBfAllAndBqForwardDefault()
    {
        Assert.Null(OptionBaseline.Pct("英超", JcPlayTypes.Bf, "1:1", 1.40m, 4.50m, 2.50m));
        Assert.Null(OptionBaseline.Pct("英超", JcPlayTypes.Bf, "0:0", 2.60m, 2.60m, 2.00m));
        Assert.Null(OptionBaseline.Pct("不存在的测试联赛", JcPlayTypes.Bq, "3-3", null, null));
        Assert.NotNull(OptionBaseline.Pct("英超", JcPlayTypes.Bq, "3-3", 1.40m, 4.50m));
    }

    [Fact]
    public void InterpolatedPct_EliminatesHardCliffAt275()
    {
        var g2_274 = JqOuLineBaseline.Pct(2.74m, "2")!.Value;
        var g2_276 = JqOuLineBaseline.Pct(2.76m, "2")!.Value;
        var g3_274 = JqOuLineBaseline.Pct(2.74m, "3")!.Value;
        var g3_276 = JqOuLineBaseline.Pct(2.76m, "3")!.Value;
        Assert.True(Math.Abs(g2_274 - g2_276) < 0.5m, $"2-goal cliff too large: {g2_274} vs {g2_276}");
        Assert.True(Math.Abs(g3_274 - g3_276) < 0.5m, $"3-goal cliff too large: {g3_274} vs {g3_276}");
        // At 2.50 / 3.00 centers, exact empirical values are preserved.
        Assert.Equal(26.74m, JqOuLineBaseline.Pct(2.50m, "2"));
        Assert.Equal(26.57m, JqOuLineBaseline.Pct(3.00m, "3"));
    }

    [Fact]
    public void SpfHighConfidence_IsGeneratedWithoutOldOdds4DeadRule()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 20; i++)
        {
            samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "强主", AwayTeam = "弱" + i, HomeScore = 3, AwayScore = 0 });
            samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "弱客", AwayTeam = "强" + i, HomeScore = 0, AwayScore = 3 });
        }
        var model = ScorelineModel.Fit(samples);
        var rec = new MatchRecommendation
        {
            Board = Boards.Jc,
            MatchNo = "周六099",
            MatchId = 999001,
            LeagueName = "英超",
            HomeTeam = "强主",
            AwayTeam = "弱客",
            MatchTime = DateTime.Today.AddHours(20),
            TotalLine = 2.5m
        };
        var odds = new Dictionary<long, List<JcOddsHistoryPoint>>
        {
            [999001] = new()
            {
                new() { MatchId = 999001, PlayType = JcPlayTypes.Spf, OptionCode = "3", OptionName = "胜", Odds = 1.65m },
                new() { MatchId = 999001, PlayType = JcPlayTypes.Spf, OptionCode = "1", OptionName = "平", Odds = 3.80m },
                new() { MatchId = 999001, PlayType = JcPlayTypes.Spf, OptionCode = "0", OptionName = "负", Odds = 4.20m }
            }
        };
        var picks = MilkPickEngine.Build(new[] { rec }, odds, model);
        var spf = picks.FirstOrDefault(p => p.PlayType == JcPlayTypes.Spf && p.OptionCode == "3");
        Assert.NotNull(spf);
        Assert.True(spf!.ModelProbability >= 55m);
    }

    [Fact]
    public void BqForwardLowOdds_Under3_AreBlocked()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 20; i++)
        {
            samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "强主", AwayTeam = "弱" + i, HomeScore = 3, AwayScore = 0 });
            samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "弱客", AwayTeam = "强" + i, HomeScore = 0, AwayScore = 3 });
        }
        var model = ScorelineModel.Fit(samples);
        var rec = new MatchRecommendation
        {
            Board = Boards.Jc,
            MatchNo = "周六098",
            MatchId = 999002,
            LeagueName = "英超",
            HomeTeam = "强主",
            AwayTeam = "弱客",
            MatchTime = DateTime.Today.AddHours(20),
            TotalLine = 2.5m
        };
        var odds = new Dictionary<long, List<JcOddsHistoryPoint>>
        {
            [999002] = new()
            {
                new() { MatchId = 999002, PlayType = JcPlayTypes.Bq, OptionCode = "3-3", OptionName = "胜胜", Odds = 2.40m },
                new() { MatchId = 999002, PlayType = JcPlayTypes.Bq, OptionCode = "0-0", OptionName = "负负", Odds = 2.80m },
                new() { MatchId = 999002, PlayType = JcPlayTypes.Bq, OptionCode = "1-1", OptionName = "平平", Odds = 6.00m }
            }
        };
        var picks = MilkPickEngine.Build(new[] { rec }, odds, model);
        Assert.DoesNotContain(picks, p => p.PlayType == JcPlayTypes.Bq && p.OptionCode is "3-3" or "0-0" && p.Odds < 3.0m);
    }
}
