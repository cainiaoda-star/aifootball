namespace AiFootBall.Core.Models;

/// <summary>
/// 北单当日多轮落库时，保留「最新一次保存」的全部行（steady + reverse）。
/// 同一次 <see cref="Data.BdSpfPickRepository.SaveDayAsync"/> 逐行 INSERT 时各行
/// <c>CreatedAt</c> 可能相差 1 秒（DATETIME2(0) + 默认 SYSDATETIME）；读取侧从最大时间戳
/// 向前合并相邻 ≤1 秒的落库时刻，避免把同一轮拆开。更早一轮（如相隔数小时）不合并。
/// </summary>
public static class BdSpfPickLatestRound
{
    /// <summary>
    /// 库内实测：同一 PickDate 下相邻 distinct CreatedAt 间隔仅 1 秒（2026-11-21）与 32409 秒（2026-12-19 两轮），
    /// 故从最新时间戳起只合并间隔 ≤1 秒的相邻戳。
    /// </summary>
    public const int MaxIntraSaveCreatedAtGapSeconds = 1;

    public static IReadOnlyList<T> KeepLatestCreatedAtRound<T>(IReadOnlyList<T> rows, Func<T, DateTime?> createdAtSelector)
    {
        if (rows.Count == 0) return rows;

        var stamps = rows
            .Select(createdAtSelector)
            .Where(ca => ca is not null)
            .Select(ca => ca!.Value)
            .Distinct()
            .OrderByDescending(ca => ca)
            .ToList();

        if (stamps.Count == 0) return rows;

        var keptStamps = new HashSet<DateTime> { stamps[0] };
        for (var i = 1; i < stamps.Count; i++)
        {
            var gapSec = (stamps[i - 1] - stamps[i]).TotalSeconds;
            if (gapSec > MaxIntraSaveCreatedAtGapSeconds) break;
            keptStamps.Add(stamps[i]);
        }

        return rows.Where(r =>
        {
            var ca = createdAtSelector(r);
            return ca is not null && keptStamps.Contains(ca.Value);
        }).ToList();
    }
}