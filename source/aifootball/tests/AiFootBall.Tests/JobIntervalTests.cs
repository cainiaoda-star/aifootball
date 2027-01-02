using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public class JobIntervalTests
{
    [Fact]
    public void Forty_Minute_Grid_Is_Not_A_Twenty_Minute_Cron()
    {
        var after = new DateTime(2027, 1, 2, 17, 51, 0);
        Assert.Equal(new DateTime(2027, 1, 2, 18, 0, 0), JobInterval.Next(after, 40, 0));
        Assert.Equal(new DateTime(2027, 1, 2, 18, 30, 0), JobInterval.Next(after, 40, 30));
        Assert.Equal(new DateTime(2027, 1, 2, 18, 40, 0), JobInterval.Next(new DateTime(2027, 1, 2, 18, 0, 0), 40, 0));
        Assert.Equal(new DateTime(2027, 1, 3, 0, 0, 0), JobInterval.Next(new DateTime(2027, 1, 2, 23, 20, 0), 40, 0));
        Assert.Equal(new DateTime(2027, 1, 2, 0, 30, 0), JobInterval.Next(new DateTime(2027, 1, 2, 0, 0, 0), 40, 30));
    }

    [Fact]
    public void Production_Jobs_Publish_Every_Forty_Minutes()
    {
        var root = FitTraceTests.SourceRoot();
        var jobs = File.ReadAllText(Path.Combine(root, "src", "AiFootBall.Api", "jobs.json"));
        Assert.Contains("\"Name\": \"save-recommendations\"", jobs, StringComparison.Ordinal);
        Assert.Contains("\"Name\": \"save-steady-picks\"", jobs, StringComparison.Ordinal);
        Assert.Contains("\"IntervalMinutes\": 40", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("40 8,11,16,20", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("50 8,11,16,20", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("milk-retry-check", jobs, StringComparison.Ordinal);
        var scheduler = File.ReadAllText(Path.Combine(root, "src", "AiFootBall.Sources", "JobScheduler.cs"));
        Assert.Contains("RecollectDailyCardsAsync", scheduler, StringComparison.Ordinal);
        Assert.Contains("MilkBatchGate.DailyTask", scheduler, StringComparison.Ordinal);
        Assert.Contains("稳胆保存失败，重跑一次", scheduler, StringComparison.Ordinal);
    }
}
