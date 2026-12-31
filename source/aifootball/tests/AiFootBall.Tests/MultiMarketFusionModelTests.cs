using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class MultiMarketFusionModelTests
{
    [Fact]
    public void Predict_ReturnsNormalizedProbabilities_ForValidInput()
    {
        var input = new MultiMarketOddsInput(
            EuOPh: 0.45, EuOPd: 0.27, EuOPa: 0.28,
            EuCPh: 0.48, EuCPd: 0.26, EuCPa: 0.26,
            EuStdPh: 0.012, EuStdPa: 0.011,
            EuRet: 92.5, EuKh: 0.93, EuKd: 0.92, EuKa: 0.91,
            AhOLine: -0.5, AhOHw: 0.90, AhOAw: 0.90,
            AhCLine: -0.5, AhCHw: 0.85, AhCAw: 0.95,
            AhStdLine: 0.05, AhStdHw: 0.08,
            OuOLine: 2.5, OuOOw: 0.90, OuOUw: 0.90,
            OuCLine: 2.75, OuCOw: 0.92, OuCUw: 0.88,
            OuStdLine: 0.12, OuStdOw: 0.10);

        var pred = MultiMarketFusionModel.Predict(input);
        Assert.NotNull(pred);
        Assert.InRange(pred!.Value.Home + pred.Value.Draw + pred.Value.Away, 0.9999, 1.0001);
        Assert.InRange(pred.Value.BaseHome + pred.Value.BaseDraw + pred.Value.BaseAway, 0.9999, 1.0001);
        Assert.InRange(Math.Abs(pred.Value.Home - pred.Value.BaseHome), 0.0, 0.10);
    }

    [Fact]
    public void Predict_ReturnsNull_OnInvalidOrMissingOdds()
    {
        var bad = new MultiMarketOddsInput(
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0);
        Assert.Null(MultiMarketFusionModel.Predict(bad));
    }

    [Fact]
    public void SuggestJqAdjacent_PicksHigherProbabilityNeighbor()
    {
        // k=2: 1球概率 25% > 3球概率 20% -> 提示防 1球
        var low = MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "2", probMinus1: 25m, probPlus1: 20m);
        Assert.Equal("1", low!.Value.BackupCode);
        Assert.Contains("1球/2球", low.Value.Hint);

        // k=2: 3球概率 24% > 1球概率 18% -> 提示防 3球
        var high = MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "2", probMinus1: 18m, probPlus1: 24m);
        Assert.Equal("3", high!.Value.BackupCode);
        Assert.Contains("2球/3球", high.Value.Hint);

        // 缺邻档概率时回退默认 +1
        var fallback = MilkPickMath.SuggestJqAdjacent(JcPlayTypes.Jq, "2");
        Assert.Equal("3", fallback!.Value.BackupCode);
    }
}
