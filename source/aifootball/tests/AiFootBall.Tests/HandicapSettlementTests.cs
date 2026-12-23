using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class HandicapSettlementTests
{
    private static ScorelineModel StrongHome()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 20; i++)
        {
            samples.Add(new ScoreSample { LeagueName = "\u82f1\u8d85", HomeTeam = "\u4e3b\u961f", AwayTeam = "\u5ba2" + i, HomeScore = 2, AwayScore = 1 });
            samples.Add(new ScoreSample { LeagueName = "\u82f1\u8d85", HomeTeam = "\u5ba2\u961f", AwayTeam = "\u4e3b" + i, HomeScore = 1, AwayScore = 2 });
        }
        return ScorelineModel.Fit(samples);
    }

    private static ScorelineModel StrongAway()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 24; i++)
            samples.Add(new ScoreSample { LeagueName = "\u82f1\u8d85", HomeTeam = "\u4e3b\u961f", AwayTeam = "\u5ba2" + i, HomeScore = 0, AwayScore = 2 });
        for (var i = 0; i < 6; i++)
            samples.Add(new ScoreSample { LeagueName = "\u82f1\u8d85", HomeTeam = "\u5ba2\u961f", AwayTeam = "\u4e3b" + i, HomeScore = 2, AwayScore = 1 });
        return ScorelineModel.Fit(samples);
    }

    private static MatchRecommendation Rec(long id, decimal handicap) => new()
    {
        Board = Boards.Jc,
        MatchNo = "\u5468\u4e09001",
        MatchId = id,
        LeagueName = "\u82f1\u8d85",
        HomeTeam = "\u4e3b\u961f",
        AwayTeam = "\u5ba2\u961f",
        MatchTime = DateTime.Today.AddHours(20),
        TotalLine = 2.5m,
        Handicap = handicap
    };

    private static JcOddsHistoryPoint Pt(long mid, string play, string code, decimal odds) => new()
    {
        MatchId = mid,
        PlayType = play,
        OptionCode = code,
        OptionName = code,
        Odds = odds
    };

    private static List<JcOddsHistoryPoint> FullNspfOdds(long mid) => new()
    {
        Pt(mid, JcPlayTypes.Nspf, "3", 4.5m),
        Pt(mid, JcPlayTypes.Nspf, "1", 4.5m),
        Pt(mid, JcPlayTypes.Nspf, "0", 4.5m),
        Pt(mid, JcPlayTypes.Spf, "3", 1.40m),
        Pt(mid, JcPlayTypes.Spf, "1", 4.20m),
        Pt(mid, JcPlayTypes.Spf, "0", 7.00m)
    };

    [Fact]
    public void MergePriceDivergenceNote_PreservesNspfHandicap_KeepsDivergenceOnTag()
    {
        const string kNote = "k=-1;k-source=captured-at;evidence=milk-engine";
        const string divNote = "away-fake-hot-sample";
        var merged = OfficialTicketFace.MergePriceDivergenceNote(JcPlayTypes.Nspf, kNote, divNote);
        Assert.Equal(kNote, merged);
        Assert.Equal(-1m, OfficialTicketFace.ParseNote(merged).Handicap);
        Assert.NotEqual(divNote, merged);
    }

    [Fact]
    public void Build_WithPriceDivergence_NspfPickStillParsesK()
    {
        var span = new PriceDivergence.PriceSpan(4.15m, 4.30m, 1.60m, 1.43m, 4.20m, 4.25m, 3.10m, 3.14m);
        var odds = FullNspfOdds(1);
        var result = MilkPickEngine.BuildDetailed(
            new[] { Rec(1, -1m) },
            new Dictionary<long, List<JcOddsHistoryPoint>> { [1] = odds },
            StrongHome(),
            priceSpans: new Dictionary<long, PriceDivergence.PriceSpan> { [1] = span });

        var nspfWin = result.Picks.Where(p => p.PlayType == JcPlayTypes.Nspf && p.OptionCode == "3").ToList();
        Assert.NotEmpty(nspfWin);
        foreach (var p in nspfWin)
        {
            Assert.Contains("k=-1", p.DivergenceNote, StringComparison.Ordinal);
            Assert.NotNull(OfficialTicketFace.ParseNote(p.DivergenceNote).Handicap);
            Assert.False(string.IsNullOrEmpty(p.DivergenceTag));
        }
    }

    [Fact]
    public void OfficialTicketFace_NspfMissingK_StaysUnsettled()
    {
        var d = OfficialTicketFace.Settle(JcPlayTypes.Nspf, "3", "k=absent;k-source=absent;evidence=x", 2, 0, null, null);
        Assert.Null(d.Hit);
        d = OfficialTicketFace.Settle(JcPlayTypes.Nspf, "3", null, 2, 0, null, null);
        Assert.Null(d.Hit);
    }

    [Fact]
    public void DailyFollow_NspfMissingK_IsNullHit_NotFalse()
    {
        var d = OfficialTicketFace.Settle(JcPlayTypes.Nspf, "3", null, 2, 0, null, null);
        Assert.Null(d.Hit);
        Assert.NotEqual(false, d.Hit);
    }

    [Fact]
    public void PaperFreeze_HandicapFromPickNote_OnlyK()
    {
        Assert.Equal(-1m, OfficialTicketFace.NspfHandicapFromNote("k=-1;k-source=captured-at;evidence=milk-engine"));
        Assert.Null(OfficialTicketFace.NspfHandicapFromNote("k=absent;k-source=absent;evidence=milk-engine"));
        Assert.Null(OfficialTicketFace.NspfHandicapFromNote(null));
    }

    [Fact]
    public void PaperSettle_UsesFrozenHandicap_NotCurrentMatchLine()
    {
        const decimal frozenK = -1m;
        const decimal wrongCurrentLine = 1m;
        // 让平 2:1，出注 k=-1 命中；若误用赛后当前盘口 +1 则判为未中。
        var hitFrozen = MilkPickMath.IsHit(JcPlayTypes.Nspf, "1", 2, 1, null, null, frozenK);
        var hitWrong = MilkPickMath.IsHit(JcPlayTypes.Nspf, "1", 2, 1, null, null, wrongCurrentLine);
        Assert.True(hitFrozen);
        Assert.False(hitWrong);
    }

    [Fact]
    public void NspfHandicapWin_GeneratedWhenOnSaleAndGatesPass()
    {
        var picks = MilkPickEngine.Build(
            new[] { Rec(1, -1m) },
            new Dictionary<long, List<JcOddsHistoryPoint>> { [1] = FullNspfOdds(1) },
            StrongHome());
        Assert.Contains(picks, p => p.PlayType == JcPlayTypes.Nspf && p.OptionCode == "3");
    }

    [Fact]
    public void NspfHandicapLose_GeneratedWhenOnSaleAndGatesPass()
    {
        // 主受让一球（+1）下让负单独过闸；与让胜夹具（主让 -1）对称。
        var picks = MilkPickEngine.Build(
            new[] { Rec(2, 1m) },
            new Dictionary<long, List<JcOddsHistoryPoint>> { [2] = FullNspfOdds(2) },
            StrongHome());
        Assert.Contains(picks, p => p.PlayType == JcPlayTypes.Nspf && p.OptionCode == "0");
    }

    [Fact]
    public void NspfHandicapWin_NotGeneratedWhenSideNotOnSale()
    {
        var odds = new List<JcOddsHistoryPoint>
        {
            Pt(3, JcPlayTypes.Nspf, "1", 4.5m),
            Pt(3, JcPlayTypes.Nspf, "0", 4.5m),
            Pt(3, JcPlayTypes.Spf, "3", 1.40m),
            Pt(3, JcPlayTypes.Spf, "1", 4.20m),
            Pt(3, JcPlayTypes.Spf, "0", 7.00m)
        };
        var picks = MilkPickEngine.Build(
            new[] { Rec(3, -1m) },
            new Dictionary<long, List<JcOddsHistoryPoint>> { [3] = odds },
            StrongHome());
        Assert.DoesNotContain(picks, p => p.PlayType == JcPlayTypes.Nspf && p.OptionCode == "3");
    }

    [Fact]
    public void NspfHandicapLose_NotGeneratedWhenSideNotOnSale()
    {
        var odds = new List<JcOddsHistoryPoint>
        {
            Pt(4, JcPlayTypes.Nspf, "3", 4.5m),
            Pt(4, JcPlayTypes.Nspf, "1", 4.5m),
            Pt(4, JcPlayTypes.Spf, "3", 1.40m),
            Pt(4, JcPlayTypes.Spf, "1", 4.20m),
            Pt(4, JcPlayTypes.Spf, "0", 7.00m)
        };
        var picks = MilkPickEngine.Build(
            new[] { Rec(4, -1m) },
            new Dictionary<long, List<JcOddsHistoryPoint>> { [4] = odds },
            StrongAway());
        Assert.DoesNotContain(picks, p => p.PlayType == JcPlayTypes.Nspf && p.OptionCode == "0");
    }
}