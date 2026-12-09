using System.Text.Json;
using AiFootBall.Core.Models;

namespace AiFootBall.SaveChain;

/// <summary>
/// 读 schema\extra-slots.default-off.json，核结构、成对启停和现有闸门纯函数。
/// 不写 jobs.json，不启动调度。stdout 第一行标明这是静态验证。
/// </summary>
public static class ExtraSlotAccept
{
    public static int Run()
    {
        Console.WriteLine("STATIC 额外时段只核模板和闸门纯函数，不是真实调度验收");
        var path = Path.Combine(AppContext.BaseDirectory, "schema", "extra-slots.default-off.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var entries = new List<ExtraSlotPlan.Entry>();
        var allOff = true;
        foreach (var pair in doc.RootElement.GetProperty("pairs").EnumerateArray())
        {
            foreach (var side in new[] { "collect", "save" })
            {
                var node = pair.GetProperty(side);
                var at = TimeOnly.Parse(node.GetProperty("at").GetString()!);
                var enabled = node.GetProperty("enabled").GetBoolean();
                var role = node.GetProperty("role").GetString() ?? "";
                if (enabled) allOff = false;
                entries.Add(new ExtraSlotPlan.Entry(role, at, enabled));
                Console.WriteLine("PAIR " + role + " " + at.ToString("HH:mm")
                    + " enabled=" + (enabled ? "true" : "false"));
            }
        }

        if (!allOff)
        {
            Console.WriteLine("SLOT-PLAN default-on");
            return 4;
        }
        Console.WriteLine("SLOT-PLAN default-off");
        var blockers = ExtraSlotPlan.Blockers(entries);
        if (blockers.Count != 0)
        {
            Console.WriteLine("SLOT-PLAN default-blocked " + string.Join("|", blockers));
            return 4;
        }
        Console.WriteLine("SLOT-PLAN paired-off");

        var saveOnly = entries.ToArray();
        saveOnly[1] = saveOnly[1] with { Enabled = true };
        var blocked = ExtraSlotPlan.Blockers(saveOnly);
        if (blocked.Count == 0 || !blocked.Any(x => x.Contains("必须成对启停", StringComparison.Ordinal)))
        {
            Console.WriteLine("SLOT-PLAN save-only-open");
            return 4;
        }
        Console.WriteLine("SLOT-PLAN save-only-blocked");

        foreach (var pair in ExtraSlotPlan.Pairs)
        {
            if (!ExtraSlotPlan.GateAllowsPairedCapture(pair.Collect, pair.Save))
            {
                Console.WriteLine("SLOT-PLAN gate-reject " + pair.Collect.ToString("HH:mm"));
                return 4;
            }
        }
        if (!ExtraSlotPlan.GateStillAllowsEarlierCaptureInSameSlot())
        {
            Console.WriteLine("SLOT-PLAN earlier-capture-rejected");
            return 4;
        }

        var slots = string.Join(",", MilkBatchGate.CardSlots.Select(x => x.ToString("HH:mm")));
        if (slots != "08:30,11:30,16:30,20:30")
        {
            Console.WriteLine("SLOT-PLAN slots-changed " + slots);
            return 4;
        }
        Console.WriteLine("SLOT-PLAN gate-compatible slots=" + slots);
        Console.WriteLine("SLOT-PLAN not-real-schedule");
        return 0;
    }
}
