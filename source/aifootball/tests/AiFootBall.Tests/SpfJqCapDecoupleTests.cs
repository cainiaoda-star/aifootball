using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class SpfJqCapDecoupleTests
{
    private static MilkPick JqPick(long id, decimal prob, bool jcSpfBooked, bool spfWaiverObservatory = false, string code = "3") => new()
    {
        MatchId = id,
        LeagueName = "英超",
        PlayType = JcPlayTypes.Jq,
        OptionCode = code,
        OptionName = code,
        Odds = 4m,
        ModelProbability = prob,
        Ev = prob / 100m * 4m,
        JcSpfBooked = jcSpfBooked,
        SpfWaiverObservatory = spfWaiverObservatory
    };

    [Fact]
    public void CaseA_NoSpfThirdRank_StillGetsJqPick_AlongsideTwoRegular()
    {
        var ordered = new[]
        {
            JqPick(1, 30m, true),
            JqPick(2, 25m, true),
            JqPick(3, 21.75m, false, spfWaiverObservatory: true),
        };
        var kept = MilkPickEngine.RankJqGlobalCapDecoupled(ordered).ToList();
        Assert.Equal(3, kept.Count);
        Assert.Equal(new long?[] { 1L, 2L, 3L }, kept.Select(p => p.MatchId).OrderBy(x => x).ToArray());
        Assert.All(kept.Where(p => p.MatchId is 1 or 2), p => Assert.True(p.JcSpfBooked));
        Assert.False(Assert.Single(kept, p => p.MatchId == 3).JcSpfBooked);
    }

    [Fact]
    public void CaseB_NoSpfTopRank_DoesNotConsumeRegularJqCap()
    {
        var ordered = new[]
        {
            JqPick(3, 50m, false, spfWaiverObservatory: true),
            JqPick(1, 30m, true),
            JqPick(2, 25m, true),
        };
        var kept = MilkPickEngine.RankJqGlobalCapDecoupled(ordered).ToList();
        Assert.Equal(3, kept.Count);
        Assert.Contains(kept, p => p.MatchId == 1 && p.JcSpfBooked);
        Assert.Contains(kept, p => p.MatchId == 2 && p.JcSpfBooked);
        var noSpf = Assert.Single(kept, p => p.MatchId == 3);
        Assert.False(noSpf.JcSpfBooked);
    }

    [Fact]
    public void CaseB_Curated_NoSpfCanAppear_WithBookedJq()
    {
        var picks = new List<MilkPick>
        {
            JqPick(1, 30m, true),
            JqPick(2, 25m, true),
            JqPick(3, 50m, false, spfWaiverObservatory: true),
        };
        var curated = BoardCuratedDisplay.FilterMilkPicks(picks);
        Assert.Equal(3, curated.Shown.Count);
        Assert.DoesNotContain(curated.Excluded, e => e.ReasonCode == "no-spf");
        Assert.Contains(curated.Shown, p => p.MatchId == 3 && !p.JcSpfBooked);
    }

    [Fact]
    public void CaseC_ReadsJcSpfBooked_LegacyPickDefaultsBooked()
    {
        var legacy = new MilkPick { MatchId = 9, PlayType = JcPlayTypes.Jq, OptionCode = "2" };
        Assert.True(MilkPickEngine.ReadsJcSpfBooked(legacy));
    }

    [Fact]
    public void CaseC_SpfPartial_StillParks_IncompleteOdds()
    {
        var keys = JcPlayDomain.Plays
            .SelectMany(p => JcPlayDomain.Of(p)!.Select(c => $"{p}|{c}"))
            .Where(k => !k.StartsWith("SPF|", StringComparison.Ordinal))
            .ToList();
        keys.Add("SPF|3");
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(keys));
    }

    [Fact]
    public void CaseC_CuratedNoCap_OddsDrift_StillApplies()
    {
        var withSpf = Enumerable.Range(1, 5).Select(i =>
            new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 4m, null, null, i * 10m, true, false)).ToList();
        var result = BoardCuratedDisplay.FilterMilk(withSpf);
        Assert.Equal(5, result.Shown.Count);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "cap");

        var drift = new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 4m, 4m, 5m, 99m, true, false);
        var drifted = BoardCuratedDisplay.FilterMilk(new[] { drift });
        Assert.Empty(drifted.Shown);
        Assert.Equal("odds-drift", Assert.Single(drifted.Excluded).ReasonCode);
    }
}