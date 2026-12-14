namespace AiFootBall.Core.Models;

/// <summary>
/// 北单按票结算的 MatchId / 无期号日期窗口（锁定，禁止放宽）。
/// MatchId 不得裸查全表：必须再限本票期号（窗口内 Expect 唯一）或本票日期窗口；
/// 全局唯一 Expect 但落在本票窗口外 → 不得结算。
/// </summary>
public static class BdTicketSettleScope
{
    /// <summary>无期号时 EndTime 日期下界相对 PlanDate 的偏移（含）。用户已确认：0 = 当日。锁测保持。</summary>
    public const int NoExpectDateOffsetFrom = 0;

    /// <summary>无期号时 EndTime 日期上界相对 PlanDate 的偏移（含）。用户已确认：1 = 次日（北单跨夜）。锁测保持。</summary>
    public const int NoExpectDateOffsetTo = 1;

    public static DateTime DateFrom(DateTime planDate)
        => planDate.Date.AddDays(NoExpectDateOffsetFrom);

    public static DateTime DateTo(DateTime planDate)
        => planDate.Date.AddDays(NoExpectDateOffsetTo);
}
