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
        var nspfHomeM1 = new MilkPick { PlayType = JcPlayTypes.Nspf, OptionCode = "3", DivergenceNote = "k=-1;k-source=captured-at" };
        var nspfAwayM2 = new MilkPick { PlayType = JcPlayTypes.Nspf, OptionCode = "0", DivergenceNote = "k=-2;k-source=captured-at" };
        var nspfHomeP1 = new MilkPick { PlayType = JcPlayTypes.Nspf, OptionCode = "3", DivergenceNote = "k=+1;k-source=captured-at" };
        var bf10 = new MilkPick { PlayType = JcPlayTypes.Bf, OptionCode = "1:0" };
        var bf00 = new MilkPick { PlayType = JcPlayTypes.Bf, OptionCode = "0:0" };
        var bqAway = new MilkPick { PlayType = JcPlayTypes.Bq, OptionCode = "0-0" };

        Assert.False(MilkPickEngine.Compatible(spfHome, bqAway));
        Assert.False(MilkPickEngine.Compatible(nspfHomeM1, bqAway));
        // P1-C：k=-2 让负(1:0仍命中) 与 1:0 兼容；k=+1 让胜(0:0仍命中) 与 0:0 兼容。
        Assert.True(MilkPickEngine.Compatible(bf10, nspfAwayM2));
        Assert.True(MilkPickEngine.Compatible(bf00, nspfHomeP1));

        Assert.Equal('3', TurnGuard.PickDirection(JcPlayTypes.Spf, "3"));
        Assert.Equal('3', TurnGuard.PickDirection(JcPlayTypes.Nspf, "3", -1m));
        Assert.Equal('0', TurnGuard.PickDirection(JcPlayTypes.Nspf, "0", 0m));
        Assert.Null(TurnGuard.PickDirection(JcPlayTypes.Nspf, "0", -2m));
        Assert.Null(TurnGuard.PickDirection(JcPlayTypes.Nspf, "3", 1m));
        Assert.Null(TurnGuard.PickDirection(JcPlayTypes.Nspf, "0"));
        Assert.Null(TurnGuard.PickDirection(JcPlayTypes.Nspf, "1", -1m));
        // P2-E：TurnGuard 兼容简体「其他」。
        Assert.Equal('3', TurnGuard.PickDirection(JcPlayTypes.Bf, "胜其他"));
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

    [Fact]
    public void P1_A_StampWithAllowSideChangeFalse_DoesNotFlipGuardSideBack()
    {
        var rows = new List<HitTrainingRow>();
        var start = new DateTime(2026, 1, 1);
        for (var i = 0; i < 400; i++)
        {
            var drop = i % 2 == 0;
            var delta = drop ? -0.35m : 0.35m;
            rows.Add(new HitTrainingRow
            {
                MatchId = i + 1,
                MatchTime = start.AddHours(i),
                Result = drop ? "3" : "0",
                HomeOdds = 2.40m,
                HomeOddsOpen = 2.40m - delta,
                DrawOdds = 3.30m,
                AwayOdds = 2.90m,
                AhOpen = 0m,
                AhClose = 0m,
                RatioHome = 45,
                RatioAway = 30
            });
        }
        var model = HitProbabilityModel.Fit(rows);
        Assert.True(model.UsesLogistic);

        var snap = new HitProbabilityService.Snapshot(model, new(), true);
        var rec = new MatchRecommendation
        {
            RecResult = '0', SignalLevel = 2, Confidence = 65m,
            HomeOddsDelta = -0.35m, RatioHome = 40m, RatioAway = 30m,
            SignalDesc = "守卫已定方向"
        };

        // allowSideChange: false 时即使模型强看主胜，也不得再把方向翻回 '3' 或追加「模型改看」
        var changed = HitProbabilityService.Stamp(
            rec, snap, home: 2.40m, draw: 3.30m, away: 2.90m, ahOpen: 0m, ahClose: 0m,
            allowSideChange: false);

        Assert.False(changed);
        Assert.Equal('0', rec.RecResult);
        Assert.Equal(2.90m, rec.PickOdds);
        Assert.DoesNotContain("模型改看", rec.SignalDesc);
    }

    [Fact]
    public void P1_B_BdBuildDrawPick_Reversed_UsesDrawOddsAndClearsMismatchedProbs()
    {
        var rec = new MatchRecommendation
        {
            MatchId = 1001, MatchNo = "1", LeagueName = "英冠",
            HomeTeam = "主", AwayTeam = "客",
            Handicap = -1m, RecHandicap = '3',
            HandicapOdds = 1.70m, HandicapProbability = 55m,
            HandicapModelProbability = 56m, HandicapMarketProbability = 54m,
            HandicapDrawProbability = 26m, HandicapDrawOdds = null,
            RatioHome = 72m, PnlIdxAway = -70m
        };

        var pick = BdSpfPickService.BuildDrawPick(rec, 26m, rec.HandicapDrawOdds, reversed: true);
        Assert.Equal("reverse", pick.Kind);
        Assert.Equal('1', pick.HandicapSide);
        Assert.Null(pick.Odds);
        Assert.Null(pick.HandicapOdds);
        // 2026-12-28：不再混用原方向 56/54；改为让平自身模型概率 26m 与让平市场概率（此处未设故为 null）。
        Assert.Equal(26m, pick.HandicapModelProb);
        Assert.Null(pick.HandicapMarketProb);
        Assert.Equal(26m, pick.HandicapProbability);
        Assert.Equal(26, pick.Confidence);

        // 有让平市场去水概率时，应准确填入而不是盲空。
        rec.HandicapDrawMarketProbability = 22.4m;
        var pickWithMkt = BdSpfPickService.BuildDrawPick(rec, 26m, 4.10m, reversed: false);
        Assert.Equal(26m, pickWithMkt.HandicapModelProb);
        Assert.Equal(22.4m, pickWithMkt.HandicapMarketProb);
    }

    [Fact]
    public void P1_D_EstimateLeagueStrength_DoesNotSquareMultiplier()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 100; i++)
        {
            samples.Add(new ScoreSample { LeagueName = "强联赛", HomeTeam = "S1", AwayTeam = "S2", HomeScore = 1, AwayScore = 1 });
            samples.Add(new ScoreSample { LeagueName = "弱联赛", HomeTeam = "W1", AwayTeam = "W2", HomeScore = 1, AwayScore = 1 });
        }
        for (var i = 0; i < 40; i++)
        {
            // 跨联赛恒定净胜：主强 2:0 弱（ln(2.5/0.5)≈1.609），主弱 0:2 强（ln(0.5/2.5)≈-1.609）
            samples.Add(new ScoreSample { LeagueName = "欧冠", HomeTeam = "S1", AwayTeam = "W1", HomeScore = 2, AwayScore = 0 });
            samples.Add(new ScoreSample { LeagueName = "欧冠", HomeTeam = "W1", AwayTeam = "S1", HomeScore = 0, AwayScore = 2 });
        }

        var strength = ScorelineModel.EstimateLeagueStrength(samples, minGames: 20);
        var ratio = strength["强联赛"] / strength["弱联赛"];
        // Fit 里攻乘 r、防除 r ⇒ 中立比分比为 ratio^2；
        // ln(2.5/0.5)≈1.609，若除 2 则理论单侧比 sqrt(5)≈2.236（受 200 轮 GD 略低）；若漏除 2 则飙到钳位上限 4.0（平方后 16 倍）。
        Assert.True(ratio > 1.8 && ratio < 2.5, $"单侧强度比应接近 sqrt(5)≈2.24，不应被平方放大到 4.0，实际 {ratio:F3}");
    }

    [Fact]
    public void P2_F_ApplyBdHandicap_SanitizesOddsBeforeDevig()
    {
        var rec = new MatchRecommendation
        {
            RecResult = '3', Handicap = -1m,
            HomeTeam = "主", AwayTeam = "客"
        };
        RecommendationSelection.ApplyBdHandicap(
            rec, spfHome: 1.80m, spfDraw: 3.50m, spfAway: 4.20m, totalLine: 2.5m,
            spWin: 3.20m, spDraw: 36.47m, spLoss: 2.10m);

        Assert.Null(rec.HandicapDrawOdds);
        Assert.Null(rec.HandicapMarketProbability);
    }

    [Fact]
    public void P2_B_FilterMilk_HigherModelEvBq_IsNotStarvedByLowerBaselineEvJq()
    {
        var jqLow = new MilkCuratedInput(
            JcPlayTypes.Jq, "英超", ModelOverconfident: false, BoardOdds: 2.0m,
            FirstSnapshotOdds: 2.0m, LatestSnapshotOdds: 2.0m, ModelProbability: 25m,
            JcSpfBooked: true, Voided: false, MarketPriced: true,
            BaselineEv: 0.65m, ModelEv: 0.65m, MatchId: 1);
        var bqHigh = new MilkCuratedInput(
            JcPlayTypes.Bq, "英超", ModelOverconfident: true, BoardOdds: 5.5m,
            FirstSnapshotOdds: 5.5m, LatestSnapshotOdds: 5.5m, ModelProbability: 15m,
            JcSpfBooked: true, Voided: false, MarketPriced: true,
            BaselineEv: null, ModelEv: 0.85m, MatchId: 2, OptionCode: "1-1");

        var res = BoardCuratedDisplay.FilterMilk(new[] { jqLow, bqHigh });
        Assert.Equal(2, res.Shown.Count);
        Assert.Equal(JcPlayTypes.Bq, res.Shown[0].PlayType);
        Assert.Equal(JcPlayTypes.Jq, res.Shown[1].PlayType);
    }

    [Fact]
    public void Batch1_BoardCurated_BdTierPrefersPositiveEdge_AndDriftIgnoresFavorableDrop()
    {
        Assert.Equal(0, BoardCuratedDisplay.BdModelMarketPreferTier(8.0m));
        Assert.Equal(1, BoardCuratedDisplay.BdModelMarketPreferTier(2.0m));
        Assert.Equal(2, BoardCuratedDisplay.BdModelMarketPreferTier(null));
        Assert.Equal(3, BoardCuratedDisplay.BdModelMarketPreferTier(-2.0m));

        var drop = new MilkCuratedInput(
            JcPlayTypes.Jq, "英超", false, 3.3m, 4.65m, 3.3m, 23m, true, false, true, 0.74m, 0.76m, 1);
        var rise = new MilkCuratedInput(
            JcPlayTypes.Jq, "英超", false, 4.5m, 4.0m, 4.5m, 23m, true, false, true, 0.74m, 0.76m, 2);
        Assert.False(BoardCuratedDisplay.IsOddsDriftFirstVsLatest(drop));
        Assert.True(BoardCuratedDisplay.IsOddsDriftFirstVsLatest(rise));
    }

    [Fact]
    public void Batch1_TotalLineMath_UsesUnscaledExpectedGoals()
    {
        var samples = new List<ScoreSample>();
        for (var i = 0; i < 30; i++)
            samples.Add(new ScoreSample { LeagueName = "德甲", HomeTeam = "强攻A", AwayTeam = "弱守B", HomeScore = 3, AwayScore = 1 });
        var model = ScorelineModel.Fit(samples);
        var raw = model.ExpectedGoalsRaw("德甲", "强攻A", "弱守B");
        var scaled = model.ExpectedGoals("德甲", "强攻A", "弱守B", 2.0m);
        Assert.NotNull(raw);
        Assert.NotNull(scaled);
        Assert.True(raw!.Value.Home + raw.Value.Away > scaled!.Value.Home + scaled.Value.Away + 0.5);
    }
}
