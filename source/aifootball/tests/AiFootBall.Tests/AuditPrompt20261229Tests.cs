using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class AuditPrompt20261229Tests
{
    [Fact]
    public void Item1_Curated_ExcludesBfAndBq10_KeepsOtherPlaysAndBqCodes()
    {
        var inputs = new[]
        {
            new MilkCuratedInput(JcPlayTypes.Bf, "英超", false, 8.5m, null, null, 12m, true, false, true, 0.90m, 1.02m, MatchId: 1, OptionCode: "1:0"),
            new MilkCuratedInput(JcPlayTypes.Bq, "英超", false, 8.5m, null, null, 14m, true, false, true, 0.90m, 1.19m, MatchId: 2, OptionCode: "1-0"),
            new MilkCuratedInput(JcPlayTypes.Jq, "英超", false, 3.4m, null, null, 24m, true, false, true, 0.85m, 0.82m, MatchId: 3, OptionCode: "2"),
            new MilkCuratedInput(JcPlayTypes.Nspf, "英超", false, 2.0m, null, null, 58m, true, false, true, 0.85m, 1.16m, MatchId: 4, OptionCode: "3"),
            new MilkCuratedInput(JcPlayTypes.Spf, "英超", false, 1.7m, null, null, 60m, true, false, true, 0.84m, 1.02m, MatchId: 5, OptionCode: "3"),
            new MilkCuratedInput(JcPlayTypes.Bq, "英超", false, 5.5m, null, null, 18m, true, false, true, 0.83m, 0.99m, MatchId: 6, OptionCode: "1-1"),
        };

        var result = BoardCuratedDisplay.FilterMilk(inputs);
        Assert.Equal(4, result.Shown.Count);
        Assert.DoesNotContain(result.Shown, x => x.PlayType == JcPlayTypes.Bf);
        Assert.DoesNotContain(result.Shown, x => x.PlayType == JcPlayTypes.Bq && x.OptionCode == "1-0");
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Jq);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Nspf);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Spf);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Bq && x.OptionCode == "1-1");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bf-excluded-curated");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bq-blocked-curated");
    }

    [Fact]
    public void Item2_OddsHttpStats_Delta_HandlesAccumulationAndReset()
    {
        var before = new OddsHttpStats(Ok: 100, Http428: 5, Http429: 2, Challenge: 1, Verify: 0);
        var after = new OddsHttpStats(Ok: 180, Http428: 8, Http429: 2, Challenge: 3, Verify: 1);
        var delta = OddsHttpStats.Delta(before, after);
        Assert.Equal(new OddsHttpStats(80, 3, 0, 2, 1), delta);

        // 重置边界：after < before 时各项非负归零
        var resetAfter = new OddsHttpStats(Ok: 10, Http428: 0, Http429: 0, Challenge: 0, Verify: 0);
        var resetDelta = OddsHttpStats.Delta(before, resetAfter);
        Assert.Equal(new OddsHttpStats(0, 0, 0, 0, 0), resetDelta);

        // 只读快照方法可正常调用
        _ = OddsHttp.SnapshotStats();
    }

    [Fact]
    public void Item3_BdRoiAndNet65_AndDeepHandicapStillBlocked()
    {
        Assert.Equal(0m, FinalPriceMath.Roi(0, 10m));
        Assert.Equal(0m, FinalPriceMath.BdNet65(0m));
        Assert.Equal(0.968m, FinalPriceMath.Roi(10, 9.68m));
        var roiFinal = FinalPriceMath.Roi(10, 12.10m);
        Assert.Equal(1.210m, roiFinal);
        Assert.Equal(0.786m, FinalPriceMath.BdNet65(roiFinal));

        Assert.True(BoardCuratedDisplay.IsBdHandicapAllowed(0m));
        Assert.False(BoardCuratedDisplay.IsBdHandicapAllowed(1m));
        Assert.True(BoardCuratedDisplay.IsBdHandicapAllowed(-1m));
        Assert.False(BoardCuratedDisplay.IsBdHandicapAllowed(2m));
        Assert.False(BoardCuratedDisplay.IsBdHandicapAllowed(-2m));
        Assert.False(BoardCuratedDisplay.IsBdHandicapAllowed(-3m));

        var note = new BdSpfRecord().Note;
        Assert.Contains("RoiBoard", note);
        Assert.Contains("RoiFinalNet65", note);
        Assert.Contains("0.65", note);
    }

    [Theory]
    [InlineData(0, '3', "胜", "北单不让球：胜", 1.80, 3.50, 4.20, 2.5)]
    [InlineData(0, '1', "平局", "北单不让球：平局", 3.10, 2.10, 3.10, 1.5)]
    [InlineData(0, '0', "负", "北单不让球：负", 4.20, 3.50, 1.80, 2.5)]
    [InlineData(1, '3', "让胜", "北单让+1：让胜", 2.00, 3.30, 3.40, 2.5)]
    [InlineData(-1, '0', "让负", "北单让-1：让负", 2.00, 3.30, 3.40, 2.5)]
    [InlineData(-2, '3', "让胜", "北单让-2：让胜", 1.08, 11.00, 25.00, 4.0)]
    public void Item4_BdHandicapZeroAndNonZero_LabelsConsistent(
        int handicap, char side, string expectedSideLabel, string expectedPrefix,
        double spfH, double spfD, double spfA, double totalLine)
    {
        var label = BoardCuratedDisplay.BdHandicapSideLabel(handicap, side, side == '3' ? "让胜" : side == '1' ? "让平" : "让负");
        Assert.Equal(expectedSideLabel, label);

        var spWin = side == '3' ? 1.50m : 4.20m;
        var spDraw = side == '1' ? 1.50m : 4.20m;
        var spLoss = side == '0' ? 1.50m : 4.20m;
        var rec = new MatchRecommendation { RecResult = side, Handicap = handicap, HomeTeam = "主", AwayTeam = "客" };
        RecommendationSelection.ApplyBdHandicap(
            rec, spfHome: (decimal)spfH, spfDraw: (decimal)spfD, spfAway: (decimal)spfA, totalLine: (decimal)totalLine,
            spWin: spWin, spDraw: spDraw, spLoss: spLoss);
        if (handicap == 0)
        {
            Assert.StartsWith("北单不让球：", rec.SignalDesc);
            Assert.DoesNotContain("让0", rec.SignalDesc);
            Assert.DoesNotContain("让胜", rec.SignalDesc);
            Assert.DoesNotContain("让负", rec.SignalDesc);
        }
        else
        {
            Assert.StartsWith($"北单让{(handicap > 0 ? $"+{handicap}" : $"{handicap}")}：", rec.SignalDesc);
        }
        Assert.StartsWith(expectedPrefix, rec.SignalDesc);
    }

    [Fact]
    public void Item5_DailyReview_HeaderMatchesActualBodyStructure()
    {
        var text = DailyReview.Render(new DateTime(2026, 12, 28), new DateTime(2026, 12, 29, 8, 20, 0), Array.Empty<ReviewRow>());
        Assert.DoesNotContain("见「大奶」一节", text);
        Assert.Contains("见各场标题中的 🍓大奶 标注", text);
    }
}
