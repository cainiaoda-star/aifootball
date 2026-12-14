using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>北单出票开发（2026-12-14）单元测试：不连生产库。</summary>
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

    [Fact]
    public void Ticket_Board_Is_Bd_Not_Jc()
    {
        var draft = BdTicketBuilder.BuildFromSteady(new[]
        {
            Steady("1", '3', -1m, 2.1m),
            Steady("2", '0', 1m, 2.2m)
        }, DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(Boards.Bd, draft!.Board);
        Assert.NotEqual(Boards.Jc, draft.Board);
    }

    [Fact]
    public void Reverse_Never_Enters_Ticket()
    {
        var reverse = Steady("9", '0', -1m, 3.0m);
        reverse.Kind = "reverse";
        var draft = BdTicketBuilder.BuildFromSteady(new[]
        {
            Steady("1", '3', -1m, 2.1m),
            reverse
        }, DateTime.Today);
        Assert.NotNull(draft);
        Assert.Equal(1, draft!.LegCount);
        Assert.DoesNotContain(draft.Legs, l => l.MatchNo == "9");
    }

    [Theory]
    [InlineData(1, "单关", 1, 2)]
    [InlineData(8, "8串1", 1, 2)]
    [InlineData(10, "10串1", 1, 2)]
    public void Pass_BetCount_Amount(int legs, string pass, int bets, decimal amount)
    {
        Assert.Equal(pass, BdTicketRules.PassTypeForLegCount(legs));
        Assert.Equal(bets, BdTicketRules.BetCount(pass, legs));
        Assert.Equal(amount, BdTicketRules.Stake(pass, legs, 1));
        Assert.Equal(2m, BdTicketRules.UnitStake);
    }

    [Theory]
    [InlineData(3, 1, -1, '3')] // 净胜2 让后+1 → 让胜
    [InlineData(1, 1, -1, '0')] // 净胜0 让后-1 → 让负
    [InlineData(2, 1, -1, '1')] // 净胜1 让后0 → 让平
    [InlineData(1, 2, 1, '1')]  // 受让1 走盘
    [InlineData(0, 0, 0, '1')]  // 平手平
    [InlineData(0, 1, 0, '0')]  // 平手负
    [InlineData(1, 0, 0, '3')]  // 平手胜
    public void Handicap_Settle_Sides(int home, int away, int hcp, char side)
        => Assert.Equal(side, BdSpfSettlement.Result(home, away, hcp));

    [Fact]
    public void Missing_Score_Or_Sp_Keeps_Pending()
    {
        var draft = BdTicketBuilder.BuildFromSteady(new[] { Steady("1", '3', -1m, 2.0m) }, DateTime.Today)!;
        var noScore = BdTicketSettlement.Settle(draft, new[]
        {
            new BdTicketSettlement.LegOutcome { HomeScore = null, AwayScore = null, ResultSp = 2.0m }
        });
        Assert.Equal(BdTicketSettlement.StatusPending, noScore.Status);

        var noSp = BdTicketSettlement.Settle(draft, new[]
        {
            new BdTicketSettlement.LegOutcome { HomeScore = 3, AwayScore = 0, ResultSp = null }
        });
        Assert.Equal(BdTicketSettlement.StatusPending, noSp.Status);
        Assert.Equal("missing-result-sp", noSp.Reason);
    }

    [Fact]
    public void Ticket_All_Hit_Uses_ResultSp_Prize()
    {
        var draft = BdTicketBuilder.BuildFromSteady(new[]
        {
            Steady("1", '3', -1m, 2.0m),
            Steady("2", '3', -1m, 2.0m)
        }, DateTime.Today)!;
        Assert.Equal("2串1", draft.PassType);
        var r = BdTicketSettlement.Settle(draft, new[]
        {
            new BdTicketSettlement.LegOutcome { HomeScore = 3, AwayScore = 0, ResultSp = 2.5m },
            new BdTicketSettlement.LegOutcome { HomeScore = 2, AwayScore = 0, ResultSp = 2.0m }
        });
        Assert.Equal(BdTicketSettlement.StatusWon, r.Status);
        Assert.Equal(2m * 2.5m * 2.0m, r.PrizeAmount); // 单注2元 × 积
    }

    [Fact]
    public void Ticket_Miss_Is_Lost_Without_Needing_Sp()
    {
        var draft = BdTicketBuilder.BuildFromSteady(new[]
        {
            Steady("1", '3', -1m, 2.0m),
            Steady("2", '3', -1m, 2.0m)
        }, DateTime.Today)!;
        var r = BdTicketSettlement.Settle(draft, new[]
        {
            new BdTicketSettlement.LegOutcome { HomeScore = 0, AwayScore = 1, ResultSp = null },
            new BdTicketSettlement.LegOutcome { HomeScore = 3, AwayScore = 0, ResultSp = 2.0m }
        });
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
    }

    [Fact]
    public void Switch_Still_Off_Even_If_Evidence_Would_Pass_Until_Armed_And_Passed()
    {
        // 即使伪造「看似通过」的字段，PositiveExpectationProven 为 false 时仍不可开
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
        var draft = BdTicketBuilder.BuildFromSteady(new[]
        {
            Steady("1", '3', -1m, 2.1m),
            Steady("2", '0', 0m, 2.2m)
        }, DateTime.Today)!;
        var id1 = await store.UpsertAsync(draft);
        var id2 = await store.UpsertAsync(draft);
        Assert.Equal(id1, id2);
        var got = await store.GetAsync(id1);
        Assert.NotNull(got);
        Assert.Equal(Boards.Bd, got!.Board);
        Assert.Equal("PENDING", got.Status);

        var settle = BdTicketSettlement.Settle(got, new[]
        {
            new BdTicketSettlement.LegOutcome { HomeScore = 3, AwayScore = 0, ResultSp = 2.1m },
            new BdTicketSettlement.LegOutcome { HomeScore = 0, AwayScore = 1, ResultSp = 2.2m }
        });
        await store.ApplySettlementAsync(id1, settle);
        var after = await store.GetAsync(id1);
        Assert.Equal(BdTicketSettlement.StatusWon, after!.Status);
        Assert.True(after.PrizeAmount > 0);

        // 已结算不再被草稿覆盖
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
        Assert.Equal(10, BdSpfPickServiceLimits.MaxSerialPicks);
        Assert.Equal(3, BdSpfPickServiceLimits.MaxPerLeague);
        Assert.Equal(BdSpfPickService.MaxSerialPicks, BdSpfPickServiceLimits.MaxSerialPicks);
        Assert.Equal(BdSpfPickService.MaxPerLeague, BdSpfPickServiceLimits.MaxPerLeague);
    }
}
