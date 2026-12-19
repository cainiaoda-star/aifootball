namespace AiFootBall.Core.Models.LottoD3;

/// <summary>三位开奖号 → DrawExt 指标（回填作业用）。</summary>
public static class LottoD3DrawMetrics
{
    public sealed record DrawExtSnapshot(
        string FormCode,
        string WuxingArchCode,
        char WxH, char WxT, char WxU,
        byte SumValue, byte SumTail, byte Span,
        byte OddCount, byte BigCount,
        byte Road0, byte Road1, byte Road2,
        string DrawWuxingZh,
        char? DayCoreWuxing = null,
        string? CoreRelPath = null);

    public static DrawExtSnapshot FromDigits(int h, int t, int u)
    {
        var digits = new[] { h, t, u };
        foreach (var d in digits)
            if (d is < 0 or > 9) throw new ArgumentOutOfRangeException(nameof(digits), "数字须 0–9");

        var wx = new[] { LottoD3WuxingMath.DigitWuxing(h), LottoD3WuxingMath.DigitWuxing(t), LottoD3WuxingMath.DigitWuxing(u) };
        var sum = (byte)digits.Sum();
        var span = (byte)(digits.Max() - digits.Min());
        var odd = (byte)digits.Count(x => x % 2 == 1);
        var big = (byte)digits.Count(x => x >= 5);
        var r0 = (byte)digits.Count(x => x % 3 == 0);
        var r1 = (byte)digits.Count(x => x % 3 == 1);
        var r2 = (byte)digits.Count(x => x % 3 == 2);

        return new DrawExtSnapshot(
            LottoD3WuxingMath.FormCodeFromDigits(h, t, u),
            LottoD3WuxingMath.WuxingArch(wx),
            wx[0], wx[1], wx[2],
            sum, (byte)(sum % 10), span,
            odd, big, r0, r1, r2,
            LottoD3WuxingMath.FormatDrawWuxingZh(wx[0], wx[1], wx[2]));
    }

    /// <summary>叠当日核心五行，写入三位相对核的关系路径。</summary>
    public static DrawExtSnapshot WithDayCore(DrawExtSnapshot snap, char dayCoreWuxing) =>
        snap with
        {
            DayCoreWuxing = dayCoreWuxing,
            CoreRelPath = LottoD3WuxingMath.FormatCoreRelationPath(snap.WxH, snap.WxT, snap.WxU, dayCoreWuxing)
        };

    public static DrawExtSnapshot FromDigitsWithDayCore(int h, int t, int u, DateOnly drawDate)
    {
        var snap = FromDigits(h, t, u);
        var core = LottoD3WuxingMath.ResolveDayCoreWuxing(drawDate);
        return WithDayCore(snap, core);
    }
}