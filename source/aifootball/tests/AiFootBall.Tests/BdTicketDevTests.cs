using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;
using AiFootBall.Sources;
using Xunit;
using TicketRecord = AiFootBall.Core.Models.TicketRecord;
using TicketLegRecord = AiFootBall.Core.Models.TicketLegRecord;

namespace AiFootBall.Tests;

/// <summary>北单出票开发单元测试：不连生产库。</summary>
[Collection("BdAcceptanceEvidence")]
public class BdTicketDevTests
{
    public BdTicketDevTests()
    {
        BdTicketSwitch.Disable();
        BdTicketAcceptance.ReplaceEvidence(BdTicketValidationEvidence.FailDefault);
    }

    private static BdSpfPick Steady(string no, char side, decimal hcp, decimal odds, string league = "A")
        => new()
        {
            MatchId = long.Parse(no),
            MatchNo = no,
            LeagueName = league,
            HomeTeam = "H" + no,
            AwayTeam = "A" + no,
            Handicap = hcp,
            HandicapSide = side,
            HandicapSideName = side == '3' ? "让胜" : side == '1' ? "让平" : "让负",
            HandicapOdds = odds,
            HandicapProbability = 40m,
            Kind = "steady"
        };

    private static BdSpfPick[] SteadyLegs(int count, int startNo = 1)
        => Enumerable.Range(startNo, count)
            .Select(i => Steady(i.ToString(), '3', -1m, 2.0m + (i % 5) * 0.01m, "L" + ((i - 1) / 3)))
            .ToArray();

    private static BdTicketSettlement.LegOutcome Hit(decimal sp)
        => new() { HomeScore = 3, AwayScore = 0, ResultSp = sp };

    private static BdTicketSettlement.LegOutcome Miss()
        => new() { HomeScore = 0, AwayScore = 1, ResultSp = null };

