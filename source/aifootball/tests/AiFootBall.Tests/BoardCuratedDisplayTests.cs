using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class BoardCuratedDisplayTests
{
    private static MilkCuratedInput Jq(
        string league = "\u82f1\u8d85",
        bool oc = false,
        decimal board = 4m,
        decimal? first = null,
        decimal? latest = null,
        decimal prob = 10m,
        bool voided = false,
        bool jcSpfBooked = true,
        string play = JcPlayTypes.Jq,
        decimal? baselineEv = 0.82m) =>
        new(play, league, oc, board, first, latest, prob, jcSpfBooked, voided, true, baselineEv, board * prob / 100m);

    [Fact]
    public void FilterMilk_AllowsMixedPlays_WhenOnSaleAndConfident()
    {
        var source = new[]
        {
            Jq(prob: 30, baselineEv: 0.8m),
            Jq(prob: 20, baselineEv: 0.75m),
            new MilkCuratedInput(JcPlayTypes.Bf, "\u82f1\u8d85", false, 10, null, null, 50, true, false, true, 0.9m, 5m),
            new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 8, null, null, 40, true, false, true, 0.88m, 3.5m),
        };
        var result = BoardCuratedDisplay.FilterMilk(source);
        Assert.Equal(4, result.Shown.Count);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Bf);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Bq);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "play-type");
    }

    [Fact]
    public void FilterMilk_CapsAtFour_ByCuratedScore()
    {
        var source = Enumerable.Range(0, 7).Select(i => Jq(prob: 10m + i, baselineEv: 0.7m + i * 0.02m)).ToList();
        var result = BoardCuratedDisplay.FilterMilk(source);
        Assert.Equal(4, result.Shown.Count);
        Assert.Equal(new[] { 16m, 15m, 14m, 13m }, result.Shown.Select(s => s.ModelProbability).ToArray());
        Assert.Equal(3, result.Excluded.Count(e => e.ReasonCode == "cap"));
    }

    [Fact]
    public void FilterMilk_IncludesNoSpfJq_WhenOtherRulesPass()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[]
        {
            Jq(prob: 99, jcSpfBooked: false),
            Jq(prob: 10, jcSpfBooked: true)
        });
        Assert.Equal(2, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "no-spf");
        Assert.Equal(new[] { 99m, 10m }, result.Shown.Select(s => s.ModelProbability).OrderByDescending(x => x).ToArray());
    }

    [Fact]
    public void FilterMilk_BlocksOverconfident()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[] { Jq(oc: true, prob: 99), Jq(prob: 10) });
        Assert.Single(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "overconfident");
    }

    [Theory]
    [InlineData("\u65e5\u804c\u8054")]
    [InlineData("\u97e9K\u8054\u8d5b")]
    [InlineData("\u6fb3\u8d85")]
    [InlineData("\u5e0c\u814a\u8d85")]
    [InlineData("\u5e0c\u814a\u676f")]
    public void FilterMilk_BlocksOutOfScopeLeagues(string league)
    {
        var result = BoardCuratedDisplay.FilterMilk(new[] { Jq(league: league), Jq() });
        Assert.Single(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "league" && e.Item.LeagueName == league);
    }

    [Fact]
    public void FilterMilk_AllowsHeYiInWhitelist()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[] { Jq(league: "\u8377\u4e59", prob: 60), Jq(prob: 10) });
        Assert.Equal(2, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "league");
    }

    [Fact]
    public void OddsDrift_UsesFirstSnapshot_NotBoardWhenFirstPresent()
    {
        var item = Jq(board: 5m, first: 4m, latest: 4.5m);
        Assert.True(BoardCuratedDisplay.IsOddsDriftFirstVsLatest(item));
        Assert.Contains("basis=4", BoardCuratedDisplay.FormatOddsDriftReason(item));
    }

    [Fact]
    public void OddsDrift_SkipsWhenNoLatestSnapshot()
    {
        Assert.False(BoardCuratedDisplay.IsOddsDriftFirstVsLatest(Jq(board: 4m, first: 4m, latest: null)));
    }

    [Fact]
    public void FilterMilk_OddsDriftReasonCarriesFirstAndLatest()
    {
        var drift = Jq(board: 4m, first: 4m, latest: 4.5m, prob: 15);
        var ok = Jq(prob: 20);
        var result = BoardCuratedDisplay.FilterMilk(new[] { drift, ok });
        Assert.Single(result.Shown);
        var ex = result.Excluded.Single(e => e.ReasonCode == "odds-drift");
        Assert.Contains("first=4", ex.Reason);
        Assert.Contains("latest=4.5", ex.Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1)]
    public void FilterBd_AllowsShallowHandicaps(decimal hcp)
    {
        var pick = BdPick(hcp, "\u82f1\u8d85", 40, 36, 50);
        Assert.Single(BoardCuratedDisplay.FilterBdSteady(new[] { pick }).Shown);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public void FilterBd_BlocksDeepHandicap(decimal hcp)
    {
        var pick = BdPick(hcp, "\u82f1\u8d85", 40, 36, 50);
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { pick });
        Assert.Empty(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "handicap");
    }

    [Fact]
    public void FilterBd_BlocksModelMarketGap15pp()
    {
        var blocked = BdPick(-1, "\u82f1\u8d85", model: 50, market: 34, prob: 70);
        var ok = BdPick(-1, "\u82f1\u8d85", model: 40, market: 36, prob: 50);
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { blocked, ok });
        Assert.Single(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "model-market");
    }

    [Fact]
    public void FilterBd_SortPrefersModelWithin5ppOverHigherGap()
    {
        var gap8 = BdPick(0, "\u82f1\u8d85", model: 43, market: 35, prob: 70, no: "8");
        var gap3 = BdPick(0, "\u6cd5\u7532", model: 41, market: 38, prob: 68, no: "3");
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { gap8, gap3 });
        Assert.Equal(2, result.Shown.Count);
        Assert.Equal(68m, result.Shown[0].HandicapProbability);
        Assert.Equal(70m, result.Shown[1].HandicapProbability);
    }

    [Fact]
    public void FilterBd_StrictTier_KeepsFourWithin5pp_WhenHighProbGap8ppWouldOutrank()
    {
        var gap8High = BdPick(0, "\u6cd5\u7532", model: 72, market: 64, prob: 64, no: "gap8");
        var within1 = BdPick(-1, "\u82f1\u8d85", model: 60, market: 58, prob: 58, no: "w1");
        var within2 = BdPick(1, "\u6cd5\u7532", model: 59, market: 55, prob: 55, no: "w2");
        var within3 = BdPick(-1, "\u897f\u7532", model: 54, market: 52, prob: 52, no: "w3");
        var within4 = BdPick(0, "\u610f\u7532", model: 50, market: 48, prob: 48, no: "w4");

        var result = BoardCuratedDisplay.FilterBdSteady(new[] { gap8High, within1, within2, within3, within4 });
        Assert.Equal(4, result.Shown.Count);
        Assert.All(result.Shown, p => Assert.True(p.HandicapProbability is 58 or 55 or 52 or 48));
        Assert.DoesNotContain(result.Shown, p => p.MatchNo == "gap8");
        Assert.Contains(result.Excluded, e => e.Item.MatchNo == "gap8" && e.ReasonCode == "cap");
    }

    [Theory]
    [InlineData(0, '3', "\u80dc", "\u8ba9\u80dc")]
    [InlineData(0, '1', "\u5e73\u5c40", "\u8ba9\u5e73")]
    [InlineData(0, '0', "\u8d1f", "\u8ba9\u8d1f")]
    [InlineData(-1, '3', "\u8ba9\u80dc", "\u8ba9\u80dc")]
    [InlineData(-1, '1', "\u8ba9\u5e73", "\u8ba9\u5e73")]
    [InlineData(1, '0', "\u8ba9\u8d1f", "\u8ba9\u8d1f")]
    public void BdHandicapSideLabel_LevelAndHandicap(decimal hcp, char side, string expected, string storedName)
    {
        Assert.Equal(expected, BoardCuratedDisplay.BdHandicapSideLabel(hcp, side, null));
        Assert.Equal(expected, BoardCuratedDisplay.BdHandicapSideLabel(hcp, side, storedName));
    }

    [Fact]
    public void BdHandicapSideLabel_NullHandicap_KeepsStoredName()
    {
        Assert.Equal("\u8ba9\u80dc", BoardCuratedDisplay.BdHandicapSideLabel(null, '3', "\u8ba9\u80dc"));
    }

    private static BdSpfPick BdPick(decimal handicap, string league, decimal model, decimal market, decimal prob, string no = "1") => new()
    {
        MatchNo = no,
        LeagueName = league,
        Handicap = handicap,
        HandicapModelProb = model,
        HandicapMarketProb = market,
        HandicapProbability = prob,
        HandicapOdds = 2.1m
    };
}