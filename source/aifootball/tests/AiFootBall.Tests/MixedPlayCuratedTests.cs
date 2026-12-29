using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class MixedPlayCuratedTests
{
    private static MilkCuratedInput In(
        string play,
        decimal prob = 30m,
        decimal baselineEv = 0.85m,
        decimal odds = 4m,
        bool marketPriced = true,
        bool jcSpfBooked = true,
        bool oc = false,
        string league = "\u82f1\u8d85",
        long matchId = 0) =>
        new(play, league, oc, odds, null, null, prob, jcSpfBooked, false, marketPriced, baselineEv,
            odds * prob / 100m, matchId > 0 ? matchId : null);

    [Fact]
    public void CaseA_NonJqPlay_OnSale_AndConfident_EntersCurated()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[]
        {
            In(JcPlayTypes.Bq, prob: 60m, baselineEv: 0.92m),
            In(JcPlayTypes.Jq, prob: 20m, baselineEv: 0.70m)
        });
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Bq);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "play-type");
    }

    [Fact]
    public void CaseB_PlayNotOnSale_Excluded()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[] { In(JcPlayTypes.Bf, marketPriced: false) });
        Assert.Empty(result.Shown);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "not-on-sale");
    }

    [Fact]
    public void CaseC_NoSpfBooked_JqOrOtherPlaysStillCurated()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[]
        {
            In(JcPlayTypes.Jq, jcSpfBooked: false, prob: 22m, baselineEv: 0.82m),
            In(JcPlayTypes.Spf, jcSpfBooked: false, prob: 99m, baselineEv: 1.5m)
        });
        Assert.Contains(result.Shown, x => x.PlayType == JcPlayTypes.Jq && !x.JcSpfBooked);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "no-spf" && e.Item.PlayType == JcPlayTypes.Spf);
    }

    [Fact]
    public void CaseD_NoSpfJq_StillInCurated()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[] { In(JcPlayTypes.Jq, jcSpfBooked: false, prob: 25m) });
        Assert.Single(result.Shown);
        Assert.Equal(JcPlayTypes.Jq, result.Shown[0].PlayType);
    }

    [Fact]
    public void CaseE_NoCap_AndExistingExclusions()
    {
        var many = Enumerable.Range(1, 6)
            .Select(i => In(JcPlayTypes.Jq, prob: 10m + i, baselineEv: 0.8m + i * 0.01m, matchId: i))
            .ToList();
        many.Add(In(JcPlayTypes.Jq, league: "\u6fb3\u8d85", prob: 99m, baselineEv: 2m, matchId: 90));
        many.Add(In(JcPlayTypes.Jq, oc: true, prob: 98m, baselineEv: 2m, matchId: 91));
        var drift = In(JcPlayTypes.Jq, prob: 97m, baselineEv: 2m, matchId: 92) with { FirstSnapshotOdds = 4m, LatestSnapshotOdds = 5m };
        many.Add(drift);

        var result = BoardCuratedDisplay.FilterMilk(many);
        Assert.Equal(7, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "cap");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "league");
        // 2026-12-26 P0-1 / A1：overconfident 不再硬挡精选。
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "overconfident");
        Assert.Contains(result.Excluded, e => e.ReasonCode == "odds-drift");
    }

    [Fact]
    public void CaseF_Settlement_PerPlayType()
    {
        Assert.True(MilkPickMath.IsHit(JcPlayTypes.Spf, "3", 2, 1, null, null));
        Assert.False(MilkPickMath.IsHit(JcPlayTypes.Spf, "1", 2, 1, null, null));
        Assert.True(MilkPickMath.IsHit(JcPlayTypes.Nspf, "3", 2, 0, null, null, -1m));
        Assert.True(MilkPickMath.IsHit(JcPlayTypes.Nspf, "1", 2, 1, null, null, -1m));
        Assert.True(MilkPickMath.IsHit(JcPlayTypes.Bf, "1:0", 1, 0, null, null));
        Assert.True(MilkPickMath.IsHit(JcPlayTypes.Bq, "3-3", 2, 1, 1, 0));
        Assert.True(MilkPickMath.IsHit(JcPlayTypes.Jq, "3", 2, 1, null, null));
        var nspf = OfficialTicketFace.Settle(JcPlayTypes.Nspf, "0", "k=1;k-source=captured-at;evidence=t", 0, 2, null, null);
        Assert.True(nspf.Hit);
    }

    [Fact]
    public void CaseG_OneCuratedSlotPerMatch_KeepsHigherRankedPlay()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[]
        {
            In(JcPlayTypes.Bq, prob: 60m, baselineEv: 0.70m, matchId: 100),
            In(JcPlayTypes.Jq, prob: 55m, baselineEv: 0.95m, matchId: 100),
            In(JcPlayTypes.Jq, prob: 40m, baselineEv: 0.88m, matchId: 200),
            In(JcPlayTypes.Nspf, prob: 58m, baselineEv: 0.87m, matchId: 300),
        });

        Assert.Equal(3, result.Shown.Count);
        Assert.Single(result.Shown.Where(x => x.MatchId == 100));
        Assert.Equal(JcPlayTypes.Jq, result.Shown.Single(x => x.MatchId == 100).PlayType);
        Assert.Contains(result.Excluded, e => e.ReasonCode == "same-match" && e.Item.MatchId == 100
                                              && e.Item.PlayType == JcPlayTypes.Bq);
        Assert.DoesNotContain(result.Shown, x => x.MatchId == 100 && x.PlayType == JcPlayTypes.Bq);
    }

    [Fact]
    public void RankScore_UsesBaselineEv_NotRawProbability()
    {
        var bq = In(JcPlayTypes.Bq, prob: 14m, baselineEv: 0.95m) with { OptionCode = "1-1" };
        var spf = In(JcPlayTypes.Spf, prob: 56m, baselineEv: 0.72m);
        var result = BoardCuratedDisplay.FilterMilk(new[] { bq, spf });
        Assert.Equal(JcPlayTypes.Bq, result.Shown[0].PlayType);
    }
}