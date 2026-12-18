using AiFootBall.Core.Models.LottoD3;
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
        Assert.Equal('M', snap.WxT);
    }
}