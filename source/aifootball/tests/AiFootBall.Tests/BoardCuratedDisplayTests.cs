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
    public void FilterMilk_AllowsMixedPlays_AndExcludesBfFromCurated()
    {
        var source = new[]
        {
            Jq(prob: 30, baselineEv: 0.8m),
            Jq(prob: 20, baselineEv: 0.75m),
            new MilkCuratedInput(JcPlayTypes.Bf, "\u82f1\u8d85", false, 10, null, null, 50, true, false, true, 0.9m, 5m),
            new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 8, null, null, 40, true, false, true, 0.88m, 3.5m, OptionCode: "1-1"),
        };
        var result = BoardCuratedDisplay.FilterMilk(source);
        Assert.Equal(3, result.Shown.Count);
        Assert.DoesNotContain(result.Shown, x => x.PlayType == JcPlayTypes.Bf);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bf-excluded-curated");
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Bq);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "play-type");
    }

    [Fact]
    public void FilterMilk_AllQualifiedShown_NoCap()
    {
        var source = Enumerable.Range(0, 7).Select(i => Jq(prob: 10m + i, baselineEv: 0.7m + i * 0.02m)).ToList();
        var result = BoardCuratedDisplay.FilterMilk(source);
        Assert.Equal(7, result.Shown.Count);
        Assert.Equal(new[] { 16m, 15m, 14m, 13m, 12m, 11m, 10m }, result.Shown.Select(s => s.ModelProbability).ToArray());
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "cap");
    }

    [Fact]
    public void FilterMilk_SixQualified_AllReturned_NoCapExclusion()
    {
        var source = Enumerable.Range(0, 6)
            .Select(i => Jq(prob: 20m + i, baselineEv: 0.8m + i * 0.01m) with { MatchId = 1000L + i })
            .ToList();
        var result = BoardCuratedDisplay.FilterMilk(source);
        Assert.Equal(6, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "cap");
    }

    [Fact]
    public void FilterBd_SixQualified_AllReturned_NoCapExclusion()
    {
        var picks = Enumerable.Range(0, 6)
            .Select(i => BdPick(i % 2 == 0 ? -1m : 0m, "\u82f1\u8d85", model: 50m, market: 48m, prob: 56m + i, no: $"m{i}"))
            .ToList();
        for (var i = 0; i < picks.Count; i++) picks[i].MatchId = 2000 + i;

        var result = BoardCuratedDisplay.FilterBdSteady(picks);
        Assert.Equal(6, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "cap");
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
    public void FilterMilk_AllowsOverconfident_PreservingFlag()
    {
        // 2026-12-26 P0-1 / A1：精选层不再硬挡 ModelOverconfident（保留高估标记供前端展示）。
        var result = BoardCuratedDisplay.FilterMilk(new[] { Jq(oc: true, prob: 99), Jq(prob: 10) });
        Assert.Equal(2, result.Shown.Count);
        Assert.Contains(result.Shown, x => x.ModelOverconfident);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "overconfident");
    }

    [Fact]
    public void FilterMilk_ExcludesScorePlay_FromCurated()
    {
        var bf = new MilkCuratedInput(JcPlayTypes.Bf, "\u82f1\u8d85", true, 9m, null, null, 8.5m, true, false, true, 0.78m, 0.765m, MatchId: 901);
        var result = BoardCuratedDisplay.FilterMilk(new[] { bf });
        Assert.Empty(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bf-excluded-curated");
    }

    [Fact]
    public void FilterMilk_BlocksBq10FromCurated()
    {
        var bq10 = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 8.5m, null, null, 14m, true, false, true, 0.85m, 1.19m, OptionCode: "1-0");
        var bq11 = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 5.5m, null, null, 18m, true, false, true, 0.85m, 0.99m, OptionCode: "1-1");
        var result = BoardCuratedDisplay.FilterMilk(new[] { bq10, bq11 });
        Assert.Single(result.Shown);
        Assert.Equal("1-1", result.Shown[0].OptionCode);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bq-blocked-curated");
    }

    [Fact]
    public void FilterMilkPicks_DuplicateInputs_MapsDistinctSourceObjects()
    {
        // 2026-12-26 P2-1：两条字段值完全相同的输入，应映射回各自不同的源对象。
        var p1 = new MilkPick { MatchId = 0, MatchNo = "A", PlayType = JcPlayTypes.Jq, LeagueName = "\u82f1\u8d85", Odds = 4m, ModelProbability = 15m, BaselineEv = 0.85m, Ev = 0.60m };
        var p2 = new MilkPick { MatchId = 0, MatchNo = "B", PlayType = JcPlayTypes.Jq, LeagueName = "\u82f1\u8d85", Odds = 4m, ModelProbability = 15m, BaselineEv = 0.85m, Ev = 0.60m };
        var result = BoardCuratedDisplay.FilterMilkPicks(new[] { p1, p2 });
        Assert.Equal(2, result.Shown.Count);
        Assert.Equal(new[] { "A", "B" }, result.Shown.Select(p => p.MatchNo).ToArray());
    }

    [Theory]
    [InlineData("\u65e5\u804c\u8054")]
    [InlineData("\u97e9K\u8054\u8d5b")]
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
    public void FilterBd_AllowsShallowHandicaps(decimal hcp)
    {
        var pick = BdPick(hcp, "\u82f1\u8d85", 40, 36, 56);
        Assert.Single(BoardCuratedDisplay.FilterBdSteady(new[] { pick }).Shown);
    }

    [Fact]
    public void FilterBd_BlocksPlusOneHandicap()
    {
        var pick = BdPick(1m, "\u82f1\u8d85", 40, 36, 50);
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { pick });
        Assert.Empty(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "handicap");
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
    public void FilterBd_BlocksModelMarketGap15pp_Symmetric()
    {
        var blockedPos = BdPick(-1, "\u82f1\u8d85", model: 50, market: 34, prob: 70, no: "pos16");
        var blockedNeg = BdPick(-1, "\u82f1\u8d85", model: 30, market: 46, prob: 70, no: "neg16");
        var ok = BdPick(-1, "\u82f1\u8d85", model: 40, market: 36, prob: 56, no: "ok");
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { blockedPos, blockedNeg, ok });
        Assert.Single(result.Shown);
        Assert.Equal("ok", result.Shown[0].MatchNo);
        Assert.Equal(2, result.Excluded.Count(e => e.ReasonCode == "model-market"));
    }

    [Fact]
    public void FilterBd_ExcludesNegativeModelMarketGap()
    {
        var negGap8 = BdPick(0, "\u82f1\u8d85", model: 35, market: 43, prob: 75, no: "neg8");
        var gap3 = BdPick(0, "\u6cd5\u7532", model: 41, market: 38, prob: 60, no: "ok3");
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { negGap8, gap3 });
        Assert.Single(result.Shown);
        Assert.Equal("ok3", result.Shown[0].MatchNo);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "model-market-negative");
    }

    [Fact]
    public void FilterMilk_BlocksHighOddsAtOrAbove10()
    {
        var high = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 12.0m, null, null, 15m, true, false, true, 0.85m, 1.8m, MatchId: 1, OptionCode: "1-1");
        var normal = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 5.5m, null, null, 18m, true, false, true, 0.85m, 0.99m, MatchId: 2, OptionCode: "1-1");
        var result = BoardCuratedDisplay.FilterMilk(new[] { high, normal });
        Assert.Single(result.Shown);
        Assert.Equal(5.5m, result.Shown[0].BoardOdds);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "high-odds");
    }

    [Fact]
    public void FilterBd_DeduplicatesSameMatchId()
    {
        var a = BdPick(0, "\u82f1\u8d85", model: 41, market: 38, prob: 60, no: "a");
        a.MatchId = 555;
        var b = BdPick(-1, "\u82f1\u8d85", model: 40, market: 38, prob: 58, no: "b");
        b.MatchId = 555;
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { a, b });
        Assert.Single(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "same-match");
    }

    [Fact]
    public void FilterBd_SortPrefersGapAtLeast5ppOverSmallerGap()
    {
        var gap8 = BdPick(0, "\u82f1\u8d85", model: 43, market: 35, prob: 70, no: "8");
        var gap3 = BdPick(0, "\u6cd5\u7532", model: 41, market: 38, prob: 68, no: "3");
        var result = BoardCuratedDisplay.FilterBdSteady(new[] { gap3, gap8 });
        Assert.Equal(2, result.Shown.Count);
        Assert.Equal(70m, result.Shown[0].HandicapProbability);
        Assert.Equal(68m, result.Shown[1].HandicapProbability);
    }

    [Fact]
    public void FilterBd_StrictTier_OrdersGapAtLeast5ppBeforeSmallerGap_AllShown()
    {
        var gap8High = BdPick(0, "\u6cd5\u7532", model: 72, market: 64, prob: 64, no: "gap8");
        gap8High.MatchId = 88;
        var within1 = BdPick(-1, "\u82f1\u8d85", model: 60, market: 58, prob: 58, no: "w1");
        within1.MatchId = 1;
        var within2 = BdPick(0, "\u6cd5\u7532", model: 59, market: 55, prob: 55, no: "w2");
        within2.MatchId = 2;
        var within3 = BdPick(-1, "\u897f\u7532", model: 54, market: 52, prob: 52, no: "w3");
        within3.MatchId = 3;
        var within4 = BdPick(0, "\u610f\u7532", model: 50, market: 48, prob: 48, no: "w4");
        within4.MatchId = 4;

        var result = BoardCuratedDisplay.FilterBdSteady(new[] { within1, within2, within3, within4, gap8High });
        Assert.Equal(3, result.Shown.Count);
        Assert.Equal(new[] { "gap8", "w1", "w2" }, result.Shown.Select(p => p.MatchNo).ToArray());
        Assert.Equal(2, result.Excluded.Count(e => e.ReasonCode == "below-floor"));
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "cap");
    }

    [Fact]
    public void FilterBd_BlocksLowNetEv65_AndAllowsAtOrAboveThreshold()
    {
        var low = BdPick(0, "\u82f1\u8d85", model: 45, market: 42, prob: 45, no: "low");
        low.HandicapOdds = 1.90m; // 0.45 * 1.90 * 0.65 = 0.55575 < 0.60
        var ok = BdPick(0, "\u82f1\u8d85", model: 56, market: 52, prob: 56, no: "ok");
        ok.HandicapOdds = 2.00m; // 0.56 * 2.00 * 0.65 = 0.728 >= 0.60
        var noOdds = BdPick(0, "\u82f1\u8d85", model: 56, market: 52, prob: 56, no: "noOdds");
        noOdds.HandicapOdds = null;
        noOdds.Odds = null;

        var result = BoardCuratedDisplay.FilterBdSteady(new[] { low, ok, noOdds });
        Assert.Equal(new[] { "ok", "noOdds" }, result.Shown.Select(p => p.MatchNo).ToArray());
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bd-low-net-ev65" && e.Item.MatchNo == "low");
    }

    [Fact]
    public void FilterBd_BoundaryChecks_Gap5_Gap15_NetEv60_HandicapOdds_MatchIdZeroDedup()
    {
        // gap == 5m -> Tier 0
        Assert.Equal(0, BoardCuratedDisplay.BdModelMarketPreferTier(5m));
        Assert.Equal(1, BoardCuratedDisplay.BdModelMarketPreferTier(4.99m));

        // gap == 15m -> hard blocked
        var gap15 = BdPick(0, "\u82f1\u8d85", model: 55, market: 40, prob: 55, no: "g15");
        Assert.Contains(BoardCuratedDisplay.FilterBdSteady(new[] { gap15 }).Excluded, e => e.ReasonCode == "model-market");

        // NetEv65 threshold + HandicapOdds preferred over Odds
        var exactHigh = BdPick(0, "\u82f1\u8d85", model: 55, market: 52, prob: 55, no: "ev_ok");
        exactHigh.HandicapOdds = 1.679m; // 0.55 * 1.679 * 0.65 = 0.6002425 >= 0.60
        exactHigh.Odds = 1.20m;          // HandicapOdds must win over Odds
        Assert.Single(BoardCuratedDisplay.FilterBdSteady(new[] { exactHigh }).Shown);
        Assert.True(BoardCuratedDisplay.BdNetEv65(exactHigh) >= BoardCuratedDisplay.MinBdCuratedNetEv65);

        var justBelow = BdPick(0, "\u82f1\u8d85", model: 55, market: 52, prob: 55, no: "ev_low");
        justBelow.HandicapOdds = 1.678m; // 0.55 * 1.678 * 0.65 = 0.599885 < 0.60
        justBelow.Odds = 3.00m;          // HandicapOdds must win over Odds
        Assert.Contains(BoardCuratedDisplay.FilterBdSteady(new[] { justBelow }).Excluded, e => e.ReasonCode == "bd-low-net-ev65");

        // MatchId == 0 deduplicated by MatchNo + MatchTime
        var t = new DateTime(2027, 1, 2, 22, 50, 0);
        var z1 = BdPick(0, "\u82f1\u8d85", model: 45, market: 40, prob: 60, no: "12");
        z1.MatchId = 0; z1.MatchTime = t;
        var z2 = BdPick(-1, "\u82f1\u8d85", model: 45, market: 40, prob: 58, no: "12");
        z2.MatchId = 0; z2.MatchTime = t;
        var zRes = BoardCuratedDisplay.FilterBdSteady(new[] { z1, z2 });
        Assert.Single(zRes.Shown);
        Assert.Contains(zRes.Excluded, e => e.ReasonCode == "same-match");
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

    [Theory]
    [InlineData("3-0")]
    [InlineData("0-3")]
    [InlineData("3-1")]
    [InlineData("0-1")]
    public void FilterMilk_BlocksExtremeBqReversals(string optionCode)
    {
        var ext = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 30m, null, null, 15m, true, false, true, 0.90m, 4.5m, OptionCode: optionCode);
        var normal = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 5.5m, null, null, 18m, true, false, true, 0.85m, 0.99m, OptionCode: "1-1");
        var result = BoardCuratedDisplay.FilterMilk(new[] { ext, normal });
        Assert.Single(result.Shown);
        Assert.Equal("1-1", result.Shown[0].OptionCode);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bq-extreme-reversal");
    }

    [Fact]
    public void FilterMilk_TieBreaksJqBeforeBq()
    {
        var bq = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 6m, null, null, 20m, true, false, true, 0.85m, 1.2m, OptionCode: "1-1");
        var jq = new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 3.4m, null, null, 20m, true, false, true, 0.85m, 0.68m, OptionCode: "2");
        var result = BoardCuratedDisplay.FilterMilk(new[] { bq, jq });
        Assert.Equal(2, result.Shown.Count);
        Assert.Equal(JcPlayTypes.Jq, result.Shown[0].PlayType);
        Assert.Equal(JcPlayTypes.Bq, result.Shown[1].PlayType);
    }

    [Fact]
    public void FilterBd_ExcludesBelow55ModelProbability_KeepsExistingGates()
    {
        var below = BdPick(0, "\u82f1\u8d85", model: 54.9m, market: 50m, prob: 54.9m, no: "below");
        below.MatchId = 11;
        var atFloor = BdPick(-1, "\u82f1\u8d85", model: 55m, market: 50m, prob: 55m, no: "floor");
        atFloor.MatchId = 12;
        var missing = BdPick(0, "\u82f1\u8d85", model: 60m, market: 55m, prob: 60m, no: "missing");
        missing.MatchId = 13;
        missing.HandicapProbability = null;
        missing.HandicapModelProb = null;
        var plusOneHigh = BdPick(1m, "\u82f1\u8d85", model: 70m, market: 64m, prob: 70m, no: "plus1");
        plusOneHigh.MatchId = 14;
        var lowNetEv = BdPick(0, "\u82f1\u8d85", model: 56m, market: 52m, prob: 56m, no: "ev");
        lowNetEv.MatchId = 15;
        lowNetEv.HandicapOdds = 1.60m; // 0.56 * 1.60 * 0.65 = 0.5824 < 0.60

        var result = BoardCuratedDisplay.FilterBdSteady(new[] { below, atFloor, missing, plusOneHigh, lowNetEv });
        Assert.Single(result.Shown);
        Assert.Equal("floor", result.Shown[0].MatchNo);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "below-floor" && e.Item.MatchNo == "below");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "below-floor" && e.Item.MatchNo == "missing");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "handicap" && e.Item.MatchNo == "plus1");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bd-low-net-ev65" && e.Item.MatchNo == "ev");
        Assert.Equal(55m, BoardCuratedDisplay.MinBdCuratedModelPct);
    }

    [Fact]
    public void FilterMilk_KeepsSpf55Floor_AndLeavesScoreHalfFullGoalsFloors()
    {
        Assert.Equal(55m, BoardCuratedDisplay.CuratedProbabilityFloor(JcPlayTypes.Spf));
        Assert.Equal(22.0m, BoardCuratedDisplay.CuratedProbabilityFloor(JcPlayTypes.Nspf));
        Assert.Equal(5.0m, BoardCuratedDisplay.CuratedProbabilityFloor(JcPlayTypes.Bf));
        Assert.Equal(12.0m, BoardCuratedDisplay.CuratedProbabilityFloor(JcPlayTypes.Bq));
        Assert.Equal(10.0m, BoardCuratedDisplay.CuratedProbabilityFloor(JcPlayTypes.Jq));

        var spfBelow = new MilkCuratedInput(JcPlayTypes.Spf, "\u82f1\u8d85", false, 1.80m, null, null, 54.9m, true, false, true, 0.90m, 0.99m, MatchId: 21, OptionCode: "3");
        var spfFloor = new MilkCuratedInput(JcPlayTypes.Spf, "\u82f1\u8d85", false, 1.70m, null, null, 55m, true, false, true, 0.90m, 0.935m, MatchId: 22, OptionCode: "3");
        var jq = new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 3.40m, null, null, 10m, true, false, true, 0.85m, 0.34m, MatchId: 23, OptionCode: "2");
        var bq = new MilkCuratedInput(JcPlayTypes.Bq, "\u82f1\u8d85", false, 5.50m, null, null, 12m, true, false, true, 0.85m, 0.66m, MatchId: 24, OptionCode: "1-1");
        var bf = new MilkCuratedInput(JcPlayTypes.Bf, "\u82f1\u8d85", false, 8.00m, null, null, 8.5m, true, false, true, 0.85m, 0.68m, MatchId: 25, OptionCode: "1:0");
        var nspf = new MilkCuratedInput(JcPlayTypes.Nspf, "\u82f1\u8d85", false, 3.20m, null, null, 22m, true, false, true, 0.85m, 0.704m, MatchId: 26, OptionCode: "3");

        var result = BoardCuratedDisplay.FilterMilk(new[] { spfBelow, spfFloor, jq, bq, bf, nspf });
        Assert.Contains(result.Shown, x => x.MatchId == 22 && x.PlayType == JcPlayTypes.Spf);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Jq && x.ModelProbability == 10m);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Bq && x.ModelProbability == 12m);
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Nspf && x.ModelProbability == 22m);
        Assert.DoesNotContain(result.Shown, x => x.PlayType == JcPlayTypes.Bf);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "below-floor" && e.Item.MatchId == 21);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "bf-excluded-curated");
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "below-floor" && e.Item.PlayType is JcPlayTypes.Jq or JcPlayTypes.Bq or JcPlayTypes.Bf);
    }

    [Fact]
    public void SuggestJqAdjacent_CoversBoundariesAndBias()
    {
        Assert.Null(MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Bf, "1:0"));
        Assert.Null(MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "7"));
        Assert.Equal("1", MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "0")!.Value.BackupCode);
        Assert.Equal("3", MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "2")!.Value.BackupCode);
        Assert.Equal("1", MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "2", probMinus1: 23m, probPlus1: 19m)!.Value.BackupCode);
        Assert.Equal("5", MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "6")!.Value.BackupCode);
        Assert.Equal("7", MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "6", probMinus1: 5m, probPlus1: 9m)!.Value.BackupCode);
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