namespace AiFootBall.Core.Models;

/// <summary>按固定分钟间隔排下一次，间隔从当天 00:00 加偏移起算。40 分钟不能写成普通 5 段 cron。</summary>
public static class JobInterval
{
    public static DateTime Next(DateTime after, int intervalMinutes, int offsetMinutes)
    {
        if (intervalMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(intervalMinutes));
        if (offsetMinutes < 0 || offsetMinutes >= intervalMinutes)
            throw new ArgumentOutOfRangeException(nameof(offsetMinutes));

        var anchor = after.Date.AddMinutes(offsetMinutes);
        if (anchor > after) anchor = anchor.AddDays(-1);
        var elapsed = (after - anchor).TotalMinutes;
        var steps = (int)Math.Floor(elapsed / intervalMinutes) + 1;
        var next = anchor.AddMinutes(steps * intervalMinutes);
        if (next <= after) next = next.AddMinutes(intervalMinutes);
        return next;
    }
}
