using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 2026-12-26 算法与推荐逻辑缺陷审查回归单测（对应桌面《aifoot代码缺陷清单.md》）。
/// </summary>
public sealed class AlgoAuditFixes20261226Tests
{
    [Fact]
    public void P0_2_NspfProbabilityFloor_IsNonZero_AndDrawOddsLowered()
    {
        Assert.Equal(10.0m, MilkPickEngine.ProbabilityFloor(JcPlayTypes.Nspf));
        Assert.Equal(2.80m, MilkPickEngine.MinNspfDrawOdds);
    }

    [Fact]
    public void P0_3_HitProbabilityService_Stamp_DoesNotCollapseStrongFavoriteToBucketMean()
    {
        var buckets = new Dictionary<(char Side, string Band), (int Hits, int Total)>
        {
            [('3', "14to2")] = (500, 1000)
        };
        var snap = new HitProbabilityService.Snapshot(HitProbabilityModel.DevigOnly, buckets, loaded: true);
        var rec = new MatchRecommendation { Board = Boards.Jc, MatchNo = "001", RecResult = '3', SignalLevel = 2, Confidence = 65m };

        HitProbabilityService.Stamp(rec, snap, home: 1.42m, draw: 4.50m, away: 7.50m, ahOpen: null, ahClose: null);

        Assert.True(rec.HitProbability >= 60m, $"1.42 热门单场概率不应被 total=1000 的 50% 桶均值拉塌，实际 {rec.HitProbability}%");
    }

    [Fact]
    public void P0_4_PureModelPct_DoesNotDoubleUnblendHalfDrawRefined()
    {
        var refined = new MilkPick
        {
            PlayType = JcPlayTypes.Bq,
            OptionCode = "3-1",
            Odds = 32m,
            ModelProbability = 2.00m,
            ModelPctPure = 2.00m,
            HalfDrawRefined = true
        };
        var over = MilkPickEngine.StandardOverRound(JcPlayTypes.Bq);
        Assert.Equal(2.00m, MilkPickEngine.PureModelPct(refined, over));
    }

    [Fact]
    public void P0_5_SpfAndNspf_ParticipateInDirectionChecks()
    {
        var spfHome = new MilkPick { PlayType = JcPlayTypes.Spf, OptionCode = "3" };
        var nspfHome = new MilkPick { PlayType = JcPlayTypes.Nspf, OptionCode = "3" };
        var bqAway = new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "0-0" };

