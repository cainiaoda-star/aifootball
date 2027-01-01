using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class AuditFixes20261231Tests
{
    [Theory]
    [InlineData("利物浦u20", "u20")]
    [InlineData("阿森纳u21", "u21")]
    [InlineData("切尔西u22", "u22")]
    [InlineData("曼联u23", "u23")]
    [InlineData("皇马U19", "U19")]
    public void TeamNames_HierarchyMark_MatchesLowercaseU20ToU23(string name, string expected)
    {
        Assert.Equal(expected, TeamNames.HierarchyMark(name));
        Assert.True(TeamNames.IsReserveOrYouth(name));
    }

    [Fact]
    public void OptionBaseline_JcToEuro_AndLerpBand_EliminateCliff()
    {
        Assert.Equal(1.08m, OptionBaseline.JcToEuro);
        var edges = new[] { 1.60m, 1.90m, 2.20m, 2.60m };
        var vals = new[] { 48.42m, 33.00m, 26.53m, 21.32m, 12.62m };
        var v1 = OptionBaseline.LerpBand(edges, vals, 1.59m);
        var v2 = OptionBaseline.LerpBand(edges, vals, 1.61m);
        Assert.True(Math.Abs(v1 - v2) < 2.0m, $"Expected smooth transition, got {v1} vs {v2}");
    }

    [Fact]
    public void BoardCuratedDisplay_UnlocksNspf_AndChecksLatestSnapshotMaxOdds()
    {
        var nspf = new MilkCuratedInput(
            JcPlayTypes.Nspf, "英超", false, 4.00m, 4.00m, 4.00m, 25.0m, true, false, true, null, 1.00m, 1001, "3");
        var resNspf = BoardCuratedDisplay.FilterMilk(new[] { nspf });
        Assert.Single(resNspf.Shown);

        var creepHigh = new MilkCuratedInput(
            JcPlayTypes.Jq, "英超", false, 9.50m, 9.50m, 10.40m, 12.0m, true, false, true, 0.80m, 0.80m, 1002, "5");
        var resCreep = BoardCuratedDisplay.FilterMilk(new[] { creepHigh });
        Assert.Empty(resCreep.Shown);
        Assert.Contains(resCreep.Excluded, e => e.ReasonCode == "high-odds");
    }

    [Fact]
    public void MilkPickEngine_Compatible_BlocksZeroVsHalfDraw_AndLowJqVsReversal()
    {
        var jq0 = new MilkPick { PlayType = JcPlayTypes.Jq, OptionCode = "0" };
        var jq2 = new MilkPick { PlayType = JcPlayTypes.Jq, OptionCode = "2" };
        Assert.False(MilkPickEngine.Compatible(jq0, new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "1-3" }));
        Assert.False(MilkPickEngine.Compatible(jq0, new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "1-0" }));
        Assert.False(MilkPickEngine.Compatible(jq2, new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "3-0" }));
        Assert.False(MilkPickEngine.Compatible(jq2, new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "0-3" }));
    }

    [Fact]
    public void MilkPickEngine_BlendNormalizer_DeduplicatesSameOption()
    {
        var single = new[]
        {
            new JcOddsHistoryPoint { PlayType = JcPlayTypes.Jq, OptionCode = "2", Odds = 3.50m },
            new JcOddsHistoryPoint { PlayType = JcPlayTypes.Jq, OptionCode = "3", Odds = 3.30m }
        };
        var dup = single.Concat(new[]
        {
            new JcOddsHistoryPoint { PlayType = JcPlayTypes.Jq, OptionCode = "2", Odds = 3.50m }
        }).ToList();
        Assert.Equal(
            MilkPickEngine.BlendNormalizer(single, JcPlayTypes.Jq, 1.255m),
            MilkPickEngine.BlendNormalizer(dup, JcPlayTypes.Jq, 1.255m));
    }

    [Fact]
    public void SteadyPickRules_MaxOverRoundTightened_AndBdNetEv65Computed()
    {
        Assert.Equal(1.25m, SteadyPickRules.MaxOverRound);
        var pick = new BdSpfPick { HandicapProbability = 50.0m, HandicapOdds = 2.40m };
        Assert.Equal(0.780m, BdSpfPickService.NetEv65(pick));
    }

    [Fact]
    public void AlgorithmHealthReport_CatchesRelativeOverconfidence_AndBdMidZoneAnd30d()
    {
        var result = AlgorithmHealthReport.Evaluate(new AlgorithmHealthReport.Input
        {
            ShortDays = 30,
            LongDays = 90,
            LongPlays = new[]
            {
                new AlgorithmHealthReport.PlaySnapshot("BQ", Total: 60, Hit: 4, Roi: 0.780m, AvgOdds: 9.00m, AvgModelProbPct: 10.5m)
            },
            ShortBd = new[]
            {
                new AlgorithmHealthReport.BdSnapshot("steady", Settled: 40, Hits: 18, RoiBoard: 0.920m, RoiFinal: 0.950m, RoiFinalNet65: 0.618m, AvgOdds: 2.10m)
            }
        });

        Assert.Contains(result.Findings, f => f.Level == "黄灯" && f.Scope == "大奶 BQ (90d) 校准");
        Assert.Contains(result.Findings, f => f.Level == "黄灯" && f.Scope == "北单 稳健 (30d)");
    }

    [Theory]
    [InlineData(new[] { "澳超", "西悉尼", "麦克阿瑟FC", "析 亚 欧 推" }, 0)]
    [InlineData(new[] { "英超", "主队", "客队", "推荐" }, 0)]
    [InlineData(new[] { "英超", "主队", "客队", "推迟" }, 2)]
    [InlineData(new[] { "英超", "主队", "客队", "取消" }, 2)]
    [InlineData(new[] { "英超", "主队", "客队", "延期" }, 2)]
    [InlineData(new[] { "英超", "主队", "客队", "完" }, 3)]
    public void FiveHundredMatchSource_ParseStatus_DoesNotMisclassifyRecommendLinkAsCancelled(string[] texts, int expected)
    {
        Assert.Equal(expected, FiveHundredMatchSource.ParseStatus(texts));
    }
}
