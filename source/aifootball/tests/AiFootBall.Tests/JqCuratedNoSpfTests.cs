using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>2026-12-22 晚间：JQ 精选不再因未开 SPF 排除（提示词用例 A–E）。</summary>
public sealed class JqCuratedNoSpfTests
{
    private static MilkCuratedInput Jq(
        decimal prob,
        bool jcSpfBooked = true,
        decimal board = 4m,
        decimal? first = null,
        decimal? latest = null,
        string league = "\u82f1\u8d85") =>
        new(JcPlayTypes.Jq, league, false, board, first, latest, prob, jcSpfBooked, false);

    [Fact]
    public void CaseA_WaiverNoSpfJq_ShownInCurated_NotNoSpfExcluded()
    {
        var result = BoardCuratedDisplay.FilterMilk(new[]
        {
            Jq(prob: 22.81m, jcSpfBooked: false, board: 3.4m),
            Jq(prob: 18m, jcSpfBooked: true),
        });
        Assert.Equal(2, result.Shown.Count);
        Assert.Contains(result.Shown, x => !x.JcSpfBooked && x.ModelProbability == 22.81m);
        Assert.DoesNotContain(result.Excluded, e => e.ReasonCode == "no-spf");
    }

    [Fact]
    public void CaseB_NoSpfJq_OddsDrift_ExcludedWithDriftReason()
    {
        var drift = Jq(prob: 30m, jcSpfBooked: false, board: 4m, first: 4m, latest: 4.5m);
        var result = BoardCuratedDisplay.FilterMilk(new[] { drift });
        Assert.Empty(result.Shown);
        var ex = Assert.Single(result.Excluded);
        Assert.Equal("odds-drift", ex.ReasonCode);
        Assert.NotEqual("no-spf", ex.ReasonCode);
    }

    [Fact]
    public void CaseC_NoSpfTopRank_DoesNotConsumeRegularJqCap()
    {
        var ordered = new[]
        {
            new MilkPick { MatchId = 3, PlayType = JcPlayTypes.Jq, OptionCode = "3", ModelProbability = 50m, Ev = 2m, JcSpfBooked = false, SpfWaiverObservatory = true },
            new MilkPick { MatchId = 1, PlayType = JcPlayTypes.Jq, OptionCode = "3", ModelProbability = 30m, Ev = 1.2m, JcSpfBooked = true },
            new MilkPick { MatchId = 2, PlayType = JcPlayTypes.Jq, OptionCode = "2", ModelProbability = 25m, Ev = 1m, JcSpfBooked = true },
        };
        var kept = MilkPickEngine.RankJqGlobalCapDecoupled(ordered).ToList();
        Assert.Equal(3, kept.Count);
        Assert.Contains(kept, p => p.MatchId == 1 && p.JcSpfBooked);
        Assert.Contains(kept, p => p.MatchId == 2 && p.JcSpfBooked);
        Assert.Contains(kept, p => p.MatchId == 3 && !p.JcSpfBooked);
    }

    [Fact]
    public void CaseD_PartialSpfAndOtherGaps_StillParkIncompleteOdds()
    {
        var partialSpf = JcPlayDomain.Plays
            .SelectMany(p => JcPlayDomain.Of(p)!.Select(c => $"{p}|{c}"))
            .Where(k => !k.StartsWith("SPF|", StringComparison.Ordinal))
            .Append("SPF|3")
            .ToList();
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(partialSpf));

        var jqGap = partialSpf.Where(k => !k.StartsWith("SPF|", StringComparison.Ordinal)).ToList();
        jqGap.Remove("JQ|3");
        Assert.True(JcPlayDomain.ShouldParkIncompleteBook(jqGap));
    }

    [Fact]
    public void CaseE_BookedJq_NoCapAndOddsDrift_Unchanged()
    {
        var withSpf = Enumerable.Range(1, 5).Select(i =>
            new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 4m, null, null, i * 10m, true, false)).ToList();
        var cap = BoardCuratedDisplay.FilterMilk(withSpf);
        Assert.Equal(5, cap.Shown.Count);
        Assert.DoesNotContain(cap.Excluded, e => e.ReasonCode == "cap");

        var drift = new MilkCuratedInput(JcPlayTypes.Jq, "\u82f1\u8d85", false, 4m, 4m, 5m, 99m, true, false);
        var drifted = BoardCuratedDisplay.FilterMilk(new[] { drift });
        Assert.Empty(drifted.Shown);
        Assert.Equal("odds-drift", Assert.Single(drifted.Excluded).ReasonCode);
    }
}