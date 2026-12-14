using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>北单出票开发单元测试：不连生产库。</summary>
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
    public void Fourteen_Legs_Combo_15_Bets_30()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(14), DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal("14串1#13串1", draft!.PassType);
        Assert.Equal(14, draft.LegCount);
        Assert.Equal(15, draft.BetCount);
        Assert.Equal(30m, draft.BetAmount);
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
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public void Fewer_Than_13_Yields_No_Ticket(int count)
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(count), DateTime.Today);
        Assert.Null(draft);
        Assert.Equal("", BdTicketRules.PassTypeForLegCount(count));
        Assert.Equal(0, BdTicketRules.BetCount("13串1", count));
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

    [Fact]
    public void Settle_15_All_Hit_Has_Prize()
    {
        var draft = BdTicketBuilder.BuildFromSteady(SteadyLegs(15), DateTime.Today)!;
        Assert.Equal(121, draft.BetCount);
        var r = BdTicketSettlement.Settle(draft, Enumerable.Range(0, 15).Select(_ => Hit(2.0m)).ToArray());
        Assert.Equal(BdTicketSettlement.StatusWon, r.Status);
        Assert.True(r.PrizeAmount > 0);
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
        Assert.Equal(13, BdTicketRules.MinTicketLegs);
    }
}
