using System;
using System.Collections.Generic;

namespace AiFootBall.Core.Models;

/// <summary>
/// 同一出榜槽（<see cref="MilkBatchGate.SlotOf"/>）里，核对失败最多再试一次。
/// 第一次失败后要等满 20 分钟才允许这一次重试。重试仍失败则本槽不再发布。
/// 不在作业线程里空等 20 分钟。Decide 仍是纯函数，供不连库的单测使用。
/// 生产权威是 dbo.FbMilkRetryTask。<see cref="MilkSlotRetryStore"/> 只在没有注入存储时保留，
/// 数据库不可用时不得回退到它。T-60 在存储已注入时不再因 Retry 进入保存。
/// </summary>
public static class MilkSlotRetry
{
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(20);

    public enum Decision
    {
        Run,
        Wait,
        Retry,
        StopUnrefreshed
    }

    public readonly record struct State(int Failures, int RetriesUsed, bool RetryFailed, DateTime? FirstFailureAt);

    public static Decision Decide(DateTime now, State state, TimeSpan? wait = null)
    {
        var due = wait ?? Wait;
        if (state.RetriesUsed >= 1 && state.RetryFailed)
            return Decision.StopUnrefreshed;
        if (state.Failures >= 1 && state.RetriesUsed == 0)
        {
            if (state.FirstFailureAt is DateTime at && now - at >= due)
                return Decision.Retry;
            return Decision.Wait;
        }
        return Decision.Run;
    }

    public static string Message(Decision decision) => decision switch
    {
        Decision.Wait => "本轮未刷新：同一出榜槽的核对失败尚未满 20 分钟，不再发布",
        Decision.StopUnrefreshed => "本轮未刷新：同一出榜槽的核对失败已重试一次，不再发布",
        Decision.Retry => "本轮未刷新：同一出榜槽开始唯一一次核对重试",
        _ => "无"
    };
}

/// <summary>进程内槽状态。临场与固定出榜共用，避免每 10 分钟连打发布。</summary>
public static class MilkSlotRetryStore
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, MilkSlotRetry.State> Map = new();

    public static void Reset()
    {
        lock (Sync) Map.Clear();
    }

    public static MilkSlotRetry.Decision Decide(DateTime now)
    {
        lock (Sync)
        {
            Map.TryGetValue(Key(now), out var state);
            return MilkSlotRetry.Decide(now, state);
        }
    }

    public static void MarkRetryStarted(DateTime now)
    {
        lock (Sync)
        {
            var key = Key(now);
            Map.TryGetValue(key, out var state);
            Map[key] = state with { RetriesUsed = 1 };
        }
    }

    public static void RecordFailure(DateTime now)
    {
        lock (Sync)
        {
            var key = Key(now);
            Map.TryGetValue(key, out var state);
            if (state.RetriesUsed >= 1)
            {
                Map[key] = state with { Failures = state.Failures + 1, RetryFailed = true };
                return;
            }
            Map[key] = new MilkSlotRetry.State(
                Failures: state.Failures + 1,
                RetriesUsed: 0,
                RetryFailed: false,
                FirstFailureAt: state.FirstFailureAt ?? now);
        }
    }

    public static string Key(DateTime now) => MilkBatchGate.SlotOf(now).ToString("yyyy-MM-dd HH:mm");
}
