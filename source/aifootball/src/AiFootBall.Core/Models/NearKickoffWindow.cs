using System;

namespace AiFootBall.Core.Models;

/// <summary>
/// 临场 T-60 的时间窗：开赛前 55–85 分钟，数据早于开赛前 60 分钟算过期。
///
/// 18:00 开赛只落在大约 16:35–17:05。17:40 距 18:00 只有 20 分钟，不在这个窗口里。
/// 18:00 前的补档靠以后单独批准的 17:40 档，不靠 T-60。
/// 临场作业启用，不等于 18:00 前一定会出大奶。
/// </summary>
public static class NearKickoffWindow
{
    public const int FromMinutes = 55;
    public const int ToMinutes = 85;
    public const int FreshMinutes = 60;

    public static bool InWindow(DateTime now, DateTime kickoff)
    {
        var mins = (kickoff - now).TotalMinutes;
        return mins >= FromMinutes && mins <= ToMinutes;
    }

    public static bool IsStale(DateTime? publishedAt, DateTime kickoff)
        => publishedAt is null || publishedAt.Value < kickoff.AddMinutes(-FreshMinutes);

    /// <summary>仍在售、落在窗口里、且上一成功发布时间不够新。不读 dbo.Recommendation。</summary>
    public static bool Counts(DateTime now, DateTime kickoff, DateTime? lastSuccessPublishedAt, bool stillOnSale)
        => stillOnSale && InWindow(now, kickoff) && IsStale(lastSuccessPublishedAt, kickoff);

    /// <summary>
    /// 纯函数：Retry 即使 stale=0 也返回 true。生产作业在持久化存储已注入时不再调用它来进入保存，
    /// 那一次重试只由检查入口领取。未到 20 分钟或重试已用完则不进入保存。
    /// </summary>
    public static bool ShouldEnterSave(MilkSlotRetry.Decision decision, int stale)
    {
        if (decision is MilkSlotRetry.Decision.Wait or MilkSlotRetry.Decision.StopUnrefreshed)
            return false;
        if (decision == MilkSlotRetry.Decision.Retry)
            return true;
        return stale > 0;
    }
}
