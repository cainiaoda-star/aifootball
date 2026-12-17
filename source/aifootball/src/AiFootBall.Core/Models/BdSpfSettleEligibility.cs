namespace AiFootBall.Core.Models;

/// <summary>
/// 北单 SPF 结算准入（纯函数）：把「能不能结」从 SQL 里拆出来，方便单测锁死。
/// 2026-12-17：修复 7 天硬窗口漏结 + 延期补赛套用 FbMatch 比分重复计票。
/// </summary>
public static class BdSpfSettleEligibility
{
    /// <summary>默认回溯天数。7 天会在停采/故障后永久漏结（2026-11-21 实测）；上限仍由仓储 Clamp 到 90。</summary>
    public const int DefaultLookbackDays = 30;

    /// <summary>
    /// 是否允许用北单历史开奖行结算这一注。
    /// 规则（已证实）：
    /// 1) 必须有对应期号的 FbBdHistory 比分；延期/作废（比分为 NULL）不得套用 FbMatch 或后续补赛期比分。
    /// 2) 同 MatchId+Kind 若已有其它注结算，跳过，避免延期补赛重复计入样本（PickId 582 vs 610）。
    /// </summary>
    public static bool CanSettle(
        int? historyHomeScore,
        int? historyAwayScore,
        bool sameMatchKindAlreadySettled)
    {
        if (sameMatchKindAlreadySettled) return false;
        if (historyHomeScore is null || historyAwayScore is null) return false;
        return true;
    }
}
