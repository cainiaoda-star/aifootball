using AiFootBall.Core.Models.LottoD3;
using Xunit;

namespace AiFootBall.Tests;

public class LottoD3P2P3Tests
{
    [Fact]
    public void Mode_inference_matches_direct_config()
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(2026, 1, 15));
        var core = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        var chain = LottoD3WuxingMath.BuildShengChain(core.CoreWuxing);
        var (h, t, u, _) = LottoD3WuxingMath.PickFormulaTriple(
            core.CoreWuxing, core.InfluenceWuxing, LottoD3AdjustModes.DirectCtrl, chain);
        var inf = LottoD3ModeInference.Infer(new DateOnly(2026, 1, 15), h, t, u, []);
        Assert.Equal(LottoD3AdjustModes.DirectCtrl, inf.ModeCode);
        Assert.Equal("NONE", inf.MicroAdjCode);
    }

    [Fact]
    public void Six_compound_pool_has_expected_digits()
    {
        var pool = LottoD3DigitPoolBuilder.BuildSixCompound('W', 'M', 'F');
        Assert.Contains("1", pool.DigitsCsv);
        Assert.Contains("3", pool.DigitsCsv);
        Assert.Contains("2", pool.DigitsCsv);
        Assert.True(pool.ExpectedBetCount >= 8);
    }

    [Theory]
    [InlineData("04,02,03", 4, 2, 3)]
    [InlineData("423", 4, 2, 3)]
    public void Direct_number_csv_parses_for_user_ticket_expand(string csv, int h, int t, int u)
    {
        Assert.True(LottoD3DirectNumber.TryParseCsv(csv, out var dh, out var dt, out var du));
        Assert.Equal(h, dh);
        Assert.Equal(t, dt);
        Assert.Equal(u, du);
    }
}