        Assert.False(MilkPickEngine.Compatible(spfHome, bqAway));
        Assert.False(MilkPickEngine.Compatible(nspfHome, bqAway));
        Assert.Equal('3', TurnGuard.PickDirection(JcPlayTypes.Spf, "3"));
        Assert.Equal('0', TurnGuard.PickDirection(JcPlayTypes.Nspf, "0"));
        Assert.Null(TurnGuard.PickDirection(JcPlayTypes.Nspf, "1"));
    }

    [Fact]
    public void P1_2_ScorelineModel_EmptyRhoAligned_AndLambdasClampedAfterScaling()
    {
        Assert.Equal(ScorelineModel.DefaultRho, ScorelineModel.Empty.Rho);

        var samples = new List<ScoreSample>();
        for (var i = 0; i < 20; i++)
        {
            samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "强队", AwayTeam = "弱" + i, HomeScore = 6, AwayScore = 0 });
            samples.Add(new ScoreSample { LeagueName = "英超", HomeTeam = "弱队", AwayTeam = "强" + i, HomeScore = 0, AwayScore = 6 });
        }
        var model = ScorelineModel.Fit(samples);
        var eg = model.ExpectedGoals("英超", "强队", "弱队", 7.5m);
        Assert.NotNull(eg);
        Assert.True(eg!.Value.Home <= 4.5 + 1e-9, $"Home lambda 不应突破 4.5，实际 {eg.Value.Home}");
        Assert.True(eg.Value.Away <= 4.5 + 1e-9, $"Away lambda 不应突破 4.5，实际 {eg.Value.Away}");
    }

    [Fact]
    public void P1_4_BdCapPerLeague_NormalizesLeagueAliases()
    {
        var ordered = new[]
        {
            new BdSpfPick { MatchId = 1, MatchNo = "1", LeagueName = "巴甲", HandicapProbability = 50m },
            new BdSpfPick { MatchId = 2, MatchNo = "2", LeagueName = "巴西甲", HandicapProbability = 49m },
            new BdSpfPick { MatchId = 3, MatchNo = "3", LeagueName = "巴甲", HandicapProbability = 48m },
            new BdSpfPick { MatchId = 4, MatchNo = "4", LeagueName = "巴西甲", HandicapProbability = 47m },
            new BdSpfPick { MatchId = 5, MatchNo = "5", LeagueName = "英超", HandicapProbability = 46m }
        };
        var kept = BdSpfPickService.CapPerLeague(ordered, 10, 3);
        Assert.Equal(4, kept.Count);
        Assert.Equal(new long[] { 1, 2, 3, 5 }, kept.Select(p => p.MatchId).ToArray());
    }

    [Fact]
    public void P1_5_SteadyPickEngine_UsesLatestCompleteCapturedAtBatch()
    {
        var rec = new MatchRecommendation
        {
            Board = Boards.Jc,
            MatchId = 10,
            MatchNo = "周日001",
            LeagueName = "英超",
            HomeTeam = "主",
            AwayTeam = "客",
            MatchTime = new DateTime(2026, 12, 27, 20, 0, 0)
        };
        var t1 = new DateTime(2026, 12, 26, 10, 0, 0);
        var t2 = new DateTime(2026, 12, 26, 18, 0, 0);
        var t3 = new DateTime(2026, 12, 26, 19, 0, 0); // 不完整批次，应跳过
        var points = new List<JcOddsHistoryPoint>
        {
            // 故意最新在前、最旧在后；且 t3 缺平/客，必须选 t2 而非混拼或取 t1
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "3", Odds = 1.70m, CapturedAt = t3 },
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "3", Odds = 1.35m, CapturedAt = t2 },
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "1", Odds = 4.50m, CapturedAt = t2 },
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "0", Odds = 7.50m, CapturedAt = t2 },
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "3", Odds = 1.55m, CapturedAt = t1 },
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "1", Odds = 3.90m, CapturedAt = t1 },
            new() { MatchId = 10, PlayType = JcPlayTypes.Spf, OptionCode = "0", Odds = 5.80m, CapturedAt = t1 },
        };

        var built = SteadyPickEngine.Build(new[] { rec }, new Dictionary<long, List<JcOddsHistoryPoint>> { [10] = points });
        var pick = Assert.Single(built.Picks);
        Assert.Equal(1.35m, pick.Odds);
    }

    [Fact]
    public void P2_3_SanitizeHandicapOdds_DropsOver25AndNonPositive()
    {
        Assert.Null(RecommendationSelection.SanitizeHandicapOdds(36.47m));
        Assert.Null(RecommendationSelection.SanitizeHandicapOdds(1.0m));
        Assert.Equal(25m, RecommendationSelection.SanitizeHandicapOdds(25m));
        Assert.Equal(2.75m, RecommendationSelection.SanitizeHandicapOdds(2.75m));
    }

    [Fact]
    public void P2_5_BetCountOf_SingleParlayKOfN()
    {
        Assert.Equal(4, RecommendationSelection.JcCoverTicket.BetCountOf("3串1", 4));
        Assert.Equal(1, RecommendationSelection.JcCoverTicket.BetCountOf("4串1", 4));
        Assert.Equal(0, RecommendationSelection.JcCoverTicket.BetCountOf("5串1", 4));
    }

    [Fact]
    public void P2_6_PriceDivergence_DoesNotRoundBeforeThreshold()
    {
        // (2.00 - 1.8008) / 2.00 = 9.96%，旧实现四舍五入成 10.0% 会误触发 AwayFakeHot。
        var r = PriceDivergence.Judge(new PriceDivergence.PriceSpan(
            4.00m, 4.00m, 2.00m, 1.8008m, 4.00m, 4.00m, 3.00m, 3.00m));
        Assert.NotNull(r);
        Assert.False(r!.AwayFakeHot);
    }

    [Fact]
    public void P2_7_Compatible_ChecksHalfDrawVsGoals_AndAlternativeOtherWord()
    {
        var bq31 = new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "3-1" };
        var bq01 = new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "0-1" };
        var jq0 = new MilkPick { PlayType = JcPlayTypes.Jq, OptionCode = "0" };
        var jq3 = new MilkPick { PlayType = JcPlayTypes.Jq, OptionCode = "3" };
        var jq2 = new MilkPick { PlayType = JcPlayTypes.Jq, OptionCode = "2" };
        var bfOtherAlt = new MilkPick { PlayType = JcPlayTypes.Bf, OptionCode = "胜其他" };

        Assert.False(MilkPickEngine.Compatible(bq31, jq0));
        Assert.False(MilkPickEngine.Compatible(bq01, jq0));
        Assert.False(MilkPickEngine.Compatible(bq31, jq3));
        Assert.False(MilkPickEngine.Compatible(bq01, jq3));
        Assert.True(MilkPickEngine.Compatible(bq31, jq2));
        Assert.False(MilkPickEngine.Compatible(bfOtherAlt, jq2));
    }
}
