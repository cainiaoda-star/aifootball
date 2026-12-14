namespace AiFootBall.Core.Models;

/// <summary>
/// 北单按票结算的 MatchId / 无期号日期窗口（锁定，禁止放宽）。
/// MatchId 不得裸查全表：必须限期号（该 MatchId 的 Expect 唯一）或限本窗口日期。
/// </summary>
public static class BdTicketSettleScope
{
    /// <summary>无期号时 EndTime 日期下界相对 PlanDate 的偏移（含）。锁定 0 = 当日。</summary>
    public const int NoExpectDateOffsetFrom = 0;

    /// <summary>无期号时 EndTime 日期上界相对 PlanDate 的偏移（含）。锁定 1 = 次日（北单跨夜）。</summary>
    public const int NoExpectDateOffsetTo = 1;

    public static DateTime DateFrom(DateTime planDate)
        => planDate.Date.AddDays(NoExpectDateOffsetFrom);

    public static DateTime DateTo(DateTime planDate)
        => planDate.Date.AddDays(NoExpectDateOffsetTo);
}
