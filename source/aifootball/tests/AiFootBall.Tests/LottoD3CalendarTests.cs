using AiFootBall.Core.Models.LottoD3;
using Xunit;

namespace AiFootBall.Tests;

public class LottoD3CalendarTests
{
    [Fact]
    public void Anchor_day_is_jiazi()
    {
        var cal = LottoD3SolarCalendar.Compute(LottoD3SolarCalendar.JiaZiAnchor);
        Assert.Equal('甲', cal.Gan);
        Assert.Equal('子', cal.Zhi);
    }

    [Theory]
    [InlineData(2024, 1, 1, '甲', '子')]
    [InlineData(2026, 12, 17, '乙', '丑')]
    [InlineData(2026, 12, 18, '丙', '寅')]
    [InlineData(2026, 12, 19, '丁', '卯')]
    public void Known_solar_days_match_almanac(int y, int m, int d, char gan, char zhi)
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(y, m, d));
        Assert.Equal(gan, cal.Gan);
        Assert.Equal(zhi, cal.Zhi);
    }

    [Fact]
    public void Three_slots_are_tail_gan_zhi_wuxing()
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(2026, 12, 18));
        Assert.Equal('丙', cal.Gan);
        Assert.Equal('寅', cal.Zhi);
        Assert.Equal(LottoD3WuxingMath.DayTailWuxing(18), cal.DayWuxing1);
        Assert.Equal(cal.GanWuxing, cal.DayWuxing2);
        Assert.Equal(cal.ZhiWuxing, cal.DayWuxing3);
    }

    [Fact]
    public void Core_resolver_water_fire_case()
    {
        var d = LottoD3CoreResolver.Resolve('W', 'F', 'T');
        Assert.Equal('W', d.CoreWuxing);
        Assert.Equal('F', d.InfluenceWuxing);
    }

    [Fact]
    public void Core_resolver_bing_yin_day_20261218_is_fire()
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(2026, 12, 18));
        Assert.Equal('丙', cal.Gan);
        Assert.Equal('寅', cal.Zhi);
        var d = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        Assert.Equal('F', d.CoreWuxing);
        Assert.Equal('G', d.InfluenceWuxing);
        Assert.Contains("相生", d.Reason);
    }

    [Fact]
    public void History_mode_rotates_after_many_direct()
    {
        var modes = Enumerable.Repeat(LottoD3AdjustModes.DirectCtrl, 4).Cast<string?>().ToList();
        var m = LottoD3HistoryDecision.DecideMode(modes);
        Assert.Equal(LottoD3AdjustModes.ShengKe, m.ModeCode);
    }

    [Fact]
    public void Planner_produces_primary_candidate()
    {
        var plan = LottoD3PipelinePlanner.Build(new DateOnly(2026, 12, 18), [], [], null);
        Assert.NotEmpty(plan.Candidates);
        Assert.Contains(plan.Candidates, c => c.Primary);
    }
}