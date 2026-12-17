namespace AiFootBall.Data;

/// <summary>
/// 北单期号是否「已收完」、不必再进 bd-history / bdback 补采队列。
/// <para>
/// 旧口径只看 <c>MAX(EndTime) &lt; 昨天</c>：会把「截止已过但 ResultSp 大面积为空」
/// （例如 26117）误标为 done 永远不重抓；也会被一笔异常超远 EndTime
/// （例如 26121 → 2027）卡住，既不算 done 又占满每轮 6 期额度。
/// </para>
/// <para>
/// 2026-12-17：增加短期补采宽限期 —— 稳健截止后 <see cref="ShortGapGraceDays"/> 天内，
/// 只要仍有任意场 <c>ResultSp IS NULL</c>，即使空 SP 比例 ≤ 5% 也不判收完，避免少量缺 SP
/// （如 26124 的 3/277）在次日就被永久漏补。超过宽限期后再用 ≤5% 终结保护收尾。
/// </para>
/// </summary>
public static class BdHistoryExpectCompletion
{
    /// <summary>相对本期内最早截止，超过此天数的 EndTime 视为离群，不参与「是否收完」。</summary>
    public const int MaxSpanDaysFromMinEnd = 45;

    /// <summary>相对现在，超过此天数的未来 EndTime 视为异常，不参与。</summary>
    public const int MaxFutureDaysFromNow = 14;

    /// <summary>
    /// ResultSp 空行占比上限。超过则即使截止已过也不算收完（允许少量延期/取消场）。
    /// 宽限期过后才启用此终结保护。
    /// </summary>
    public const double MaxNullSpRatio = 0.05;

    /// <summary>
    /// 短期补采宽限期（天）。稳健截止后此窗口内，只要还有空 ResultSp 就不判收完。
    /// 取 3–7 天建议区间的中位 5 天：给 500 开奖页晚出 SP 的场次留补抓窗口，
    /// 又不对很久以前的延期/取消场无限重抓。
    /// </summary>
    public const int ShortGapGraceDays = 5;

    /// <summary>一期补采完成所需的汇总输入（由仓储 SQL 聚出）。</summary>
    public readonly record struct Input(
        DateTime? RobustMaxEnd,
        int Cnt,
        int NullSp,
        int ScoredMissingSp);

    /// <summary>
    /// 从原始 EndTime 列表计算「稳健最大截止」：丢掉相对 MinEnd 过远、或相对 now 过远的未来值。
    /// 若剔除后为空，返回 null（该期不能凭截止判 done）。
    /// </summary>
    public static DateTime? RobustMaxEnd(DateTime now, IReadOnlyList<DateTime?> endTimes)
    {
        var ends = new List<DateTime>(endTimes.Count);
        foreach (var e in endTimes)
        {
            if (e is DateTime dt) ends.Add(dt);
        }
        if (ends.Count == 0) return null;

        var minEnd = ends[0];
        for (var i = 1; i < ends.Count; i++)
            if (ends[i] < minEnd) minEnd = ends[i];

        var futureCap = now.AddDays(MaxFutureDaysFromNow);
        var spanCap = minEnd.AddDays(MaxSpanDaysFromMinEnd);
        DateTime? max = null;
        foreach (var e in ends)
        {
            if (e > spanCap) continue;
            if (e > futureCap) continue;
            if (max is null || e > max) max = e;
        }
        return max;
    }

    /// <summary>该期是否已收完，不必再补采。</summary>
    public static bool IsDone(DateTime now, Input input)
    {
        if (input.Cnt <= 0) return false;
        if (input.RobustMaxEnd is not DateTime robustMax) return false;
        // 稳健截止仍落在「昨天及以后」：在售或刚截止，下次还要抓。
        if (robustMax >= now.AddDays(-1)) return false;
        // 已完场却无开奖 SP：必须重抓（不依赖宽限期）。
        if (input.ScoredMissingSp > 0) return false;
        // 短期宽限：仍有空 SP 且稳健截止未超过 ShortGapGraceDays → 继续补采。
        if (input.NullSp > 0 && robustMax >= now.AddDays(-ShortGapGraceDays))
            return false;
        // 宽限期后：空 SP 大面积（>5%）仍不算收完；≤5% 允许少量延期/取消终结。
        if (input.NullSp > input.Cnt * MaxNullSpRatio) return false;
        return true;
    }
}
