using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public class LottoD3WuxingMathTests
{
    [Theory]
    [InlineData(0, 'T')]
    [InlineData(5, 'T')]
    [InlineData(1, 'W')]
    [InlineData(9, 'G')]
    public void Digit_wuxing_matches_pdf(int digit, char expected)
    {
        Assert.Equal(expected, LottoD3WuxingMath.DigitWuxing(digit));
    }

    [Fact]
    public void Sheng_chain_starts_at_core()
    {
        var chain = LottoD3WuxingMath.BuildShengChain('F');
        Assert.Equal('F', chain[0]);
        Assert.Equal('T', chain[1]);
        Assert.Equal('G', chain[2]);
        Assert.Equal('W', chain[3]);
        Assert.Equal('M', chain[4]);
    }

    [Fact]
    public void Rank_path_864_on_bingyin_fire_core_matches_skye()
    {
        var day = new DateOnly(2026, 12, 18);
        var cal = LottoD3SolarCalendar.Compute(day);
        Assert.Equal('丙', cal.Gan);
        Assert.Equal('寅', cal.Zhi);
        var core = LottoD3CoreResolver.Resolve(cal.DayWuxing1, cal.DayWuxing2, cal.DayWuxing3).CoreWuxing;
        Assert.Equal('F', core);

        var chainZh = string.Join("", Array.ConvertAll(
            LottoD3WuxingMath.BuildShengChain('F'), LottoD3WuxingMath.WuxingLetterToZh));
        Assert.Equal("火土金水木", chainZh);

        Assert.Equal("543", LottoD3WuxingMath.FormatRankPath(8, 6, 4, 'F'));
        var snap = LottoD3DrawMetrics.FromDigitsWithDayCore(8, 6, 4, day);
        Assert.Equal("543", snap.RankPath);
    }

    [Fact]
    public void Expand_direct_respects_wuxing_digit_map()
    {
        var list = LottoD3WuxingMath.ExpandDirect('W', 'W', 'W', maxCount: 8);
        Assert.All(list, t => Assert.True(t.H is 1 or 6 && t.T is 1 or 6 && t.U is 1 or 6));
        Assert.Equal(8, list.Count);
    }

    [Fact]
    public void Draw_metrics_form_code()
    {
        var snap = LottoD3DrawMetrics.FromDigits(8, 8, 3);
        Assert.Equal(LottoD3FormCodes.Group3, snap.FormCode);
        Assert.Equal("组三", snap.DrawForm);
        Assert.Equal('M', snap.WxT);
    }

    [Theory]
    [InlineData(8, 8, 8, "豹子")]
    [InlineData(1, 2, 3, "组六")]
    [InlineData(5, 5, 1, "组三")]
    public void Draw_form_zh_from_red_digits(int h, int t, int u, string expected)
    {
        Assert.Equal(expected, LottoD3WuxingMath.FormatDrawFormZh(h, t, u));
        Assert.Equal(expected, LottoD3DrawMetrics.FromDigits(h, t, u).DrawForm);
    }

    [Theory]
    [InlineData(0, 'T')]
    [InlineData(4, 'G')]
    [InlineData(3, 'M')]
    public void Draw_wuxing_zh_triple(int digit, char wx)
    {
        var zh = LottoD3WuxingMath.WuxingLetterToZh(wx);
        Assert.Equal(LottoD3WuxingMath.DigitWuxing(digit), wx);
        Assert.False(string.IsNullOrEmpty(zh));
    }

    [Fact]
    public void Core_relation_definitions_cover_cycle()
    {
        foreach (var core in new[] { 'W', 'M', 'F', 'T', 'G' })
        {
            var digit = LottoD3WuxingMath.DigitWuxing(0);
            _ = LottoD3WuxingMath.RelationToDayCore(digit, core);
        }
        Assert.Equal(LottoD3CoreRelation.Same, LottoD3WuxingMath.RelationToDayCore('G', 'G'));
        Assert.Equal(LottoD3CoreRelation.CoreConquersDigit, LottoD3WuxingMath.RelationToDayCore('M', 'G'));
        Assert.Equal(LottoD3CoreRelation.DigitGeneratesCore, LottoD3WuxingMath.RelationToDayCore('T', 'G'));
        Assert.Equal(LottoD3CoreRelation.CoreGeneratesDigit, LottoD3WuxingMath.RelationToDayCore('W', 'G'));
        Assert.Equal(LottoD3CoreRelation.DigitConquersCore, LottoD3WuxingMath.RelationToDayCore('F', 'G'));
    }

    /// <summary>Skye 样例：开奖 304、核金 → 木土金，主克/被生/相同（核心视角；百位木为核克木=主克，非口误「被克」）。</summary>
    [Fact]
    public void Sample_304_style_reverse_inference_with_core_gold()
    {
        var snap = LottoD3DrawMetrics.FromDigits(3, 0, 4);
        snap = LottoD3DrawMetrics.WithDayCore(snap, 'G');

        Assert.Equal("木土金", snap.DrawWuxingZh);
        Assert.Equal('G', snap.DayCoreWuxing);
        Assert.Equal("主克/被生/相同", snap.CoreRelPath);
        Assert.Equal("组六", snap.DrawForm);
    }

    [Fact]
    public void Direct_triple_uses_first_three_reds_when_csv_has_six()
    {
        var d = new LotteryDrawRecord { Reds = [3, 0, 4, 1, 4, 5] };
        Assert.True(LottoD3DrawBackfillService.TryGetDirectTriple(d, out var h, out var t, out var u));
        Assert.Equal((3, 0, 4), (h, t, u));
    }
}