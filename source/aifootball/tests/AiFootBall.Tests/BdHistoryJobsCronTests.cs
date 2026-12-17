using System.Text.Json;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>开发默认 jobs.json：bd-history 多时段 Cron；finalize-prices Enabled（无库）。</summary>
public class BdHistoryJobsCronTests
{
    private static string FindJobsJson()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "AiFootBall.Api", "jobs.json");
            if (File.Exists(candidate)) return candidate;
            // 从 tests 输出目录向上到 source/aifootball
            candidate = Path.Combine(dir.FullName, "AiFootBall.Api", "jobs.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        // 本机固定开发根（隔离确认后的路径）
        var fixedPath = @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\source\aifootball\src\AiFootBall.Api\jobs.json";
        if (File.Exists(fixedPath)) return fixedPath;
        throw new FileNotFoundException("jobs.json not found from test base " + AppContext.BaseDirectory);
    }

    [Fact]
    public void Dev_JobsJson_BdHistory_MultiSlot_Cron()
    {
        var json = File.ReadAllText(FindJobsJson());
        using var doc = JsonDocument.Parse(json);
        var jobs = doc.RootElement.GetProperty("Jobs").GetProperty("Jobs");
        JsonElement? bd = null;
        JsonElement? finalize = null;
        foreach (var j in jobs.EnumerateArray())
        {
            var name = j.GetProperty("Name").GetString();
            if (name == "bd-history") bd = j;
            if (name == "finalize-prices") finalize = j;
        }
        Assert.True(bd.HasValue);
        Assert.Equal("25 1,5,9,13,17,21 * * *", bd.Value.GetProperty("Cron").GetString());
        Assert.True(bd.Value.GetProperty("Enabled").GetBoolean());

        Assert.True(finalize.HasValue);
        Assert.True(finalize.Value.GetProperty("Enabled").GetBoolean());
        Assert.Equal("*/20 * * * *", finalize.Value.GetProperty("Cron").GetString());
    }

    [Fact]
    public void SerialHcpDrawVeto_Unchanged_At_25()
    {
        Assert.Equal(25m, AiFootBall.Sources.BdSpfPickService.SerialHcpDrawVeto);
    }
}
