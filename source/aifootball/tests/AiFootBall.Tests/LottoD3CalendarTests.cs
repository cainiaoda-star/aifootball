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

    [Theory]
    [InlineData('M', 'W', LottoD3GanZhiRelations.EarthGeneratesHeaven)] // 甲子：子水生甲
    [InlineData('G', 'M', LottoD3GanZhiRelations.HeavenConquersEarth)] // 庚寅：金克木
    [InlineData('T', 'T', LottoD3GanZhiRelations.Same)]
    [InlineData('F', 'M', LottoD3GanZhiRelations.EarthGeneratesHeaven)] // 丁卯：卯木生丁
    [InlineData('T', 'F', LottoD3GanZhiRelations.EarthGeneratesHeaven)] // 己巳：巳火生己
    public void Gan_zhi_relation_labels_match_sheng_ke(char ganWx, char zhiWx, string expected) =>
        Assert.Equal(expected, LottoD3CoreResolver.ResolveGanZhiRelation(ganWx, zhiWx));

    [Fact]
    public void From_digits_with_day_core_sets_draw_form_and_gan_zhi_rel()
    {
        var snap = LottoD3DrawMetrics.FromDigitsWithDayCore(2, 9, 0, new DateOnly(2026, 12, 19));
        Assert.Equal("组六", snap.DrawForm);
        Assert.Equal(LottoD3GanZhiRelations.EarthGeneratesHeaven, snap.GanZhiRel);
        Assert.Equal('F', snap.DayCoreWuxing);
    }

    [Fact]
    public void Core_resolver_gan_zhi_sheng_ke_same_priority()
    {
        // 甲子：子水生甲木 → 木核
        var jiazi = LottoD3CoreResolver.Resolve('T', 'M', 'W');
        Assert.Equal('M', jiazi.CoreWuxing);
        Assert.Equal('T', jiazi.InfluenceWuxing);

        // 庚寅：金克木 → 金核
        var gengyin = LottoD3CoreResolver.Resolve('F', 'G', 'M');
        Assert.Equal('G', gengyin.CoreWuxing);
        Assert.Equal('M', gengyin.InfluenceWuxing);

        // 戊辰示范日 19 号：金/土/土 → 同属土，日尾金不走火土短路
        var wuchen = LottoD3CoreResolver.Resolve('G', 'T', 'T');
        Assert.Equal('T', wuchen.CoreWuxing);

        // 7 号戊辰：火/土/土 → PDF 火土短路先于干支同属
        var wuchenDay7 = LottoD3CoreResolver.Resolve('F', 'T', 'T');
        Assert.Equal('F', wuchenDay7.CoreWuxing);
        Assert.Equal('T', wuchenDay7.InfluenceWuxing);
        Assert.Contains("火土同现", wuchenDay7.Reason);

        // 丁卯：卯木生丁火 → 火核
        var dingmao = LottoD3CoreResolver.Resolve('M', 'F', 'M');
        Assert.Equal('F', dingmao.CoreWuxing);
        Assert.Equal('G', dingmao.InfluenceWuxing);

        // 己巳：巳火生己土 → 土核
        var jisi = LottoD3CoreResolver.Resolve('T', 'T', 'F');
        Assert.Equal('T', jisi.CoreWuxing);
        Assert.Equal('W', jisi.InfluenceWuxing);
    }

    [Fact]
    public void Core_resolver_triple_same_earth_on_calendar()
    {
        // 己丑：干支同属土，日尾亦为土 → 土核，影响取相生链
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(2026, 1, 15));
        var d = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        Assert.Equal('T', d.CoreWuxing);
        Assert.Equal('G', d.InfluenceWuxing);
    }

    [Theory]
    [InlineData(2026, 12, 19, 'F', 'G')] // 丁卯
    [InlineData(2023, 9, 7, 'F', 'T')] // 7 号戊辰：火/土/土
    public void Teaching_days_resolve_core_on_calendar(int y, int m, int d, char core, char influence)
    {
        var cal = LottoD3SolarCalendar.Compute(new DateOnly(y, m, d));
        var r = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        Assert.Equal(core, r.CoreWuxing);
        Assert.Equal(influence, r.InfluenceWuxing);
    }

    [Fact]
    public void Jiazi_anchor_core_is_wood_from_water_generates_wood()
    {
        var cal = LottoD3SolarCalendar.Compute(LottoD3SolarCalendar.JiaZiAnchor);
        var r = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3);
        Assert.Equal('M', r.CoreWuxing);
        Assert.Equal('T', r.InfluenceWuxing);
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