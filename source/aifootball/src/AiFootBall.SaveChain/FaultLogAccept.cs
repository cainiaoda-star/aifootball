using AiFootBall.Sources;

namespace AiFootBall.SaveChain;

/// <summary>
/// 执行 JobFaultLog 的超时和异常路径，核对定位字段。
/// 不挂起作业、不杀进程、不制造真实超时。stdout 写明演练未测。
/// </summary>
public static class FaultLogAccept
{
    public static int Run()
    {
        var started = new DateTime(2026, 11, 19, 8, 40, 0);
        var timeout = JobFaultLog.Timeout(
            "save-recommendations",
            "save-recommendations",
            started,
            TimeSpan.FromMinutes(30),
            started.AddMinutes(30).AddSeconds(5));
        Exception caught;
        try
        {
            throw new InvalidOperationException("源站拒绝", new TimeoutException("读取超时"));
        }
        catch (Exception ex)
        {
            caught = ex;
        }
        var failure = JobFaultLog.Failure(
            "save-recommendations",
            "save-recommendations",
            started,
            started.AddSeconds(12),
            caught);
        Console.WriteLine("FAULT-TIMEOUT " + timeout);
        Console.WriteLine("FAULT-FAILURE " + failure);
        Console.WriteLine("FAULT-DRILL 未测");
        if (!Has(timeout,
                "作业=",
                "来源=save-recommendations",
                "出榜槽=2026-11-19 08:30",
                "采集批次=超时前未取得",
                "耗时=1805秒",
                "上限=30分钟",
                "没有跳过队名核对，没有发榜"))
            return 4;
        if (!Has(failure,
                "作业=",
                "来源=save-recommendations",
                "出榜槽=2026-11-19 08:30",
                "采集批次=异常前未取得",
                "耗时=",
                "InvalidOperationException",
                "TimeoutException",
                "位置="))
            return 4;
        if (failure.Contains("无堆栈", StringComparison.Ordinal))
            return 4;
        return 0;
    }

    private static bool Has(string text, params string[] parts)
    {
        foreach (var part in parts)
        {
            if (!text.Contains(part, StringComparison.Ordinal))
            {
                Console.WriteLine("FAULT-MISSING " + part);
                return false;
            }
        }
        return true;
    }
}
