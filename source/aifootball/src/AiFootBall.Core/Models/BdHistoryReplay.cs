namespace AiFootBall.Core.Models;

/// <summary>
/// 北单历史回放（只读算法）。
/// 先验只含 EndTime 严格早于本场的完场；同一 EndTime 的一组须全部先预测，再一并入桶。
/// CapturedAt 由 Upsert 写成 SYSDATETIME()，是入库/覆盖写入时间，不是 Avg* 的赔率观察时间；
/// 现有字段不能证明 Avg* 为赛前值，故完整回放为 0；假设路径仅作推断参考。
/// </summary>
public static class BdHistoryReplay
{
    public sealed record InputRow(
        int Expect,
        int MatchNo,
        string? HomeTeam,
        string? AwayTeam,
        DateTime? EndTime,
        DateTime? CapturedAt,
        decimal? Handicap,
        decimal? AvgHome,
        decimal? AvgDraw,
        decimal? AvgAway,
        byte? HomeScore,
        byte? AwayScore,
        decimal? ResultSp);

    public sealed record AssumedPick(
        int Expect,
        int MatchNo,
        string? HomeTeam,
        string? AwayTeam,
        DateTime EndTime,
        decimal Handicap,
        char Pick,
        decimal Win,
        decimal Draw,
        decimal Loss,
        bool UsedPrior);

    public sealed class Summary
    {
        public int ScoredRows { get; init; }
        public int DedupedScored { get; init; }
        public int MissingEndTime { get; init; }
        public int MissingHandicapOrOdds { get; init; }
        /// <summary>无法用现有字段证明 Avg* 赛前，因而不能完整回放的场次（含假设路径已跑的）。</summary>
        public int IncompleteNoProvenPreMatchOdds { get; init; }
        public int CompleteReplayable { get; init; }
        public int AssumedReplayable { get; init; }
        public int AssumedHits { get; init; }
        public int AssumedWithSp { get; init; }
        public int AssumedHitsWithSp { get; init; }
        public decimal AssumedStake { get; init; }
        public decimal AssumedReturn { get; init; }
        public decimal AssumedAvgPxSp { get; init; }
        public int AssumedPriorUsed { get; init; }
        public string TruncationField { get; init; } = "EndTime";
        public string CapturedAtMeaning { get; init; } = "";
        public string Notes { get; init; } = "";
    }

    /// <summary>
    /// 按 EndTime 升序分组回放：组内全部预测完再 AddBag。
    /// 完整回放恒为 0（无字段证明 Avg* 赛前）。假设路径可选。
    /// </summary>
    public static Summary Run(
        IEnumerable<InputRow> rows,
        decimal priorWeight = BdTicketRules.HistoryPriorWeight,
        int priorMinSamples = BdTicketRules.HistoryPriorMinSamples,
        bool runAssumedWhenUnproven = true)
    {
        var (summary, _) = RunCore(rows, priorWeight, priorMinSamples, runAssumedWhenUnproven, collectPicks: false);
        return summary;
    }

    /// <summary>同 <see cref="Run"/>，并返回假设路径每场的推荐与三项概率（供同一 EndTime 行为测试）。</summary>
    public static (Summary Summary, IReadOnlyList<AssumedPick> Picks) RunWithPicks(
        IEnumerable<InputRow> rows,
        decimal priorWeight = BdTicketRules.HistoryPriorWeight,
        int priorMinSamples = BdTicketRules.HistoryPriorMinSamples,
        bool runAssumedWhenUnproven = true)
        => RunCore(rows, priorWeight, priorMinSamples, runAssumedWhenUnproven, collectPicks: true);

