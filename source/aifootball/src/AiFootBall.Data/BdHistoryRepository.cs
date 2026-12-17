using AiFootBall.Core.Models;
using Dapper;

namespace AiFootBall.Data;

/// <summary>北单历史开奖仓储。按（期号, 序号）覆盖写，可重复回填。</summary>
public sealed class BdHistoryRepository
{
    private readonly SqlConnectionFactory _factory;

    public BdHistoryRepository(SqlConnectionFactory factory) => _factory = factory;

    /// <summary>
    /// MERGE 幂等写入。一天多次 bd-history 安全：键 (Expect, MatchNo) 不重复插行。
    /// 比分 / ResultCode / ResultSp / 欧赔：入参为 NULL 时用 COALESCE 保留库内已有非空值，
    /// 避免页面临时缺字段把已开奖 SP 或比分盖回 NULL。
    /// </summary>
    public const string UpsertMergeSql = @"
MERGE dbo.FbBdHistory AS t
USING (SELECT @Expect AS Expect, @MatchNo AS MatchNo) AS s ON t.Expect = s.Expect AND t.MatchNo = s.MatchNo
WHEN MATCHED THEN UPDATE SET
    MatchId = COALESCE(@MatchId, t.MatchId),
    LeagueName = COALESCE(@LeagueName, t.LeagueName),
    EndTime = COALESCE(@EndTime, t.EndTime),
    HomeTeam = COALESCE(@HomeTeam, t.HomeTeam),
    AwayTeam = COALESCE(@AwayTeam, t.AwayTeam),
    Handicap = COALESCE(@Handicap, t.Handicap),
    AvgHome = COALESCE(@AvgHome, t.AvgHome),
    AvgDraw = COALESCE(@AvgDraw, t.AvgDraw),
    AvgAway = COALESCE(@AvgAway, t.AvgAway),
    AsianHand = COALESCE(@AsianHand, t.AsianHand),
    HomeScore = COALESCE(@HomeScore, t.HomeScore),
    AwayScore = COALESCE(@AwayScore, t.AwayScore),
    ResultCode = COALESCE(@ResultCode, t.ResultCode),
    ResultSp = COALESCE(@ResultSp, t.ResultSp),
    CapturedAt = SYSDATETIME()
WHEN NOT MATCHED THEN INSERT
    (Expect, MatchNo, MatchId, LeagueName, EndTime, HomeTeam, AwayTeam, Handicap, AvgHome, AvgDraw, AvgAway,
     AsianHand, HomeScore, AwayScore, ResultCode, ResultSp)
    VALUES (@Expect, @MatchNo, @MatchId, @LeagueName, @EndTime, @HomeTeam, @AwayTeam, @Handicap, @AvgHome, @AvgDraw,
            @AvgAway, @AsianHand, @HomeScore, @AwayScore, @ResultCode, @ResultSp);";

    public async Task<int> UpsertAsync(IReadOnlyList<BdHistoryRow> rows, CancellationToken ct = default)
    {
        if (rows.Count == 0) return 0;

        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var n = await conn.ExecuteAsync(new CommandDefinition(UpsertMergeSql, rows, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return n;
    }

    /// <summary>
    /// 已经收完的期：稳健截止已超过一天，且开奖 SP 基本齐全。
    /// 异常超远 EndTime、ResultSp 大面积为空、已完场却无 SP 的期都不算收完，下次还会重抓。
    /// 判定细则见 <see cref="BdHistoryExpectCompletion"/>。
    /// </summary>
    public async Task<HashSet<int>> GetExpectsAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);

        // 按期聚出计数；稳健 MaxEnd 与 IsDone 全走 BdHistoryExpectCompletion，避免 SQL/单测口径漂移。
        const string aggSql = @"
SELECT Expect,
       COUNT(*) AS Cnt,
       SUM(CASE WHEN ResultSp IS NULL THEN 1 ELSE 0 END) AS NullSp,
       SUM(CASE WHEN HomeScore IS NOT NULL AND ResultSp IS NULL THEN 1 ELSE 0 END) AS ScoredMissingSp
FROM dbo.FbBdHistory
GROUP BY Expect";

        var aggs = (await conn.QueryAsync<ExpectAgg>(new CommandDefinition(aggSql, cancellationToken: ct))).ToList();
        if (aggs.Count == 0) return new HashSet<int>();

        // 每期全部 EndTime（可空）；体量约十余万行，一天一次可接受。
        const string endsSql = @"SELECT Expect, EndTime FROM dbo.FbBdHistory";
        var ends = await conn.QueryAsync<(int Expect, DateTime? EndTime)>(
            new CommandDefinition(endsSql, cancellationToken: ct));

        var byExpect = new Dictionary<int, List<DateTime?>>();
        foreach (var (expect, endTime) in ends)
        {
            if (!byExpect.TryGetValue(expect, out var list))
            {
                list = new List<DateTime?>();
                byExpect[expect] = list;
            }
            list.Add(endTime);
        }

        var now = DateTime.Now;
        var done = new HashSet<int>();
        foreach (var a in aggs)
        {
            byExpect.TryGetValue(a.Expect, out var endList);
            var robust = BdHistoryExpectCompletion.RobustMaxEnd(now, endList ?? (IReadOnlyList<DateTime?>)Array.Empty<DateTime?>());
            var input = new BdHistoryExpectCompletion.Input(robust, a.Cnt, a.NullSp, a.ScoredMissingSp);
            if (BdHistoryExpectCompletion.IsDone(now, input))
                done.Add(a.Expect);
        }
        return done;
    }

    /// <summary>
    /// 只读：按让球数汇总完场结果频率，供预测直接读取 FbBdHistory。
    /// 去重键 = 主队+客队+截止时间（不单按 MatchId）。无比分行不进样本。
    /// </summary>
    public async Task<BdHistoryPriorTable> GetHandicapPriorAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        // tinyint 差值先转 int，避免 SQL 溢出（与 BdSpfSettlement 同口径）。
        const string sql = @"
SELECT Handicap, HomeScore, AwayScore, HomeTeam, AwayTeam, EndTime
FROM dbo.FbBdHistory
WHERE HomeScore IS NOT NULL AND AwayScore IS NOT NULL AND Handicap IS NOT NULL";
        var rows = (await conn.QueryAsync<(decimal Handicap, byte HomeScore, byte AwayScore, string? HomeTeam, string? AwayTeam, DateTime? EndTime)>(
            new CommandDefinition(sql, cancellationToken: ct))).ToList();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var scored = new List<(decimal Handicap, int HomeScore, int AwayScore)>();
        foreach (var r in rows)
        {
            var key = $"{r.HomeTeam}|{r.AwayTeam}|{r.EndTime:yyyy-MM-dd HH:mm:ss}";
            if (!seen.Add(key)) continue;
            scored.Add((r.Handicap, r.HomeScore, r.AwayScore));
        }
        return new BdHistoryPriorTable(BdHistoryPriorMath.Aggregate(scored));
    }

    private sealed class ExpectAgg
    {
        public int Expect { get; set; }
        public int Cnt { get; set; }
        public int NullSp { get; set; }
        public int ScoredMissingSp { get; set; }
    }
}
