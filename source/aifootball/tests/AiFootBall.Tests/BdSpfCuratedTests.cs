using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public class BdSpfCuratedTests
{
    private static BdSpfPick Pick(string no, decimal hcp, char side, decimal model, decimal market, decimal odds, decimal? rh = null, decimal? ph = null)
        => new()
        {
            MatchId = no.GetHashCode(),
            MatchNo = no,
            LeagueName = "测试联",
            Handicap = hcp,
            HandicapSide = side,
            HandicapSideName = BdSpfCuratedRules.HandicapOutcomeName(hcp, side),
            HandicapModelProb = model,
            HandicapMarketProb = market,
            HandicapOdds = odds,
            Odds = odds,
            Kind = "steady",
            RatioHome = rh,
            PnlIdxHome = ph
        };

    [Fact]
    public void NetEv_uses_065_and_filters_low_odds_negative_ev()
    {
        var ev = BdSpfCuratedRules.ComputeNetEv(48m, 2.0m);
        Assert.Equal(0.624m, ev);

        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("1", -1m, '3', 48m, 45m, 2.0m) });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("NetEv", StringComparison.Ordinal));
    }

    [Fact]
    public void Overconfident_rejects()
    {
        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("m", -3m, '3', 56m, 34.8m, 3.5m, rh: 45m) },
            new BdSpfCuratedOptions { AllowDeepHandicapInCurated = true });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("过信", StringComparison.Ordinal));
    }

    [Fact]
    public void LowConfidence_rejects_below_50pct()
    {
        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("1", 0m, '3', 49m, 48m, 2.5m) });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("低置信", StringComparison.Ordinal));
    }

    [Fact]
    public void Real_scene_passes_without_min_net_ev_overconfident_deadlock()
    {
        const decimal model = 53.8m;
        const decimal market = 41.0m;
        const decimal odds = 2.44m;
        var ev = BdSpfCuratedRules.ComputeNetEv(model, odds);
        var edge = BdSpfCuratedRules.ComputeModelEdge(model, market);
        Assert.Equal(0.8533m, ev);
        Assert.Equal(12.8m, edge);

        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("1219", 0m, '3', model, market, odds) });
        Assert.Single(r.CuratedPicks);
        Assert.Empty(r.Audit[0].RejectReasons);
    }

    [Fact]
    public void Low_odds_pit_rejected_by_min_net_ev_080()
    {
        const decimal model = 55.1m;
        const decimal odds = 1.99m;
        var ev = BdSpfCuratedRules.ComputeNetEv(model, odds);
        Assert.Equal(0.7127m, ev);

        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("pit", 0m, '3', model, 50m, odds) });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("NetEv", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Audit[0].RejectReasons, x => x.Contains("过信", StringComparison.Ordinal));
    }

    [Fact]
    public void Overconfident_still_rejects_at_15pp_edge()
    {
        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("oc", 0m, '3', 56m, 40m, 2.44m) });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("过信", StringComparison.Ordinal));
    }

    [Fact]
    public void BetfairOverheated_rejects()
    {
        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("1", -1m, '3', 58m, 52m, 2.2m, rh: 76m) });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("必发过热", StringComparison.Ordinal));
    }

    [Fact]
    public void BetfairPending_does_not_kill_and_tags()
    {
        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("1", 0m, '3', 65m, 55m, 2.4m) });
        Assert.Single(r.CuratedPicks);
        var p = r.CuratedPicks[0];
        Assert.True(p.BetfairPending);
        Assert.Contains("BetfairPending", p.RiskFlags);
        Assert.Contains("必发待临场核对", p.CuratedReason ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void Deep_handicap_excluded_from_curated_not_sampling()
    {
        var r = BdSpfCuratedRules.Evaluate(new[] { Pick("d", -2m, '3', 62m, 58m, 2.3m) });
        Assert.Empty(r.CuratedPicks);
        Assert.Contains(r.Audit[0].RejectReasons, x => x.Contains("深盘", StringComparison.Ordinal));
        Assert.NotNull(r.Audit[0].CuratedPick);
    }

    [Fact]
    public void MaxCuratedPicks_cap_at_four()
    {
        var list = Enumerable.Range(1, 6)
            .Select(i => Pick($"{i:000}", 0m, '3', 63m + i * 0.2m, 55m, 2.45m + i * 0.01m))
            .ToList();
        var r = BdSpfCuratedRules.Evaluate(list);
        Assert.Equal(4, r.CuratedPicks.Count);
    }

    [Theory]
    [InlineData(0, '1', "平局")]
    [InlineData(-1, '1', "让平")]
    [InlineData(1, '1', "让平")]
    public void Handicap_zero_draw_label(double hcp, char side, string expect)
        => Assert.Equal(expect, BdSpfCuratedRules.HandicapOutcomeName((decimal)hcp, side));

    [Fact]
    public void Sampling_pool_unchanged_when_curated_attached()
    {
        var pool = Enumerable.Range(1, 12)
            .Select(i => Pick($"{i:000}", 0m, '3', 40m + i, 38m, 2.0m))
            .ToList();

        var capped = BdSpfPickService.CapPerLeague(
            pool.OrderByDescending(p => p.HandicapModelProb ?? 0),
            BdSpfPickService.MaxSerialPicks,
            BdSpfPickService.MaxPerLeague);

        var day = new BdSpfPickDay { Steady = capped.ToList(), Reverse = new List<BdSpfPick>() };
        var steadyBefore = day.Steady.Count;
        BdSpfPickService.AttachCuratedLayer(day);

        Assert.Equal(12, pool.Count);
        Assert.True(steadyBefore <= BdSpfPickService.MaxSerialPicks);
        Assert.Equal(steadyBefore, day.Steady.Count);
        Assert.True(day.CuratedPicks.Count <= BdSpfCuratedRules.MaxCuratedPicks);
    }

    [Fact]
    public void AttachCuratedLayer_skips_when_cached()
    {
        var day = new BdSpfPickDay
        {
            Steady = new List<BdSpfPick> { Pick("1", 0m, '3', 60m, 55m, 2.4m) },
            CuratedPicks = new List<BdSpfCuratedPick> { new() { MatchNo = "cached" } },
            CuratedAudit = new List<BdSpfCuratedAudit> { new() }
        };
        BdSpfPickService.AttachCuratedLayer(day);
        Assert.Equal("cached", day.CuratedPicks[0].MatchNo);
    }
}