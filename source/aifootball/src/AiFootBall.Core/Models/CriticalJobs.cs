namespace AiFootBall.Core.Models;

/// <summary>默认开启但被覆盖层关闭的关键采集/落库作业（P0-1）。</summary>
public static class CriticalJobs
{
    public static readonly string[] Names =
    [
        "odds-sample",
        "water-sample",
        "odds-backfill",
        "save-recommendations",
        "settle-recommendations",
        "settle-hourly",
        "daily-review",
        "turn-guard",
        "bd-history",
        "bd-spf-pick",
        "bd-spf-settle",
        "finalize-prices",
        "jc-odds-sample"
    ];

    /// <summary>
    /// 返回「jobs.json 默认 Enabled=true 且 job-schedules 覆盖为 false」的作业名。
    /// 覆盖层未提及的作业视为仍按默认。
    /// </summary>
    public static IReadOnlyList<string> Evaluate(
        IEnumerable<(string Name, bool Enabled)> defaults,
        IEnumerable<(string Name, bool Enabled)> overrides)
    {
        var def = defaults.ToDictionary(x => x.Name, x => x.Enabled, StringComparer.OrdinalIgnoreCase);
        var over = overrides.ToDictionary(x => x.Name, x => x.Enabled, StringComparer.OrdinalIgnoreCase);
        var disabled = new List<string>();
        foreach (var name in Names)
        {
            if (!def.TryGetValue(name, out var defOn) || !defOn) continue;
            if (over.TryGetValue(name, out var overOn) && !overOn)
                disabled.Add(name);
        }
        return disabled;
    }
}