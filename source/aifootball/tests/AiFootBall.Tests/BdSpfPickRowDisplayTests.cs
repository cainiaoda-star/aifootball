using AiFootBall.Core.Models;
using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>读榜行映射 -> 精选筛选（无库，模拟 GetDayAsync 映射链）。</summary>
public sealed class BdSpfPickRowDisplayTests
{
    [Fact]
    public void RowToPick_MapsModelMarketProbs_AndCuratedFilterBlocks20pp()
    {
        var row = SteadyRow("1", model: 70, market: 50, prob: 80);
        var pick = BdSpfPickRowDisplay.ToPick(row);

        Assert.Equal(70m, pick.HandicapModelProb);
        Assert.Equal(50m, pick.HandicapMarketProb);

        var result = BoardCuratedDisplay.FilterBdSteady(new[] { pick });
        Assert.Empty(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "model-market");
    }

    [Fact]
    public void RowToPick_CuratedSortPrefersWithin5ppGap()
    {
        var gap8 = BdSpfPickRowDisplay.ToPick(SteadyRow("1", model: 43, market: 35, prob: 70));
        var gap3 = BdSpfPickRowDisplay.ToPick(SteadyRow("2", model: 41, market: 38, prob: 68, league: "\u6cd5\u7532"));
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { gap8, gap3 });
        Assert.Equal(2, result.Shown.Count);
        Assert.Equal(68m, result.Shown[0].HandicapProbability);
    }

    [Fact]
    public void RowToPick_NullModelMarket_AllowsCurated_NoModelMarketBlock()
    {
        var row = SteadyRow("9", model: null, market: null, prob: 72);
        var pick = BdSpfPickRowDisplay.ToPick(row);
        Assert.Null(pick.HandicapModelProb);
        Assert.Null(pick.HandicapMarketProb);

        var result = BoardCuratedDisplay.FilterBdSteady(new[] { pick });
        Assert.Single(result.Shown);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "model-market");
    }

    [Fact]
    public void RowToPick_LevelDraw_RenamesHandicapSideNameToPingJu()
    {
        var row = SteadyRow("3", model: 40, market: 38, prob: 55, hcp: 0, hside: "1", hsideName: "\u8ba9\u5e73");
        var pick = BdSpfPickRowDisplay.ToPick(row);
        Assert.Equal("\u5e73\u5c40", pick.HandicapSideName);
    }

    private static BdSpfPickRow SteadyRow(
        string no,
        decimal? model,
        decimal? market,
        decimal prob,
        string league = "\u82f1\u8d85",
        decimal hcp = -1,
        string hside = "3",
        string? hsideName = "\u8ba9\u80dc")
    {
        return new BdSpfPickRow
        {
            Kind = "steady",
            MatchId = 1000 + int.Parse(no),
            MatchNo = no,
            LeagueName = league,
            HomeTeam = "A",
            AwayTeam = "B",
            Handicap = hcp,
            HandicapSide = hside,
            HandicapSideName = hsideName,
            HandicapProbability = prob,
            HandicapOdds = 2.1m,
            HandicapModelProb = model,
            HandicapMarketProb = market
        };
    }
}