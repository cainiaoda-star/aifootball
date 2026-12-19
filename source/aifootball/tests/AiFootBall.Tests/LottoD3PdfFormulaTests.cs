using AiFootBall.Core.Models.LottoD3;
using Xunit;

namespace AiFootBall.Tests;

public class LottoD3PdfFormulaTests
{
    [Fact]
    public void Bing_yin_core_fire_influence_metal()
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(2026, 12, 18));
        var d = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        Assert.Equal('F', d.CoreWuxing);
        Assert.Equal('G', d.InfluenceWuxing);
    }

    [Fact]
    public void Sheng_ke_uses_MHF_when_core_ke_influence()
    {
        var chain = LottoD3WuxingMath.BuildShengChain('F');
        var (h, t, u, r) = LottoD3WuxingMath.PickFormulaTriple('F', 'G', LottoD3AdjustModes.ShengKe, chain);
        Assert.Equal("MHF", r);
        Assert.Equal('M', h);
        Assert.Equal('F', t);
        Assert.Equal('G', u);
    }

    [Fact]
    public void Balance_GMM_when_influence_wood()
    {
        var chain = LottoD3WuxingMath.BuildShengChain('F');
        var (_, _, _, r) = LottoD3WuxingMath.PickFormulaTriple('F', 'M', LottoD3AdjustModes.Balance, chain);
        Assert.Equal("GMM", r);
    }

    [Fact]
    public void Pair_arch_duplicates_last_slot()
    {
        var (h, t, u) = LottoD3WuxingMath.ApplyArchShape(LottoD3ArchCodes.Pair, 'F', 'T', 'G');
        Assert.Equal('F', h);
        Assert.Equal('T', t);
        Assert.Equal('T', u);
    }

    [Fact]
    public void Legacy_core_bing_yin_stays_wood()
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(2026, 12, 18));
        var d = LottoD3CoreResolver.ResolveLegacy(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        Assert.Equal('M', d.CoreWuxing);
    }
}