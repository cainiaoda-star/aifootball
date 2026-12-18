namespace AiFootBall.Core.Models.LottoD3;

/// <summary>阳历万年历：日干支 + 三五行槽位（无农历闰月，按开奖日阳历）。</summary>
public static class LottoD3SolarCalendar
{
    private static readonly DateOnly JiaZiAnchor = new(1924, 2, 5);

    private static readonly char[] Gan = ['甲', '乙', '丙', '丁', '戊', '己', '庚', '辛', '壬', '癸'];
    private static readonly char[] Zhi = ['子', '丑', '寅', '卯', '辰', '巳', '午', '未', '申', '酉', '戌', '亥'];

    public sealed record DayCalendar(
        DateOnly DrawDate,
        int SolarDay,
        char DayTailWuxing,
        char Gan,
        char Zhi,
        char GanWuxing,
        char ZhiWuxing,
        char DayWuxing1,
        char DayWuxing2,
        char DayWuxing3);

    public static DayCalendar Compute(DateOnly drawDate)
    {
        var days = drawDate.DayNumber - JiaZiAnchor.DayNumber;
        var gan = Gan[Mod(days, 10)];
        var zhi = Zhi[Mod(days, 12)];
        var tailWx = LottoD3WuxingMath.DayTailWuxing(drawDate.Day);
        var ganWx = GanToWuxing(gan);
        var zhiWx = ZhiToWuxing(zhi);
        return new DayCalendar(
            drawDate,
            drawDate.Day,
            tailWx,
            gan,
            zhi,
            ganWx,
            zhiWx,
            tailWx,
            ganWx,
            zhiWx);
    }

    public static char GanToWuxing(char gan) => gan switch
    {
        '甲' or '乙' => 'M',
        '丙' or '丁' => 'F',
        '戊' or '己' => 'T',
        '庚' or '辛' => 'G',
        _ => 'W'
    };

    public static char ZhiToWuxing(char zhi) => zhi switch
    {
        '寅' or '卯' => 'M',
        '巳' or '午' => 'F',
        '申' or '酉' => 'G',
        '亥' or '子' => 'W',
        _ => 'T'
    };

    private static int Mod(int a, int m)
    {
        var r = a % m;
        return r < 0 ? r + m : r;
    }
}