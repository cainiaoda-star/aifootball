using System;

namespace AiFootBall.Core.Models;

/// <summary>
/// 开售后、竞彩 cap 仍停在前一日时，允许补采一次。
/// 09:00 前不打源站。源站返回 0 场竞彩时不写 CapturedAt，也不再打第二次。
/// </summary>
public static class MilkJcRecapture
{
    public static bool ShouldFetch(DateTime runAt, DateTime? cap)
    {
        if (cap is null || cap.Value.Date == runAt.Date)
            return false;
        return TimeOnly.FromDateTime(runAt) >= MilkBatchGate.SaleOpen;
    }

    public static bool ShouldWrite(int fetchedJcRows) => fetchedJcRows > 0;
}
