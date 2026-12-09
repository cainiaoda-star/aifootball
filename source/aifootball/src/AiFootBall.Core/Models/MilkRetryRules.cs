using System;

namespace AiFootBall.Core.Models;

/// <summary>
/// 持久化重试的业务规则。生产权威是配置库里的 dbo.FbMilkRetryTask，不是进程内字典。
///
/// 可重试的只有 Outcome = milk-failed。
/// gate-skip、gate-reject（含开售前无竞彩批次、开售后仍无当日竞彩批次、no-capture-this-slot）、
/// milk-skipped、not-configured、published、unrefreshed 都不登记重试。
///
/// 同一受注日、同一 <see cref="MilkBatchGate.SlotOf"/> 只有一行。
/// 第一次可重试失败后满 20 分钟，由检查入口领取并执行一次。作业线程不空等。
/// 这一次的租约过期后，若保存尚未确认且没有后续成功轮，只允许收回同一尝试一次。
/// 再过期、或重试本身失败，状态变为 stopped，不再执行第三次。
/// </summary>
public static class MilkRetryRules
{
    public const string Pending = "pending";
    public const string Leased = "leased";
    public const string Succeeded = "succeeded";
    public const string Stopped = "stopped";
    public const string Superseded = "superseded";
    public const string Expired = "expired";

    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(30);

    public const string UnavailablePrefix = "本轮未刷新：重试状态库不可用，已停止发布";
    public const string DueNotClaimed = "本轮未刷新：到期重试只由检查入口领取，本入口不发布";
    public const string ClaimedByOther = "本轮未刷新：重试任务已被领取，本入口不发布";
    public const string LeaseLost = "本轮未刷新：重试租约已不在本领取者，停止发布";
    public const string NotInjected = "本轮未刷新：持久化重试未注入，检查入口不执行";
    public const string NoneDue = "检查入口：当前槽没有到期且可领取的重试任务";
    public const string SupersededNote = "失败轮已被后续成功轮取代，结束旧任务";
    public const string ExpiredNote = "已跨出原出榜槽，不强发旧榜";
    public const string CrossSlotLeaseNote = "跨槽且租约已过，不再执行";
    public const string SecondExpiryNote = "租约再次过期，不再执行";
    public const string RecoveredSuccessNote = "租约过期时已有后续成功轮，不重复发布";

    public static bool IsRetryable(string? outcome) => outcome == "milk-failed";

    public static string Unavailable(Exception ex)
        => UnavailablePrefix + "（" + ex.GetType().Name + ": " + ex.Message + "）";

    public enum LeaseRecovery
    {
        ReclaimSameAttempt,
        Stop,
        AlreadySucceeded
    }

    /// <summary>
    /// 租约已过期时怎么收场。laterSuccess 优先，避免把已经写下的成功榜再发一次。
    /// reclaimCount 已达 1 则停止。否则只收回同一次业务重试，不把 AttemptCount 再加一。
    /// </summary>
    public static LeaseRecovery DecideRecovery(bool laterSuccess, int reclaimCount)
    {
        if (laterSuccess) return LeaseRecovery.AlreadySucceeded;
        if (reclaimCount >= 1) return LeaseRecovery.Stop;
        return LeaseRecovery.ReclaimSameAttempt;
    }
}

/// <summary>配置库中的一行重试任务。时间字段来自调用方时钟，不取数据库的当前时间做判定。</summary>
public sealed class MilkRetryTask
{
    public long TaskId { get; set; }
    public DateTime SalesDate { get; set; }
    public DateTime SlotAt { get; set; }
    public string? SourceRunId { get; set; }
    public DateTime FailedAt { get; set; }
    public DateTime NotBefore { get; set; }
    public int AttemptCount { get; set; }
    public int ReclaimCount { get; set; }
    public string Status { get; set; } = "";
    public string? Owner { get; set; }
    public DateTime? LeaseUntil { get; set; }
    public string? ResultRunId { get; set; }
    public string? ResultNote { get; set; }
    public DateTime? FinishedAt { get; set; }
}

public readonly record struct MilkRetryFailure(
    DateTime SalesDate, DateTime SlotAt, string? SourceRunId, DateTime FailedAt);

public interface IMilkRetryStore
{
    Task<MilkRetryTask?> GetAsync(DateTime salesDate, DateTime slot, CancellationToken ct);

    Task RecordFailureAsync(MilkRetryFailure failure, CancellationToken ct);

    Task CloseFinishedAsync(DateTime now, DateTime slot, CancellationToken ct);

    Task<MilkRetryTask?> ClaimAsync(
        DateTime now, DateTime salesDate, DateTime slot, string owner, DateTime leaseUntil, CancellationToken ct);

    Task<MilkRetryTask?> RecoverExpiredLeaseAsync(
        DateTime now, DateTime salesDate, DateTime slot, string owner, DateTime leaseUntil, CancellationToken ct);

    Task<bool> TouchLeaseAsync(
        DateTime salesDate, DateTime slot, string owner, DateTime now, DateTime leaseUntil, CancellationToken ct);

    Task ConfirmAsync(long taskId, string owner, DateTime now, bool published, string? runId, string note, CancellationToken ct);
}
