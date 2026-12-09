using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public class JobFaultLogTests
{
    [Fact]
    public void Timeout_And_Failure_Name_The_Job_Source_Slot_Duration_And_Reason()
    {
        var started = new DateTime(2026, 11, 19, 8, 40, 0);
        var ended = started.AddMinutes(30).AddSeconds(5);
        var timeout = JobFaultLog.Timeout("save-recommendations", "save-recommendations", started, TimeSpan.FromMinutes(30), ended);
        Assert.Contains("作业=save-recommendations", timeout, StringComparison.Ordinal);
        Assert.Contains("来源=save-recommendations", timeout, StringComparison.Ordinal);
        Assert.Contains("出榜槽=2026-11-19 08:30", timeout, StringComparison.Ordinal);
        Assert.Contains("采集批次=超时前未取得", timeout, StringComparison.Ordinal);
        Assert.Contains("耗时=1805秒", timeout, StringComparison.Ordinal);
        Assert.Contains("上限=30分钟", timeout, StringComparison.Ordinal);
        Assert.Contains("原因=执行超过上限", timeout, StringComparison.Ordinal);
        Assert.Contains("没有跳过队名核对，没有发榜", timeout, StringComparison.Ordinal);

        var failure = JobFaultLog.Failure(
            "cards-daily", "cards", started, started.AddSeconds(12),
            new InvalidOperationException("源站拒绝", new TimeoutException("读取超时")));
        Assert.Contains("作业=cards-daily", failure, StringComparison.Ordinal);
        Assert.Contains("来源=cards", failure, StringComparison.Ordinal);
        Assert.Contains("出榜槽=2026-11-19 08:30", failure, StringComparison.Ordinal);
        Assert.Contains("耗时=12秒", failure, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException: 源站拒绝", failure, StringComparison.Ordinal);
        Assert.Contains("内部=TimeoutException: 读取超时", failure, StringComparison.Ordinal);
        Assert.DoesNotContain("name-unresolved", failure, StringComparison.Ordinal);
    }
}
