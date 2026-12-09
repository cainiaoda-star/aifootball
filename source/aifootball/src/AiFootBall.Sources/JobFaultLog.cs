using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>
/// 作业超时和异常写进 SyncLog.Message 的那一行。
/// 作业名、来源（作业类型，同 SyncLog.Source）、时钟上的出榜槽、耗时、上限和原因都在这一行里。
/// 采集批次要等作业返回才有；超时发生在返回之前，这里写明「未取得」，不编一个批次号。
/// 这行只说明本次执行被中止。它不登记重试，不跳过队名核对，也不发榜。
/// </summary>
public static class JobFaultLog
{
    public static string Timeout(string jobName, string jobType, DateTime startedAt, TimeSpan limit, DateTime endedAt)
    {
        var elapsed = Elapsed(startedAt, endedAt);
        var slot = MilkBatchGate.SlotOf(startedAt);
        return "作业=" + jobName
            + "；来源=" + jobType
            + "；出榜槽=" + slot.ToString("yyyy-MM-dd HH:mm")
            + "；采集批次=超时前未取得"
            + "；耗时=" + elapsed
            + "；上限=" + limit.TotalMinutes.ToString("0") + "分钟"
            + "；原因=执行超过上限，已中止；没有跳过队名核对，没有发榜";
    }

    public static string Failure(string jobName, string jobType, DateTime startedAt, DateTime endedAt, Exception ex)
    {
        var elapsed = Elapsed(startedAt, endedAt);
        var slot = MilkBatchGate.SlotOf(startedAt);
        return "作业=" + jobName
            + "；来源=" + jobType
            + "；出榜槽=" + slot.ToString("yyyy-MM-dd HH:mm")
            + "；采集批次=异常前未取得"
            + "；耗时=" + elapsed
            + "；原因=" + Reason(ex)
            + "；位置=" + FirstFrame(ex);
    }

    private static string Elapsed(DateTime startedAt, DateTime endedAt)
    {
        var span = endedAt - startedAt;
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return ((int)span.TotalSeconds).ToString() + "秒";
    }

    private static string Reason(Exception ex)
    {
        var text = ex.GetType().Name + ": " + ex.Message;
        if (ex.InnerException is not null)
            text += "；内部=" + ex.InnerException.GetType().Name + ": " + ex.InnerException.Message;
        return text;
    }

    private static string FirstFrame(Exception ex)
    {
        if (string.IsNullOrWhiteSpace(ex.StackTrace)) return "无堆栈";
        var line = ex.StackTrace.Split('\n')[0].Trim();
        return line.Length == 0 ? "无堆栈" : line;
    }
}
