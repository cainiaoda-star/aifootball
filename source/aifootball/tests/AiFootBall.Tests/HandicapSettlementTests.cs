using AiFootBall.Core.Models;
using AiFootBall.Data;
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
        var row = new DailyFollowRow
        {
            PlayType = JcPlayTypes.Nspf,
            OptionCode = "3",
            Reason = "\u6a21\u578b \u8ba9\u80dc \u6982\u7387 55.0%\uff0c\u8d54\u7387 2.00"
        };
        var score = new ReviewScore { HomeScore = 2, AwayScore = 0 };
        var (hit, altHit, _, _, _) = DailyFollowService.Judge(row, score);
        Assert.Null(hit);
        Assert.Null(altHit);
        Assert.True(DailyFollowService.AltNspfUndecided(row, altHit) is false);
    }

    [Fact]
    public void DailyFollow_Judge_AltNspfUsesOwnK_NotMainReason()
    {
        var row = new DailyFollowRow
        {
            PlayType = JcPlayTypes.Jq,
            OptionCode = "2",
            Reason = "\u6a21\u578b \u603b\u8fdb\u7403 2\u7403 \u6982\u7387 20.0%\uff0c\u8d54\u7387 4.20",
            AltPlayType = JcPlayTypes.Nspf,
            AltOptionCode = "3",
            AltReason = "\u6a21\u578b \u8ba9\u80dc \u6982\u7387 55.0%\uff0c\u8d54\u7387 2.00 [k=-1;k-source=captured-at;evidence=milk-engine]"
        };
        var score = new ReviewScore { HomeScore = 2, AwayScore = 0 };
        var (hit, altHit, _, _, _) = DailyFollowService.Judge(row, score);
        Assert.True(hit);
        Assert.True(altHit);
    }

    [Fact]
    public void DailyFollow_Judge_AltNspfMissingK_StayUndecided()
    {
        var row = new DailyFollowRow
        {
            PlayType = JcPlayTypes.Jq,
            OptionCode = "3",
            Reason = "\u6a21\u578b \u603b\u8fdb\u7403 3\u7403 \u6982\u7387 23.0%\uff0c\u8d54\u7387 3.40",
            AltPlayType = JcPlayTypes.Nspf,
            AltOptionCode = "3",
            AltReason = "\u6a21\u578b \u8ba9\u80dc \u6982\u7387 55.0%\uff0c\u8d54\u7387 2.00"
        };
        var score = new ReviewScore { HomeScore = 2, AwayScore = 1 };
        var (hit, altHit, _, _, _) = DailyFollowService.Judge(row, score);
        Assert.True(hit);
        Assert.Null(altHit);
        Assert.True(DailyFollowService.AltNspfUndecided(row, altHit));
    }

    [Fact]
    public void SettleBranch_PrimaryHit_AltNspfMissingK_CountsSettled_HitRate_AltHitNull()
    {
        var row = new DailyFollowRow
        {
            MatchId = 9001,
            PlayType = JcPlayTypes.Jq,
            OptionCode = "3",
            OptionName = "3\u7403",
            ModelProbability = 23m,
            Reason = "\u6a21\u578b \u603b\u8fdb\u7403 3\u7403 \u6982\u7387 23.0%\uff0c\u8d54\u7387 3.40",
            AltPlayType = JcPlayTypes.Nspf,
            AltOptionCode = "3",
            AltReason = "\u6a21\u578b \u8ba9\u80dc \u6982\u7387 55.0%\uff0c\u8d54\u7387 2.00"
        };
        var score = new ReviewScore { HomeScore = 2, AwayScore = 1 };
        var (hit, altHit, _, _, _) = DailyFollowService.Judge(row, score);
        Assert.True(hit);
        Assert.Null(altHit);

        var branch = DailyFollowService.DecideSettleBranch(row, hit, altHit, scoreFinished: true);
        Assert.Equal(DailyFollowService.DailyFollowSettleBranch.SettlePrimaryAltNspfUndecided, branch);

        DailyFollowService.ApplySettleBranchForTest(row, branch, hit!.Value, altHit, "primary-review");
        Assert.True(DailyFollowService.CountsInSettledStats(row));
        Assert.NotNull(row.SettledAt);
        Assert.True(row.Hit);
        Assert.Null(row.AltHit);

        var settled = new List<DailyFollowRow> { row }.Where(DailyFollowService.CountsInSettledStats).ToList();
        Assert.Single(settled);
        var hitCount = settled.Count(r => r.Hit == true);
        var hitRate = settled.Count > 0 ? Math.Round(100.0 * hitCount / settled.Count, 1) : 0d;
        Assert.Equal(1, hitCount);
        Assert.Equal(100.0, hitRate);
        Assert.Equal(0, settled.Count(r => r.AltHit == true));
    }

    [Fact]
    public void SettleBranch_PrimaryNspfMissingK_SkipsWithoutSettledAt()
    {
        var row = new DailyFollowRow
        {
            PlayType = JcPlayTypes.Nspf,
            OptionCode = "3",
            Reason = "\u6a21\u578b \u8ba9\u80dc \u6982\u7387 55.0%\uff0c\u8d54\u7387 2.00"
        };
        var score = new ReviewScore { HomeScore = 2, AwayScore = 0 };
        var (hit, altHit, _, _, _) = DailyFollowService.Judge(row, score);
        var branch = DailyFollowService.DecideSettleBranch(row, hit, altHit, scoreFinished: true);
        Assert.Equal(DailyFollowService.DailyFollowSettleBranch.SkipPrimaryUndecided, branch);
        Assert.False(DailyFollowService.CountsInSettledStats(row));
    }

    [Fact]
    public void DailyFollow_Judge_BothNspf_EachUsesOwnK()
    {
        var row = new DailyFollowRow
        {
            PlayType = JcPlayTypes.Nspf,
            OptionCode = "1",
            Reason = "\u4e3b [k=-1;k-source=captured-at;evidence=milk-engine]",
            AltPlayType = JcPlayTypes.Nspf,
            AltOptionCode = "0",
            AltReason = "\u5907 [k=+1;k-source=captured-at;evidence=milk-engine]"
        };
        // 2:1 让平 k=-1 命中；让负 k=+1 不命中
        var score = new ReviewScore { HomeScore = 2, AwayScore = 1 };
        var (hit, altHit, _, _, _) = DailyFollowService.Judge(row, score);
        Assert.True(hit);
        Assert.False(altHit);
    }

    [Fact]
    public void PaperTradeRepository_FreezeAndSettle_ReadsHandicapFromNoteOnly()
    {
        var repoPath = Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(), "src", "AiFootBall.Data", "PaperTradeRepository.cs"));
        Assert.True(File.Exists(repoPath), repoPath);
        var sql = File.ReadAllText(repoPath);
        Assert.Contains("NspfHandicapFromNote(r.DivergenceNote)", sql, StringComparison.Ordinal);
        Assert.Contains("t.Handicap AS Handicap", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("COALESCE(t.Handicap, m.Handicap)", sql, StringComparison.Ordinal);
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
        // 主受让一球（+1）下让负单独过闸（需客队实际占优且市场方向不与客胜严重背离）。
        // 2026-12-26 P0-5/P0-2 修复后，原 StrongHome()+SPF主胜1.40 夹具中的低概率让负不再漏过 0m 下限。
        var odds = new List<JcOddsHistoryPoint>
        {
            Pt(2, JcPlayTypes.Nspf, "3", 4.5m),
            Pt(2, JcPlayTypes.Nspf, "1", 4.5m),
            Pt(2, JcPlayTypes.Nspf, "0", 4.5m),
            Pt(2, JcPlayTypes.Spf, "3", 5.50m),
            Pt(2, JcPlayTypes.Spf, "1", 4.20m),
            Pt(2, JcPlayTypes.Spf, "0", 1.55m)
        };
        var picks = MilkPickEngine.Build(
            new[] { Rec(2, 1m) },
            new Dictionary<long, List<JcOddsHistoryPoint>> { [2] = odds },
            StrongAway());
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