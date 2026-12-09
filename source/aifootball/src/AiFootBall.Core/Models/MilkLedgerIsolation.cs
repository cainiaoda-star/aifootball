using System;
using System.Collections.Generic;
using System.Linq;

namespace AiFootBall.Core.Models;

/// <summary>
/// 把核对问题分成「停这一场」和「整轮不得发布」。
///
/// MarketPct 合计不等于 100 既不停场，也不挡整轮。
/// 纯模型列、混合列不归一，以及 pure/market 单位比越界，只隔离该 MatchId。
/// 没有 MatchId 的问题（源侧账本不可用、轮次级错误）整轮不发布。
/// </summary>
public static class MilkLedgerIsolation
{
    public static MilkLedgerIsolationResult Partition(IEnumerable<MilkLedgerIssue>? issues)
    {
        var quarantine = new SortedSet<long>();
        var blocking = new List<MilkLedgerIssue>();
        foreach (var issue in issues ?? Array.Empty<MilkLedgerIssue>())
        {
            if (issue is null || IsIgnoredMarketPctSum(issue))
                continue;
            if (TryQuarantine(issue, out var matchId))
            {
                quarantine.Add(matchId);
                continue;
            }
            blocking.Add(issue);
        }

        return new MilkLedgerIsolationResult
        {
            QuarantineMatchIds = quarantine.ToList(),
            Blocking = blocking,
            RunFatal = blocking.Count > 0,
            FatalDetail = string.Join("；", blocking.Select(i => i.ToString()))
        };
    }

    /// <summary>只把会整轮拦住的问题交回发布闸。被隔离的场和 MarketPct 合计问题不在里面。</summary>
    public static List<MilkLedgerIssue> Blocking(IEnumerable<MilkLedgerIssue>? issues)
        => Partition(issues).Blocking.ToList();

    /// <summary>从待写入注单里拿掉被隔离的场。不删除其它场。</summary>
    public static int RemovePicks(IList<MilkPick> picks, IReadOnlyCollection<long> quarantineMatchIds)
    {
        if (picks is null || quarantineMatchIds is null || quarantineMatchIds.Count == 0)
            return 0;
        var blocked = quarantineMatchIds as ISet<long> ?? quarantineMatchIds.ToHashSet();
        var before = picks.Count;
        if (picks is List<MilkPick> list)
            list.RemoveAll(p => p.MatchId is long id && blocked.Contains(id));
        else
        {
            for (var i = picks.Count - 1; i >= 0; i--)
            {
                if (picks[i].MatchId is long id && blocked.Contains(id))
                    picks.RemoveAt(i);
            }
        }
        return before - picks.Count;
    }

    /// <summary>
    /// 隔离前有注、隔离后一注不剩：不得发成 0 注成功榜。空榜不属于能中。
    /// </summary>
    public static bool NoPublishableLeft(int picksBefore, int picksAfter, int quarantinedMatches)
        => quarantinedMatches > 0 && picksBefore > 0 && picksAfter == 0;

    /// <summary>比分 MarketPct 逐档隐含合计不必等于 100。这条不能再当发布闸。</summary>
    public static bool IsIgnoredMarketPctSum(MilkLedgerIssue issue)
        => issue.Kind == "prob-not-normalized"
           && issue.Key.Contains("|MarketPct|", StringComparison.Ordinal);

    private static bool TryQuarantine(MilkLedgerIssue issue, out long matchId)
    {
        matchId = 0;
        if (issue.Kind is not ("prob-not-normalized" or "unit-mismatch"))
            return false;
        var head = issue.Key.Split('|')[0];
        return long.TryParse(head, out matchId) && matchId > 0;
    }
}

public sealed class MilkLedgerIsolationResult
{
    public IReadOnlyList<long> QuarantineMatchIds { get; init; } = Array.Empty<long>();
    public IReadOnlyList<MilkLedgerIssue> Blocking { get; init; } = Array.Empty<MilkLedgerIssue>();
    public bool RunFatal { get; init; }
    public string FatalDetail { get; init; } = "";
}
