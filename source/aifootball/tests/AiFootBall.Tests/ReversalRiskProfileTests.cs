using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class ReversalRiskProfileTests
{
    [Fact]
    public void LeagueAny4Pct_MatchesEmpiricalOrdering()
    {
        Assert.Equal(19.46m, ReversalRiskProfile.GetLeagueAny4Pct("澳超"));
        Assert.Equal(17.26m, ReversalRiskProfile.GetLeagueAny4Pct("英超"));
        Assert.Equal(13.09m, ReversalRiskProfile.GetLeagueAny4Pct("日职"));
        Assert.True(ReversalRiskProfile.IsHighReversalLeague("澳超"));
        Assert.False(ReversalRiskProfile.IsHighReversalLeague("日职"));
    }

    [Fact]
    public void ConditionalReversalPct_BlendsEuAndOu_AndChecksEvEdge()
    {
        // 强主 <1.50: 3-0=0.67, 0-3=3.48
        Assert.Equal(0.67m, ReversalRiskProfile.ConditionalReversalPct("3-0", 1.35m, null));
        Assert.Equal(3.48m, ReversalRiskProfile.ConditionalReversalPct("0-3", 1.35m, null));
        // 均势 + 中盘口 0-1: (4.95 + 5.26)/2 = 5.105 -> 5.10
        var blended = ReversalRiskProfile.ConditionalReversalPct("0-1", 2.30m, 2.50m);
        Assert.Equal(5.10m, blended);
        Assert.False(ReversalRiskProfile.HasPositiveEvEdge("0-1", 14.50m, 2.30m, 2.50m));
        Assert.True(ReversalRiskProfile.HasPositiveEvEdge("0-1", 21.00m, 2.30m, 2.50m));
        Assert.Null(ReversalRiskProfile.ConditionalReversalPct("3-3", 2.30m, 2.50m));
    }

    [Fact]
    public void EvaluateRiskTag_FlagsHighReversalLeagueAndMidBalanced()
    {
        var aLeague = ReversalRiskProfile.EvaluateRiskTag("澳超", 1.69m, 2.72m);
        Assert.NotNull(aLeague);
        Assert.Contains("澳超", aLeague);
        Assert.Contains("中盘口", aLeague);

        var midBalanced = ReversalRiskProfile.EvaluateRiskTag("日职", 2.30m, 2.50m);
        Assert.NotNull(midBalanced);
        Assert.Contains("均势局", midBalanced);

        Assert.Null(ReversalRiskProfile.EvaluateRiskTag("日职", 1.40m, 3.00m));
    }
}
