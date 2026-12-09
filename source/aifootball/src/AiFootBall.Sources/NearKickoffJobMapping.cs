using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>
/// 临场重算作业记账：按结构化 Outcome/Verdict 分跳过 / 拒绝 / 其它失败，
/// 不得把非发布一律压成「批次闸未放行 FAILED」。
/// </summary>
public static class NearKickoffJobMapping
{
    public static CollectionResult ToCollectionResult(NearKickoffRefreshResult r)
    {
        if (r.Outcome == "unrefreshed")
            return CollectionResult.Fail(0, r.Message);

        if (r.Stale <= 0 && r.Outcome is "idle" or "no-stale")
            return CollectionResult.Ok(0, "临场重算：没有需要重算的场次");

        if (r.Published)
            return CollectionResult.Ok(r.Saved,
                "本轮已刷新；" + $"临场重算：{r.Stale} 场临近开赛但成功大奶早于赛前 60 分钟，已重算并保存 {r.Saved} 场"
                + (r.RunId is not null ? $"；RunId={r.RunId}" : "")
                + "。18:00 前的补档不靠本窗口，17:40 不在 55–85 分钟内。");

        var boardNote = r.BoardPublishedAt is DateTime at
            ? $"；当前榜面发布时间 {at:yyyy-MM-dd HH:mm:ss}"
            : (r.BoardStatusError is not null
                ? $"；榜面状态读取失败（未伪造时间）：{r.BoardStatusError}"
                : "");
        var detail = $"本轮未刷新；临场重算未发布[{r.Outcome}/{r.Verdict}] {r.Message}"
                     + (string.IsNullOrWhiteSpace(r.RunId) ? "；RunId=无 RunId" : $"；RunId={r.RunId}")
                     + $"；待重算 {r.Stale} 场{boardNote}";

        if (r.Outcome is "gate-skip" || r.Verdict == "cross-day-skip")
            return CollectionResult.Skipped("本轮未刷新；" + detail);

        // gate-reject / milk-skipped / milk-failed / not-configured：FAILED，文案保留真实 outcome
        return CollectionResult.Fail(0, detail);
    }
}
