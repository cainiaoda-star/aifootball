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
    public void RowToPick_CuratedSortPrefersGapAtLeast5pp()
    {
        var gap8 = BdSpfPickRowDisplay.ToPick(SteadyRow("1", model: 43, market: 35, prob: 70));
        var gap3 = BdSpfPickRowDisplay.ToPick(SteadyRow("2", model: 41, market: 38, prob: 68, league: "\u6cd5\u7532"));
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { gap3, gap8 });
        Assert.Equal(2, result.Shown.Count);
        Assert.Equal(70m, result.Shown[0].HandicapProbability);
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

    [Theory]
    [InlineData("3", "\u8ba9\u80dc", "\u80dc")]
    [InlineData("1", "\u8ba9\u5e73", "\u5e73\u5c40")]
    [InlineData("0", "\u8ba9\u8d1f", "\u8d1f")]
    public void RowToPick_LevelHandicap_MapsSideAndHandicapNames(string hside, string stored, string expected)
    {
        var row = SteadyRow("3", model: 40, market: 38, prob: 55, hcp: 0, hside: hside, hsideName: stored);
        row.Side = hside;
        row.SideName = stored;
        var pick = BdSpfPickRowDisplay.ToPick(row);
        Assert.Equal(expected, pick.HandicapSideName);
        Assert.Equal(expected, pick.SideName);
    }

    [Fact]
    public void ApplyDisplayToDay_PostPath_MapsLevelZeroWithoutMutatingStoredSemantics()
    {
        var day = new BdSpfPickDay
        {
            Day = DateTime.Today,
            Steady =
            {
                new BdSpfPick
                {
                    MatchNo = "8",
                    Side = '3',
                    SideName = "\u8ba9\u80dc",
                    Handicap = 0,
                    HandicapSide = '3',
                    HandicapSideName = "\u8ba9\u80dc",
                    Reason = "\u8ba90\uff1b\u8ba9\u7403\u6982\u7387 45.4%"
                }
            }
        };
        BdSpfPickRowDisplay.ApplyDisplayToDay(day);
        var p = day.Steady[0];
        Assert.Equal("\u80dc", p.SideName);
        Assert.Equal("\u80dc", p.HandicapSideName);
        Assert.StartsWith("\u4e0d\u8ba9\u7403", p.Reason);
        Assert.DoesNotContain("\u8ba90", p.Reason);
    }

    [Fact]
    public void FormatReasonForDisplay_NonZeroHandicap_Unchanged()
    {
        var raw = "\u8ba9-1\uff1b\u8ba9\u7403\u6982\u7387 50%";
        Assert.Equal(raw, BdSpfPickRowDisplay.FormatReasonForDisplay(raw, -1));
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