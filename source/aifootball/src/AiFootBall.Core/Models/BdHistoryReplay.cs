namespace AiFootBall.Core.Models;

/// <summary>
/// 北单历史回放（只读算法）。按 EndTime 截断先验，禁止把该场及之后完场并入该场预测。
/// 完整回放要求赛前输入可证实；Avg* 的 CapturedAt 晚于 EndTime 时不得冒充赛前。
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

    public sealed class Summary
    {
        public int ScoredRows { get; init; }
        public int DedupedScored { get; init; }
        public int MissingEndTime { get; init; }
        public int MissingHandicapOrOdds { get; init; }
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
        public string Notes { get; init; } = "";
    }

    /// <summary>
    /// 流式回放：按 EndTime 升序；对每场只用更早 EndTime 的完场做先验。
    /// 完整回放：CapturedAt 有值且 ≤ EndTime。否则计入无法完整回放；可选跑「假设 Avg* 为赛前」参考路径。
    /// </summary>
    public static Summary Run(
        IEnumerable<InputRow> rows,
        decimal priorWeight = BdTicketRules.HistoryPriorWeight,
        int priorMinSamples = BdTicketRules.HistoryPriorMinSamples,
        bool runAssumedWhenUnproven = true)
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

        // 运行中桶：hcp → (W,D,L)
        var bags = new Dictionary<decimal, (int W, int D, int L)>();
        int incomplete = 0, missingOdds = 0, complete = 0;
        int assumed = 0, hits = 0, withSp = 0, hitsSp = 0, priorUsed = 0;
        decimal stake = 0m, ret = 0m, pxSpSum = 0m;
        int pxSpN = 0;

        foreach (var r in deduped)
        {
            var end = r.EndTime!.Value;
            var provenPre = r.CapturedAt is DateTime cap && cap <= end;
            var hasOdds = r.AvgHome is > 1m && r.AvgDraw is > 1m && r.AvgAway is > 1m;

            if (!hasOdds)
            {
                missingOdds++;
                // 仍把本场结果并入后续先验
                AddBag(bags, r.Handicap!.Value, r.HomeScore!.Value, r.AwayScore!.Value);
                continue;
            }

            if (!provenPre)
            {
                incomplete++;
                if (!runAssumedWhenUnproven)
                {
                    AddBag(bags, r.Handicap!.Value, r.HomeScore!.Value, r.AwayScore!.Value);
                    continue;
                }
            }
            else complete++;

            // 先验：仅 EndTime < 本场 EndTime 的已并入 bags（本场尚未 Add）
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
                AddBag(bags, r.Handicap.Value, r.HomeScore!.Value, r.AwayScore!.Value);
                continue;
            }

            var p = oddsOnly.Value;
            if (bucket is not null)
            {
                var before = p;
                p = BdHistoryPriorMath.Blend(oddsOnly.Value, bucket, priorWeight, priorMinSamples);
                if (bucket.N >= priorMinSamples && p != before) priorUsed++;
                else if (bucket.N >= priorMinSamples) priorUsed++;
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

            AddBag(bags, r.Handicap.Value, r.HomeScore.Value, r.AwayScore.Value);
        }

        return new Summary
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
            TruncationField = "EndTime（严格早于本场；本场及之后完场不进先验）",
            Notes = "完整回放要求 CapturedAt≤EndTime 证明 Avg* 赛前；否则标无法完整回放。" +
                    "假设路径仅作推断参考，不得计入 DualProbSettledSamples，不得宣称验收通过。"
        };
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
