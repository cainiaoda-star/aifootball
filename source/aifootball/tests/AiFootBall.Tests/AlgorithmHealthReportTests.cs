using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public sealed class AlgorithmHealthReportTests
{
    [Fact]
    public void Evaluate_SmallSample_DoesNotRaiseRedOrYellow()
    {
        var input = new AlgorithmHealthReport.Input
        {
            ShortDays = 30,
            LongDays = 90,
            LongPlays = new[]
            {
                new AlgorithmHealthReport.PlaySnapshot("NSPF", Total: 7, Hit: 1, Roi: 0.600m, AvgOdds: 4.20m, AvgModelProbPct: 30.0m)
            },
            LongBd = new[]
            {
                new AlgorithmHealthReport.BdSnapshot("reverse", Settled: 12, Hits: 2, RoiBoard: 0.500m, RoiFinal: 0.900m, RoiFinalNet65: 0.585m, AvgOdds: 3.10m)
            },
            ShortFusion = new AlgorithmHealthReport.FusionSnapshot("mmf-v1", 30, 80, 0.990, 0.995, 0.005, 50.0, 49.0, 4, 2, 1)
        };

        var result = AlgorithmHealthReport.Evaluate(input);

        Assert.DoesNotContain(result.Findings, f => f.Level is "红灯" or "黄灯");
        Assert.Equal(3, result.Findings.Count);
        Assert.All(result.Findings, f => Assert.Equal("观察", f.Level));
    }

    [Fact]
    public void Evaluate_FlagsPlayRoiAndOverconfidenceAndBdTraps()
    {
        var input = new AlgorithmHealthReport.Input
        {
            ShortDays = 30,
            LongDays = 90,
            LongPlays = new[]
            {
                new AlgorithmHealthReport.PlaySnapshot("JQ", Total: 80, Hit: 25, Roi: 1.132m, AvgOdds: 3.60m, AvgModelProbPct: 26.0m),
                new AlgorithmHealthReport.PlaySnapshot("BQ", Total: 83, Hit: 9, Roi: 0.628m, AvgOdds: 6.50m, AvgModelProbPct: 21.0m)
            },
            LongBd = new[]
            {
                new AlgorithmHealthReport.BdSnapshot("steady", Settled: 40, Hits: 20, RoiBoard: 1.020m, RoiFinal: 1.240m, RoiFinalNet65: 0.806m, AvgOdds: 2.05m)
            },
            ShortFusion = new AlgorithmHealthReport.FusionSnapshot("mmf-v1", 30, 850, 0.99291, 0.99050, -0.00241, 50.59, 51.30, 14, 3, 8)
        };

        var result = AlgorithmHealthReport.Evaluate(input);

        Assert.Contains(result.Findings, f => f.Level == "绿灯" && f.Scope == "大奶 JQ (90d)");
        Assert.Contains(result.Findings, f => f.Level == "红灯" && f.Scope == "大奶 BQ (90d)");
        Assert.Contains(result.Findings, f => f.Level == "黄灯" && f.Scope == "大奶 BQ (90d) 校准");
        Assert.Contains(result.Findings, f => f.Level == "黄灯" && f.Scope == "北单 稳健 (90d) 口径");
        Assert.Contains(result.Findings, f => f.Level == "黄灯" && f.Scope == "北单 稳健 (90d)" && f.Signal.Contains("0.65"));
        Assert.Contains(result.Findings, f => f.Level == "绿灯" && f.Scope == "影子融合 30d");

        var md = AlgorithmHealthReport.ToMarkdown(result);
        Assert.Contains("不会自动修改任何线上权重、门槛或联赛名单", md);
        Assert.Contains("RoiFinalNet65", md);
        Assert.Contains("mmf-v1", md);
    }

    [Fact]
    public void Evaluate_ShadowBelowThreshold_IsObserveOrYellow()
    {
        var slightGain = AlgorithmHealthReport.Evaluate(new AlgorithmHealthReport.Input
        {
            ShortFusion = new AlgorithmHealthReport.FusionSnapshot("mmf-v1", 30, 500, 0.99291, 0.99218, -0.00073, 50.59, 51.06, 11, 2, 6)
        });
        Assert.Equal("观察", Assert.Single(slightGain.Findings).Level);

        var worse = AlgorithmHealthReport.Evaluate(new AlgorithmHealthReport.Input
        {
            ShortFusion = new AlgorithmHealthReport.FusionSnapshot("mmf-v1", 30, 500, 0.99000, 0.99150, 0.00150, 50.00, 49.40, 10, 5, 2)
        });
        Assert.Equal("黄灯", Assert.Single(worse.Findings).Level);
    }
}
