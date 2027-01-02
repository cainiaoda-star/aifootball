using System.Text.Json;
using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public class ExtraSlotPlanTests
{
    [Fact]
    public void Default_Off_Template_Matches_The_Three_Pairs_And_The_Gate()
    {
        Assert.Equal(36, MilkBatchGate.CardSlots.Length);
        Assert.Contains(new TimeOnly(8, 30), MilkBatchGate.CardSlots);
        Assert.Contains(new TimeOnly(16, 30), MilkBatchGate.CardSlots);
        Assert.Contains(new TimeOnly(20, 30), MilkBatchGate.CardSlots);

        var entries = Load();
        Assert.Empty(ExtraSlotPlan.Blockers(entries));
        Assert.All(entries, e => Assert.False(e.Enabled));
        foreach (var pair in ExtraSlotPlan.Pairs)
        {
            var slot = MilkBatchGate.SlotOf(new DateTime(2026, 11, 19).Add(pair.Save.ToTimeSpan())).TimeOfDay;
            Assert.Equal(ExpectedSlot(pair.Save), slot);
            // 19:00 落在 19:10 这一档之前，现有 40 分钟闸门不放行。补档仍默认关闭。
            Assert.Equal(pair.Collect >= TimeOnly.FromTimeSpan(slot), ExtraSlotPlan.GateAllowsPairedCapture(pair.Collect, pair.Save));
        }
        Assert.True(ExtraSlotPlan.GateStillAllowsEarlierCaptureInSameSlot());

        var saveOnly = entries.ToArray();
        saveOnly[1] = saveOnly[1] with { Enabled = true };
        var blocked = ExtraSlotPlan.Blockers(saveOnly);
        Assert.Contains(blocked, x => x.Contains("09:10/09:20", StringComparison.Ordinal));

        var root = Path.GetFullPath(Path.Combine(FitTraceTests.SourceRoot(), "src"));
        var jobs = File.ReadAllText(Path.Combine(FitTraceTests.SourceRoot(), "fixtures", "jobs.default-off.json"));
        var accept = File.ReadAllText(Path.Combine(root, "AiFootBall.SaveChain", "schema", "accept-jobs.json"));
        Assert.DoesNotContain("10 9 * * *", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("20 9 * * *", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("30 17 * * *", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("40 17 * * *", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("0 19 * * *", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("10 19 * * *", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("milk-retry-check", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("milk-retry-check", accept, StringComparison.Ordinal);
    }

    private static TimeSpan ExpectedSlot(TimeOnly save)
    {
        if (save == new TimeOnly(9, 20)) return new TimeSpan(9, 10, 0);
        if (save == new TimeOnly(17, 40)) return new TimeSpan(17, 10, 0);
        return new TimeSpan(19, 10, 0);
    }

    private static List<ExtraSlotPlan.Entry> Load()
    {
        var path = Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "schema", "extra-slots.default-off.json"));
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var list = new List<ExtraSlotPlan.Entry>();
        foreach (var pair in doc.RootElement.GetProperty("pairs").EnumerateArray())
        {
            Add(list, pair.GetProperty("collect"));
            Add(list, pair.GetProperty("save"));
        }
        return list;
    }

    private static void Add(List<ExtraSlotPlan.Entry> list, JsonElement node)
    {
        var cron = node.GetProperty("cron").GetString()!;
        var at = TimeOnly.Parse(node.GetProperty("at").GetString()!);
        var parts = cron.Split(' ');
        Assert.Equal(at.Minute, int.Parse(parts[0]));
        Assert.Equal(at.Hour, int.Parse(parts[1]));
        list.Add(new ExtraSlotPlan.Entry(
            node.GetProperty("role").GetString()!,
            at,
            node.GetProperty("enabled").GetBoolean()));
    }
}