    private static (Summary Summary, IReadOnlyList<AssumedPick> Picks) RunCore(
        IEnumerable<InputRow> rows,
        decimal priorWeight,
        int priorMinSamples,
        bool runAssumedWhenUnproven,
        bool collectPicks)
    {
        var scored = rows
            .Where(r => r.HomeScore is not null && r.AwayScore is not null && r.Handicap is not null)
            .ToList();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var deduped = new List<InputRow>();
        var missingEnd = 0;
        foreach (var r in scored.OrderBy(r => r.EndTime ?? DateTime.MaxValue).ThenBy(r => r.Expect).ThenBy(r => r.MatchNo))
        {
            if (r.EndTime is null) { missingEnd++; continue; }
            var key = $"{r.HomeTeam}|{r.AwayTeam}|{r.EndTime:yyyy-MM-dd HH:mm:ss}";
            if (!seen.Add(key)) continue;
            deduped.Add(r);
        }

        var bags = new Dictionary<decimal, (int W, int D, int L)>();
        int incomplete = 0, missingOdds = 0;
        const int complete = 0; // 现有字段不能证明 Avg* 赛前
        int assumed = 0, hits = 0, withSp = 0, hitsSp = 0, priorUsed = 0;
        decimal stake = 0m, ret = 0m, pxSpSum = 0m;
        int pxSpN = 0;
        var picks = collectPicks ? new List<AssumedPick>() : null;

        foreach (var group in deduped.GroupBy(r => r.EndTime!.Value).OrderBy(g => g.Key))
        {
            // 1) 组内全部先预测（先验仅含更早 EndTime）
            var pendingBag = new List<(decimal Hcp, int Home, int Away)>();
            foreach (var r in group.OrderBy(x => x.Expect).ThenBy(x => x.MatchNo))
            {
                pendingBag.Add((r.Handicap!.Value, r.HomeScore!.Value, r.AwayScore!.Value));

                var hasOdds = r.AvgHome is > 1m && r.AvgDraw is > 1m && r.AvgAway is > 1m;
                if (!hasOdds)
                {
                    missingOdds++;
                    continue;
                }

                // CapturedAt 是入库时间，不能证明 Avg* 赛前；有欧赔也只能走假设路径。
                if (!runAssumedWhenUnproven)
                {
                    incomplete++;
                    continue;
                }

                BdHistoryPriorBucket? bucket = null;
                var hKey = decimal.Round(r.Handicap!.Value, 2);
                if (bags.TryGetValue(hKey, out var c) && c.W + c.D + c.L > 0)
                {
                    bucket = new BdHistoryPriorBucket
                    {
                        Handicap = hKey,
                        Win = c.W,
                        Draw = c.D,
                        Loss = c.L
                    };
                }

                var oddsOnly = HandicapMath.FromOdds(r.AvgHome, r.AvgDraw, r.AvgAway, totalLine: null, r.Handicap.Value);
                if (oddsOnly is null)
                {
                    missingOdds++;
                    continue;
                }

                incomplete++;

                var p = oddsOnly.Value;
                var usedPrior = false;
                if (bucket is not null && bucket.N >= priorMinSamples)
                {
                    p = BdHistoryPriorMath.Blend(oddsOnly.Value, bucket, priorWeight, priorMinSamples);
                    usedPrior = true;
                    priorUsed++;
                }

                var pick = new[] { ('3', p.Win), ('1', p.Draw), ('0', p.Loss) }
                    .OrderByDescending(x => x.Item2).First().Item1;
                var actual = BdSpfSettlement.Result(r.HomeScore!.Value, r.AwayScore!.Value, r.Handicap.Value);
                var hit = pick == actual;

                assumed++;
                if (hit) hits++;
                stake += BdTicketRules.UnitStake;
                if (r.ResultSp is decimal sp and > 1m)
                {
                    withSp++;
                    var modelP = pick switch { '3' => p.Win, '1' => p.Draw, _ => p.Loss };
                    pxSpSum += modelP * sp;
                    pxSpN++;
                    if (hit)
                    {
                        hitsSp++;
                        ret += BdTicketRules.UnitStake * sp;
                    }
                }

                picks?.Add(new AssumedPick(
                    r.Expect, r.MatchNo, r.HomeTeam, r.AwayTeam, r.EndTime!.Value, r.Handicap.Value,
                    pick, p.Win, p.Draw, p.Loss, usedPrior));
            }

            // 2) 整组预测完成后再并入先验，供更晚 EndTime 使用
            foreach (var (hcp, home, away) in pendingBag)
                AddBag(bags, hcp, home, away);
        }

        var summary = new Summary
        {
            ScoredRows = scored.Count,
            DedupedScored = deduped.Count,
            MissingEndTime = missingEnd,
            MissingHandicapOrOdds = missingOdds,
            IncompleteNoProvenPreMatchOdds = incomplete,
            CompleteReplayable = complete,
            AssumedReplayable = assumed,
            AssumedHits = hits,
            AssumedWithSp = withSp,
            AssumedHitsWithSp = hitsSp,
            AssumedStake = stake,
            AssumedReturn = ret,
            AssumedAvgPxSp = pxSpN > 0 ? Math.Round(pxSpSum / pxSpN, 4) : 0m,
            AssumedPriorUsed = priorUsed,
            TruncationField = "EndTime（严格早于本场；同一 EndTime 组内互不进入先验）",
            CapturedAtMeaning =
                "CapturedAt 由 BdHistoryRepository.UpsertAsync 设为 SYSDATETIME()，是入库或覆盖写入时间，不是 Avg* 赔率观察时间。" +
                "CapturedAt 晚于 EndTime 只说明该行在截止后写入/更新，不能单独证明 Avg* 是赛后或赛前赔率。",
            Notes =
                "完整回放=0：现有字段不能证明 Avg* 为赛前值（无赛前观察时间戳、无赛前北单三项 SP）。" +
                "假设路径仅作推断参考，不得计入 DualProbSettledSamples，不得宣称验收通过，不计入竞彩 400 场。"
        };
        return (summary, (IReadOnlyList<AssumedPick>)(picks ?? (IReadOnlyList<AssumedPick>)Array.Empty<AssumedPick>()));
    }

    private static void AddBag(Dictionary<decimal, (int W, int D, int L)> bags, decimal hcp, int home, int away)
    {
        var key = decimal.Round(hcp, 2);
        bags.TryGetValue(key, out var c);
        var code = BdSpfSettlement.Result(home, away, hcp);
        bags[key] = code switch
        {
            '3' => (c.W + 1, c.D, c.L),
            '1' => (c.W, c.D + 1, c.L),
            _ => (c.W, c.D, c.L + 1)
        };
    }
}
