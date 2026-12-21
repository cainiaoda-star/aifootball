namespace AiFootBall.Core.Models;

/// <summary>
/// 竞彩大奶榜面选轮（展示层契约，2026-12-21）。
/// 整轮读取：同一 <see cref="PublishedRunId"/> 下的全部行，禁止按场次取 MAX(PickId) 拼凑。
/// 生产库口径与 <c>MilkPickRepository.PublishedRunSql</c> 一致：受注日最新 <c>Status=success</c> 轮。
/// </summary>
public static class MilkPublishedBoardSelection
{
    public sealed record PublishedRunCandidate(
        string RunId,
        string Status,
        DateTime StartedAt,
        DateTime CreatedAt);

    /// <summary>与库内 <c>ORDER BY r.StartedAt DESC, rd.RunId DESC</c> 同序（推荐 / GetDayAsync）。</summary>
    public static string? SelectLatestSuccessByStartedAt(IEnumerable<PublishedRunCandidate> runs) =>
        runs
            .Where(r => string.Equals(r.Status, "success", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.StartedAt)
            .ThenByDescending(r => r.RunId, StringComparer.Ordinal)
            .Select(r => r.RunId)
            .FirstOrDefault();

    /// <summary>Skye 文案「MAX(CreatedAt) 对应 RunId」的等价选轮（展示层单测用；改 SQL 前先在报告里对齐）。</summary>
    public static string? SelectLatestSuccessByCreatedAt(IEnumerable<PublishedRunCandidate> runs) =>
        runs
            .Where(r => string.Equals(r.Status, "success", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.RunId, StringComparer.Ordinal)
            .Select(r => r.RunId)
            .FirstOrDefault();

    public static bool HasPerMatchStitch(IEnumerable<string?> runIds)
    {
        var distinct = runIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Count();
        return distinct > 1;
    }

    public static IReadOnlyList<T> KeepOnlyRun<T>(
        IEnumerable<T> rows,
        string? publishedRunId,
        Func<T, string?> runId)
    {
        if (string.IsNullOrWhiteSpace(publishedRunId)) return Array.Empty<T>();
        return rows
            .Where(r => string.Equals(runId(r), publishedRunId, StringComparison.Ordinal))
            .ToList();
    }
}