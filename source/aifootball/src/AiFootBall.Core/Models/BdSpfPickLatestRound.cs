namespace AiFootBall.Core.Models;

/// <summary>北单当日多轮落库时，只保留 CreatedAt 最新一整轮（与竞彩最新 success 轮口径对齐）。</summary>
public static class BdSpfPickLatestRound
{
    public static IReadOnlyList<T> KeepLatestCreatedAtRound<T>(IReadOnlyList<T> rows, Func<T, DateTime?> createdAtSelector)
    {
        if (rows.Count == 0) return rows;
        DateTime? latest = null;
        foreach (var r in rows)
        {
            var ca = createdAtSelector(r);
            if (ca is null) continue;
            if (latest is null || ca > latest) latest = ca;
        }
        if (latest is null) return rows;
        var cutoff = latest.Value;
        return rows.Where(r => createdAtSelector(r) == cutoff).ToList();
    }
}