    [Fact]
    public void Ticket_Board_Is_Bd_Not_Jc()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(13), DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(Boards.Bd, draft!.Board);
        Assert.NotEqual(Boards.Jc, draft.Board);
        Assert.Equal("13串1", draft.PassType);
    }

    [Fact]
    public void Reverse_Never_Enters_Ticket()
    {
        var reverse = Steady("99", '0', -1m, 3.0m);
        reverse.Kind = "reverse";
        var input = SteadyLegs(13).Concat(new[] { reverse }).ToArray();
        var draft = BdTicketBuilder.BuildFromSteady(input, DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(13, draft!.LegCount);
        Assert.DoesNotContain(draft.Legs, l => l.MatchNo == "99");
    }

    [Fact]
    public void Exactly_15_Legs_Combo_121_Bets_242()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(15), DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal("15串1#14串1#13串1", draft!.PassType);
        Assert.Equal(15, draft.LegCount);
        Assert.Equal(121, draft.BetCount);
        Assert.Equal(1, draft.Multiple);
        Assert.Equal(242m, draft.BetAmount);
        Assert.Equal(121, BdTicketRules.BetCount("15串1#14串1#13串1", 15));
        Assert.Equal(1 + 15 + 105, BdTicketRules.Comb(15, 15) + BdTicketRules.Comb(15, 14) + BdTicketRules.Comb(15, 13));
        Assert.Equal("15-14-13-combo", BdTicketRules.PassMode);
    }

    [Fact]
    public void More_Than_15_Takes_First_15_Still_121()
    {
        var legs = SteadyLegs(20);
        var draft = BdTicketBuilder.BuildFromSteady(legs, DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(15, draft!.LegCount);
        Assert.Equal("15串1#14串1#13串1", draft.PassType);
        Assert.Equal(121, draft.BetCount);
        Assert.Equal(242m, draft.BetAmount);
        Assert.Equal(Enumerable.Range(1, 15).Select(i => i.ToString()).ToArray(),
            draft.Legs.Select(l => l.MatchNo).ToArray());
        Assert.DoesNotContain(draft.Legs, l => l.MatchNo == "16");
    }

    [Fact]
    public void Fourteen_Legs_Only_14Chuan1_1_Bet_2()
    {
        // 2026-12-15：14 场只出 14串1，不再附带 13串1（旧 15 注 30 元作废）
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(14), DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal("14串1", draft!.PassType);
        Assert.NotEqual("14串1#13串1", draft.PassType);
        Assert.Equal(14, draft.LegCount);
        Assert.Equal(1, draft.BetCount);
        Assert.Equal(2m, draft.BetAmount);
    }

    [Fact]
    public void Thirteen_Legs_Single_Tier_1_Bet_2()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(13), DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal("13串1", draft!.PassType);
        Assert.Equal(13, draft.LegCount);
        Assert.Equal(1, draft.BetCount);
        Assert.Equal(2m, draft.BetAmount);
    }

    [Theory]
    [InlineData(1, "1串1")]
    [InlineData(6, "6串1")]
    [InlineData(12, "12串1")]
    public void Under_15_Yields_Single_NChuan1(int count, string pass)
    {
        // 推断：1 场按 1串1（未发现北单禁止单关证据）
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(count), DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(pass, draft!.PassType);
        Assert.Equal(count, draft.LegCount);
        Assert.Equal(1, draft.BetCount);
        Assert.Equal(2m, draft.BetAmount);
        Assert.Equal(pass, BdTicketRules.PassTypeForLegCount(count));
        Assert.Equal(1, BdTicketRules.BetCount(pass, count));
    }

    [Fact]
    public void Zero_Legs_Yields_No_Ticket()
    {
        Assert.Null(BdTicketBuilder.BuildFromSteady(SteadyLegs(0), DateTime.Today));
        Assert.Equal("", BdTicketRules.PassTypeForLegCount(0));
        Assert.Equal(0, BdTicketRules.BetCount("1串1", 0));
    }

    [Theory]
    [InlineData(3, 1, -1, '3')]
    [InlineData(1, 1, -1, '0')]
    [InlineData(2, 1, -1, '1')]
    [InlineData(1, 2, 1, '1')]
    [InlineData(0, 0, 0, '1')]
    [InlineData(0, 1, 0, '0')]
    [InlineData(1, 0, 0, '3')]
    public void Handicap_Settle_Sides(int home, int away, int hcp, char side)
        => Assert.Equal(side, BdSpfSettlement.Result(home, away, hcp));

    [Fact]
    public void Missing_Score_Or_Sp_Keeps_Pending()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(13), DateTime.Today)!;
        var outcomes = Enumerable.Range(0, 13).Select(_ => Hit(2.0m)).ToArray();
        outcomes[0] = new BdTicketSettlement.LegOutcome { HomeScore = null, AwayScore = null, ResultSp = 2.0m };
        Assert.Equal(BdTicketSettlement.StatusPending, BdTicketSettlement.Settle(draft, outcomes).Status);

        outcomes = Enumerable.Range(0, 13).Select(_ => Hit(2.0m)).ToArray();
        outcomes[0] = new BdTicketSettlement.LegOutcome { HomeScore = 3, AwayScore = 0, ResultSp = null };
        var noSp = BdTicketSettlement.Settle(draft, outcomes);
        Assert.Equal(BdTicketSettlement.StatusPending, noSp.Status);
        Assert.Equal("missing-result-sp", noSp.Reason);
    }

    private static decimal MemAfterTax(decimal preTax) =>
        preTax > 10000m
            ? Math.Round(preTax * 0.8m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(preTax, 2, MidpointRounding.AwayFromZero);

    [Fact]
    public void Settle_15_All_Hit_Has_Prize()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(15), DateTime.Today)!;
        Assert.Equal(121, draft.BetCount);
        var r = BdTicketSettlement.Settle(draft, Enumerable.Range(0, 15).Select(_ => Hit(2.0m)).ToArray());
        Assert.Equal(BdTicketSettlement.StatusWon, r.Status);
        Assert.True(r.PrizeAmount > 0);
        // 15串1: 65536→52428.80；14串1×15: 26214.40；13串1×105: 13107.20 → 合计 1821900.80
        Assert.Equal(1821900.80m, r.PrizeAmount);
    }

    [Fact]
    public void Settle_15_Miss_One_Still_Can_Win_Combo()
    {
        // 15 场中 14 中：14串1/13串1 组合仍可能中奖，不能整票 LOST（BetCount>1）
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(15), DateTime.Today)!;
        Assert.True(draft.BetCount > 1);
        var outcomes = Enumerable.Range(0, 15).Select(_ => Hit(2.0m)).ToArray();
        outcomes[14] = Miss();
        var r = BdTicketSettlement.Settle(draft, outcomes);
        Assert.Equal(BdTicketSettlement.StatusWon, r.Status);
        Assert.True(r.PrizeAmount > 0);
        Assert.Equal(14, r.HitLegCount);
        // 14串1×1 + 13串1×C(14,13)=14 → 26214.40 + 14×13107.20 = 209715.20
        Assert.Equal(209715.20m, r.PrizeAmount);
    }

    [Fact]
    public void Settle_15_Hit_Fewer_Than_13_Is_Lost()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(15), DateTime.Today)!;
        var outcomes = Enumerable.Range(0, 15).Select(_ => Hit(2.0m)).ToArray();
        for (var i = 12; i < 15; i++)
            outcomes[i] = Miss(); // 仅 12 中 < 13
        var r = BdTicketSettlement.Settle(draft, outcomes);
        Assert.Equal(BdTicketSettlement.StatusLost, r.Status);
        Assert.Equal(0m, r.PrizeAmount);
        Assert.Equal(12, r.HitLegCount);
    }

    [Fact]
    public void Settle_13_Single_Tier_Miss_Is_Lost()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(13), DateTime.Today)!;
        Assert.Equal(1, draft.BetCount);
        var outcomes = Enumerable.Range(0, 13).Select(_ => Hit(2.0m)).ToArray();
        outcomes[0] = Miss();
        var r = BdTicketSettlement.Settle(draft, outcomes);
        Assert.Equal(BdTicketSettlement.StatusLost, r.Status);
        Assert.Equal(0m, r.PrizeAmount);
    }

    [Fact]
    public void Switch_Default_Off_And_Cannot_Enable_When_Samples_Short()
    {
        Assert.False(BdTicketSwitch.Enabled);
        Assert.False(CandidateTickets.Enabled);
        Assert.Equal("", CandidateProtocol.BoundEvidenceId);

        BdTicketAcceptance.ReplaceEvidence(new BdTicketValidationEvidence
        {
            DualProbSettledSamples = 69,
            Legacy55StillHolds = true,
            EdgeBucketsMonotonicOrInconclusive = false,
            PositiveExpectationProven = false,
            CountedTowardJc400 = false,
            Notes = "unit"
        });
        Assert.False(BdTicketAcceptance.Current.Passed);
        Assert.False(BdTicketSwitch.TryEnable(out var reason));
        Assert.Contains("样本不足", reason);
        Assert.False(BdTicketSwitch.Enabled);
        Assert.False(CandidateTickets.Enabled);
        Assert.Equal(69, BdTicketAcceptance.Current.DualProbSettledSamples);
        Assert.Equal(200, BdTicketAcceptance.MinDualProbSettledSamples);
    }

    [Fact]
    public void Switch_Still_Off_Even_If_Evidence_Would_Pass_Until_Armed_And_Passed()
    {
        BdTicketAcceptance.ReplaceEvidence(new BdTicketValidationEvidence
        {
            DualProbSettledSamples = 200,
            Legacy55StillHolds = true,
            EdgeBucketsMonotonicOrInconclusive = true,
            PositiveExpectationProven = false,
            CountedTowardJc400 = false
        });
        Assert.False(BdTicketSwitch.TryEnable(out _));
        Assert.False(BdTicketSwitch.Enabled);
    }

    [Fact]
    public async Task InMemory_Store_Save_Read_Settle_Idempotent()
    {
        var store = new InMemoryBdTicketStore();
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(13), DateTime.Today)!;
        var id1 = await store.UpsertAsync(draft);
        var id2 = await store.UpsertAsync(draft);
        Assert.Equal(id1, id2);
        var got = await store.GetAsync(id1);
        Assert.NotNull(got);
        Assert.Equal(Boards.Bd, got!.Board);
        Assert.Equal("13串1", got.PassType);
        Assert.Equal("PENDING", got.Status);

        var settle = BdTicketSettlement.Settle(got, Enumerable.Range(0, 13).Select(_ => Hit(2.0m)).ToArray());
        await store.ApplySettlementAsync(id1, settle);
        var after = await store.GetAsync(id1);
        Assert.Equal(BdTicketSettlement.StatusWon, after!.Status);
        Assert.True(after.PrizeAmount > 0);
        // 13串1 全中 Hit(2.0)：税前 16384 → 税后 13107.20
        Assert.Equal(13107.20m, after.PrizeAmount);

        draft.BetAmount = 99m;
        var id3 = await store.UpsertAsync(draft);
        Assert.Equal(id1, id3);
        Assert.NotEqual(99m, (await store.GetAsync(id1))!.BetAmount);
    }

    [Fact]
    public void History_Prior_Blend_Can_Flip_Side()
    {
        var odds = (Win: 0.40m, Draw: 0.30m, Loss: 0.30m);
        var hist = new BdHistoryPriorBucket { Handicap = -1m, Win = 100, Draw = 100, Loss = 800 };
        var blended = BdHistoryPriorMath.Blend(odds, hist, 0.5m, minSamples: 100);
        Assert.True(blended.Loss > blended.Win);
        var oddsSide = '3';
        var blendSide = blended.Win >= blended.Draw && blended.Win >= blended.Loss ? '3'
            : blended.Draw >= blended.Loss ? '1' : '0';
        Assert.NotEqual(oddsSide, blendSide);
    }

    [Fact]
    public void Limits_Match_BdSpfPickService_Constants()
    {
        Assert.Equal(15, BdSpfPickServiceLimits.MaxSerialPicks);
        Assert.Equal(3, BdSpfPickServiceLimits.MaxPerLeague);
        Assert.Equal(BdSpfPickService.MaxSerialPicks, BdSpfPickServiceLimits.MaxSerialPicks);
        Assert.Equal(BdSpfPickService.MaxPerLeague, BdSpfPickServiceLimits.MaxPerLeague);
        Assert.Equal(0.25m, BdTicketRules.HistoryPriorWeight);
        Assert.Equal(500, BdTicketRules.HistoryPriorMinSamples);
        Assert.Equal(1, BdTicketRules.DefaultMultiple);
        Assert.Equal(2m, BdTicketRules.UnitStake);
        Assert.Equal(0, BdTicketSettleScope.NoExpectDateOffsetFrom);
        Assert.Equal(1, BdTicketSettleScope.NoExpectDateOffsetTo);
        Assert.Equal(15, BdTicketRules.MaxTicketLegs);
        Assert.Equal(1, BdTicketRules.MinTicketLegs);
    }

    [Fact]
    public async Task GetByKey_Skips_Void_Only_Same_Pass()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(6), day)!;
        Assert.Equal("6串1", draft.PassType);
        var id = await store.UpsertAsync(draft);
        store.MarkVoid(id);
        Assert.Null(await store.GetByKeyAsync(day, "6串1"));
        Assert.False(BdTicketSavedRead.IsUsableDraft(await store.GetAsync(id)));
    }

    [Fact]
    public async Task GetByKey_Prefers_Pending_Over_Void_Same_Pass()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        store.SeedRaw(new TicketRecord
        {
            TicketId = 10,
            PlanDate = day,
            Board = Boards.Bd,
            PassType = "13串1",
            LegCount = 13,
            BetCount = 1,
            Multiple = 1,
            BetAmount = 2m,
            Status = BdTicketSavedRead.VoidStatus,
            Legs = new List<TicketLegRecord>()
        });
        store.SeedRaw(new TicketRecord
        {
            TicketId = 20,
            PlanDate = day,
            Board = Boards.Bd,
            PassType = "13串1",
            LegCount = 13,
            BetCount = 1,
            Multiple = 1,
            BetAmount = 2m,
            Status = "PENDING",
            Legs = new List<TicketLegRecord>()
        });
        var got = await store.GetByKeyAsync(day, "13串1");
        Assert.NotNull(got);
        Assert.Equal(20, got!.TicketId);
        Assert.Equal("PENDING", got.Status);
    }

    [Fact]
    public async Task Saved_Fallback_Skips_Void_6串1_When_No_Active()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        store.SeedRaw(new TicketRecord
        {
            PlanDate = day,
            Board = Boards.Bd,
            PassType = "6串1",
            LegCount = 6,
            BetCount = 1,
            Multiple = 1,
            BetAmount = 2m,
            Status = BdTicketSavedRead.VoidStatus,
            Legs = new List<TicketLegRecord>()
        });
        var resolved = await BdTicketSavedRead.ResolveByPassFallbackAsync(store, day);
        Assert.Null(resolved);
    }

    [Fact]
    public async Task Saved_Fallback_Skips_Void_Old_Key_Then_Hits_Active_Combo()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        store.SeedRaw(new TicketRecord
        {
            PlanDate = day,
            Board = Boards.Bd,
            PassType = "6串1",
            LegCount = 6,
            BetCount = 1,
            Multiple = 1,
            BetAmount = 2m,
            Status = BdTicketSavedRead.VoidStatus,
            Legs = new List<TicketLegRecord>()
        });
        var active = BdTicketBuilder.BuildFromSteady(SteadyLegs(15), day)!;
        var id = await store.UpsertAsync(active);
        var resolved = await BdTicketSavedRead.ResolveByPassFallbackAsync(store, day);
        Assert.NotNull(resolved);
        Assert.Equal(id, resolved!.TicketId);
        Assert.Equal("15串1#14串1#13串1", resolved.PassType);
        Assert.Equal("PENDING", resolved.Status);
        Assert.Null(await store.GetByKeyAsync(day, "6串1"));
    }

    [Fact]
    public async Task Evidence_Pointing_At_Void_Is_Not_Usable_Draft()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(13), day)!;
        var id = await store.UpsertAsync(draft);
        store.MarkVoid(id);
        var fromId = BdTicketSavedRead.PreferUsable(await store.GetAsync(id));
        Assert.Null(fromId);
        Assert.Null(await store.GetByKeyAsync(day, "13串1"));
        Assert.Null(await BdTicketSavedRead.ResolveByPassFallbackAsync(store, day));
    }

    [Fact]
    public async Task Upsert_New_PassType_Voids_Same_Day_Pending()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        var oldId = await store.UpsertAsync(BdTicketBuilder.BuildFromSteady(SteadyLegs(13), day)!);
        var newId = await store.UpsertAsync(BdTicketBuilder.BuildFromSteady(SteadyLegs(15), day)!);
        Assert.NotEqual(oldId, newId);
        Assert.Equal(BdTicketSavedRead.VoidStatus, (await store.GetAsync(oldId))!.Status);
        Assert.Equal("PENDING", (await store.GetAsync(newId))!.Status);
        Assert.Null(await store.GetByKeyAsync(day, "13串1"));
        Assert.Equal(newId, (await store.GetByKeyAsync(day, "15串1#14串1#13串1"))!.TicketId);
    }

    [Fact]
    public void Settle_14_Single_Tier_All_Hit_Won()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(14), DateTime.Today)!;
        Assert.Equal("14串1", draft.PassType);
        Assert.Equal(1, draft.BetCount);
        var r = BdTicketSettlement.Settle(draft, Enumerable.Range(0, 14).Select(_ => Hit(2.0m)).ToArray());
        Assert.Equal(BdTicketSettlement.StatusWon, r.Status);
        Assert.True(r.PrizeAmount > 0);
        // 税前 2*2^14=32768 → 税后 26214.40
        Assert.Equal(26214.40m, r.PrizeAmount);
    }

    [Fact]
    public void Settle_14_Miss_One_Is_Lost()
    {
        // 14串1 单档：任一腿未中 → LOST（不再有附带 13串1）
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(14), DateTime.Today)!;
        var outcomes = Enumerable.Range(0, 14).Select(_ => Hit(2.0m)).ToArray();
        outcomes[13] = Miss();
        var r = BdTicketSettlement.Settle(draft, outcomes);
        Assert.Equal(BdTicketSettlement.StatusLost, r.Status);
        Assert.Equal(0m, r.PrizeAmount);
    }

    [Theory]
    [InlineData(1, 4.00)]
    [InlineData(2, 8.00)]
    [InlineData(3, 16.00)]
    [InlineData(4, 32.00)]
    [InlineData(5, 64.00)]
    [InlineData(6, 128.00)]
    [InlineData(7, 256.00)]
    [InlineData(8, 512.00)]
    [InlineData(9, 1024.00)]
    [InlineData(10, 2048.00)]
    [InlineData(11, 4096.00)]
    [InlineData(12, 8192.00)]
    [InlineData(13, 13107.20)]
    [InlineData(14, 26214.40)]
    public void Settle_NChuan1_All_Hit_Won_And_Miss_Lost(int n, decimal expectedPrize)
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(n), DateTime.Today)!;
        Assert.Equal($"{n}串1", draft.PassType);
        Assert.Equal(1, draft.BetCount);
        var won = BdTicketSettlement.Settle(draft, Enumerable.Range(0, n).Select(_ => Hit(2.0m)).ToArray());
        Assert.Equal(BdTicketSettlement.StatusWon, won.Status);
        Assert.True(won.PrizeAmount > 0);
        Assert.Equal(expectedPrize, won.PrizeAmount);
        var outcomes = Enumerable.Range(0, n).Select(_ => Hit(2.0m)).ToArray();
        outcomes[0] = Miss();
        var lost = BdTicketSettlement.Settle(draft, outcomes);
        Assert.Equal(BdTicketSettlement.StatusLost, lost.Status);
        Assert.Equal(0m, lost.PrizeAmount);
    }

    [Fact]
    public void Settle_1Chuan1_Tax_Boundary_Memory()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(1), DateTime.Today)!;
        var eq = BdTicketSettlement.Settle(draft, new[] { Hit(5000.00m) });
        Assert.Equal(10000.00m, eq.PrizeAmount);
        var over = BdTicketSettlement.Settle(draft, new[] { Hit(5000.01m) });
        Assert.Equal(8000.02m, over.PrizeAmount);
        Assert.Equal(MemAfterTax(10000.02m), over.PrizeAmount);
    }

    [Fact]
    public void MaxPerLeague_4_Leagues_Builds_12Chuan1()
    {
        // 4 联赛 × 3 = 12：新口径出 12串1（不放宽 MaxPerLeague）
        var raw = Enumerable.Range(0, 12)
            .Select(i => Steady((i + 1).ToString(), '3', -1m, 2.0m, "L" + (i / 3)))
            .OrderByDescending(p => p.HandicapProbability)
            .ToArray();
        var capped = BdSpfPickService.CapPerLeague(raw, BdSpfPickService.MaxSerialPicks, BdSpfPickService.MaxPerLeague);
        Assert.Equal(12, capped.Count);
        var draft = BdTicketBuilder.BuildFromSteady(capped, DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal("12串1", draft!.PassType);
        Assert.Equal(1, draft.BetCount);
        Assert.Equal(2m, draft.BetAmount);
        Assert.Equal(3, BdTicketRules.MaxPerLeague);
    }

    [Fact]
    public void MaxPerLeague_5_Leagues_Can_Build_15()
    {
        var raw = Enumerable.Range(0, 15)
            .Select(i => Steady((i + 1).ToString(), '3', -1m, 2.0m + i * 0.001m, "L" + (i / 3)))
            .OrderByDescending(p => p.HandicapOdds)
            .ToArray();
        foreach (var p in raw)
            p.HandicapProbability = 50m - int.Parse(p.MatchNo!);
        var capped = BdSpfPickService.CapPerLeague(
            raw.OrderByDescending(p => p.HandicapProbability),
            BdSpfPickService.MaxSerialPicks,
            BdSpfPickService.MaxPerLeague);
        Assert.Equal(15, capped.Count);
        var draft = BdTicketBuilder.BuildFromSteady(capped, DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(15, draft!.LegCount);
        Assert.Equal("15串1#14串1#13串1", draft.PassType);
        Assert.Equal(3, BdSpfPickService.MaxPerLeague);
    }

    [Fact]
    public void NoTicketExplain_When_All_Filtered_Uses_NoUsableLegs()
    {
        // 15 条名单全部无让球方向 → usable=0
        var legs = SteadyLegs(15).ToList();
        foreach (var l in legs)
            l.HandicapSide = null;
        Assert.Equal(15, legs.Count);
        Assert.Equal(0, BdTicketBuilder.CountUsableLegs(legs));
        Assert.Null(BdTicketBuilder.BuildFromSteady(legs, DateTime.Today));
        var explain = BdTicketNoTicketExplain.FromSteady(legs);
        Assert.Equal("no-usable-legs", explain.Reason);
        Assert.Equal(15, explain.SteadyCount);
        Assert.Equal(0, explain.UsableLegCount);
        Assert.Equal(1, explain.MinTicketLegs);
    }

    [Fact]
    public void PassFallbackOrder_Includes_New_NChuan1_Keys()
    {
        Assert.Contains("14串1", BdTicketSavedRead.PassFallbackOrder);
        Assert.Contains("12串1", BdTicketSavedRead.PassFallbackOrder);
        Assert.Contains("1串1", BdTicketSavedRead.PassFallbackOrder);
        Assert.Contains("6串1", BdTicketSavedRead.PassFallbackOrder);
        Assert.Contains("14串1#13串1", BdTicketSavedRead.PassFallbackOrder); // 旧键兼容
    }

    [Fact]
    public async Task Upsert_6Chuan1_Then_15Combo_Voids_Old()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        var oldId = await store.UpsertAsync(BdTicketBuilder.BuildFromSteady(SteadyLegs(6), day)!);
        var newId = await store.UpsertAsync(BdTicketBuilder.BuildFromSteady(SteadyLegs(15), day)!);
        Assert.NotEqual(oldId, newId);
        Assert.Equal(BdTicketSavedRead.VoidStatus, (await store.GetAsync(oldId))!.Status);
        Assert.Equal("PENDING", (await store.GetAsync(newId))!.Status);
        Assert.Null(await store.GetByKeyAsync(day, "6串1"));
        Assert.Equal(newId, (await store.GetByKeyAsync(day, "15串1#14串1#13串1"))!.TicketId);
        var resolved = await BdTicketSavedRead.ResolveByPassFallbackAsync(store, day);
        Assert.Equal(newId, resolved!.TicketId);
    }

    [Theory]
    [InlineData("void")]
    [InlineData("Void")]
    [InlineData("VOID")]
    [InlineData("vOiD")]
    public void PreferUsable_Rejects_Status_Case_Variants(string status)
    {
        var t = new TicketRecord
        {
            TicketId = 1,
            PlanDate = DateTime.Today,
            Board = Boards.Bd,
            PassType = "13串1",
            Status = status,
            Legs = new List<TicketLegRecord>()
        };
        Assert.False(BdTicketSavedRead.IsUsableDraft(t));
        Assert.Null(BdTicketSavedRead.PreferUsable(t));
    }

    [Fact]
    public async Task GetByKey_Rejects_Lowercase_Void_In_Memory()
    {
        var store = new InMemoryBdTicketStore();
        var day = DateTime.Today;
        store.SeedRaw(new TicketRecord
        {
            PlanDate = day,
            Board = Boards.Bd,
            PassType = "6串1",
            LegCount = 6,
            BetCount = 1,
            Multiple = 1,
            BetAmount = 2m,
            Status = "void",
            Legs = new List<TicketLegRecord>()
        });
        Assert.Null(await store.GetByKeyAsync(day, "6串1"));
    }
}
