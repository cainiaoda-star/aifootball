using System.Data;
using AiFootBall.Core.Models;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>赔率仓储：批量落库、覆盖统计、单场明细。</summary>
public sealed class OddsRepository
{
    private readonly SqlConnectionFactory _factory;

    public OddsRepository(SqlConnectionFactory factory) => _factory = factory;

    private const string CreateStageSql = @"
IF OBJECT_ID('tempdb..#OddsStage') IS NOT NULL DROP TABLE #OddsStage;
CREATE TABLE #OddsStage
(
    MatchId BIGINT NOT NULL, CompanyId INT NOT NULL, Company NVARCHAR(40) NOT NULL,
    OddsType CHAR(2) NOT NULL, IsOpening BIT NOT NULL,
    HomeWin DECIMAL(8,3) NULL, Draw DECIMAL(8,3) NULL, AwayWin DECIMAL(8,3) NULL,
    ReturnRate DECIMAL(6,2) NULL,
    KellyWin DECIMAL(8,3) NULL, KellyDraw DECIMAL(8,3) NULL, KellyLoss DECIMAL(8,3) NULL,
    Handicap DECIMAL(6,3) NULL, HomeWater DECIMAL(6,3) NULL, AwayWater DECIMAL(6,3) NULL,
    TotalLine DECIMAL(6,3) NULL, OverWater DECIMAL(6,3) NULL, UnderWater DECIMAL(6,3) NULL
);
IF OBJECT_ID('tempdb..#OddsMark') IS NOT NULL DROP TABLE #OddsMark;
CREATE TABLE #OddsMark (MatchId BIGINT NOT NULL PRIMARY KEY, OddsStatus TINYINT NOT NULL, CompanyCount SMALLINT NOT NULL);";

    private const string MergeOddsSql = @"
MERGE dbo.FbOdds AS t
USING (
    SELECT s.*, m.MatchTime AS _MatchTime
    FROM #OddsStage s
    LEFT JOIN dbo.FbMatch m ON m.MatchId = s.MatchId
) AS s
   ON t.MatchId = s.MatchId AND t.CompanyId = s.CompanyId
  AND t.OddsType = s.OddsType AND t.IsOpening = s.IsOpening
-- 2027-01-02 收紧 V1：仅允许未开赛场次（MatchTime 非空且早于开赛）更新或首次写入 FbOdds，
-- 彻底杜绝开赛后覆盖赛前盘或首次写入赛后盘冒充赛前采集。
WHEN MATCHED AND s._MatchTime IS NOT NULL AND SYSDATETIME() < s._MatchTime THEN UPDATE SET
    Company = s.Company, HomeWin = s.HomeWin, Draw = s.Draw, AwayWin = s.AwayWin,
    ReturnRate = s.ReturnRate, KellyWin = s.KellyWin, KellyDraw = s.KellyDraw, KellyLoss = s.KellyLoss,
    Handicap = s.Handicap, HomeWater = s.HomeWater, AwayWater = s.AwayWater,
    TotalLine = s.TotalLine, OverWater = s.OverWater, UnderWater = s.UnderWater,
    CapturedAt = SYSDATETIME()
WHEN NOT MATCHED AND s._MatchTime IS NOT NULL AND SYSDATETIME() < s._MatchTime THEN INSERT
    (MatchId, CompanyId, Company, OddsType, IsOpening,
     HomeWin, Draw, AwayWin, ReturnRate, KellyWin, KellyDraw, KellyLoss,
     Handicap, HomeWater, AwayWater, TotalLine, OverWater, UnderWater, CapturedAt)
    VALUES (s.MatchId, s.CompanyId, s.Company, s.OddsType, s.IsOpening,
            s.HomeWin, s.Draw, s.AwayWin, s.ReturnRate, s.KellyWin, s.KellyDraw, s.KellyLoss,
            s.Handicap, s.HomeWater, s.AwayWater, s.TotalLine, s.OverWater, s.UnderWater, SYSDATETIME());

UPDATE m SET m.OddsCheckedAt = SYSDATETIME(), m.OddsStatus = k.OddsStatus, m.OddsCompanyCount = k.CompanyCount
FROM dbo.FbMatch m JOIN #OddsMark k ON k.MatchId = m.MatchId;";

    /// <summary>
    /// 把本次抓到的「即时盘」写成时间序列点。
    /// 只保留平均与几家主流公司，且只对开赛前 30 天 ~ 开赛后 6 小时的场次采样，避免历史回补污染轨迹。
    /// </summary>
    private const string HistorySql = @"
INSERT INTO dbo.FbOddsHistory
    (MatchId, CapturedAt, MinutesToKick, Phase, OddsType, CompanyId, Company,
     HomeWin, Draw, AwayWin, ReturnRate, KellyWin, KellyDraw, KellyLoss,
     Handicap, HomeWater, AwayWater, TotalLine, OverWater, UnderWater)
SELECT s.MatchId, @SampleAt,
       DATEDIFF(MINUTE, @SampleAt, m.MatchTime),
       CASE WHEN m.MatchTime <= @SampleAt THEN 2
            WHEN DATEDIFF(MINUTE, @SampleAt, m.MatchTime) <= 90 THEN 1 ELSE 0 END,
       s.OddsType, s.CompanyId, s.Company,
       s.HomeWin, s.Draw, s.AwayWin, s.ReturnRate, s.KellyWin, s.KellyDraw, s.KellyLoss,
       s.Handicap, s.HomeWater, s.AwayWater, s.TotalLine, s.OverWater, s.UnderWater
FROM #OddsStage s
JOIN dbo.FbMatch m ON m.MatchId = s.MatchId
WHERE s.IsOpening = 0
  AND s.CompanyId IN (0, 2, 3, 5, 6, 12, 280, 293)
  AND m.MatchTime >= DATEADD(HOUR, -6, @SampleAt)
  AND m.MatchTime <= DATEADD(DAY, 30, @SampleAt)
  AND NOT EXISTS (SELECT 1 FROM dbo.FbOddsHistory h
                  WHERE h.MatchId = s.MatchId AND h.CompanyId = s.CompanyId
                    AND h.OddsType = s.OddsType AND h.CapturedAt = @SampleAt);

UPDATE m SET m.OddsSampledAt = @SampleAt, m.OddsSampleCount = ISNULL(m.OddsSampleCount, 0) + 1
FROM dbo.FbMatch m JOIN #OddsMark k ON k.MatchId = m.MatchId;";

    /// <summary>批量写入一批赛事的赔率（覆盖式更新初盘/终盘）。</summary>
    /// <param name="sampleAt">若非空，则把本次「即时盘」作为时间序列点写入 FbOddsHistory。</param>
    public async Task<int> UpsertAsync(IReadOnlyList<MatchOddsResult> results, DateTime? sampleAt = null,
        CancellationToken ct = default)
    {
        var rows = results.SelectMany(r => r.Odds).Where(o => o.HasValue).ToList();
        if (results.Count == 0) return 0;

        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await conn.ExecuteAsync(CreateStageSql, transaction: tx);

            var oddsTable = BuildOddsTable(rows);
            if (oddsTable.Rows.Count > 0)
            {
                using var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx)
                {
                    DestinationTableName = "#OddsStage",
                    BatchSize = 5_000,
                    BulkCopyTimeout = 120
                };
                bulk.ColumnMappings.Add("MatchId", "MatchId");
                bulk.ColumnMappings.Add("CompanyId", "CompanyId");
                bulk.ColumnMappings.Add("Company", "Company");
                bulk.ColumnMappings.Add("OddsType", "OddsType");
                bulk.ColumnMappings.Add("IsOpening", "IsOpening");
                bulk.ColumnMappings.Add("HomeWin", "HomeWin");
                bulk.ColumnMappings.Add("Draw", "Draw");
                bulk.ColumnMappings.Add("AwayWin", "AwayWin");
                bulk.ColumnMappings.Add("ReturnRate", "ReturnRate");
                bulk.ColumnMappings.Add("KellyWin", "KellyWin");
                bulk.ColumnMappings.Add("KellyDraw", "KellyDraw");
                bulk.ColumnMappings.Add("KellyLoss", "KellyLoss");
                bulk.ColumnMappings.Add("Handicap", "Handicap");
                bulk.ColumnMappings.Add("HomeWater", "HomeWater");
                bulk.ColumnMappings.Add("AwayWater", "AwayWater");
                bulk.ColumnMappings.Add("TotalLine", "TotalLine");
                bulk.ColumnMappings.Add("OverWater", "OverWater");
                bulk.ColumnMappings.Add("UnderWater", "UnderWater");
                await bulk.WriteToServerAsync(oddsTable, ct);
            }

            var markTable = BuildMarkTable(results);
            using (var bulk2 = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx)
                   {
                       DestinationTableName = "#OddsMark",
                       BulkCopyTimeout = 120
                   })
            {
                await bulk2.WriteToServerAsync(markTable, ct);
            }

            await conn.ExecuteAsync(MergeOddsSql, transaction: tx, commandTimeout: 180);
            if (sampleAt.HasValue)
                await conn.ExecuteAsync(HistorySql, new { SampleAt = sampleAt.Value },
                    transaction: tx, commandTimeout: 180);
            await tx.CommitAsync(ct);
            return rows.Count;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static DataTable BuildOddsTable(IEnumerable<OddsRecord> rows)
    {
        var dt = new DataTable();
        dt.Columns.Add("MatchId", typeof(long));
        dt.Columns.Add("CompanyId", typeof(int));
        dt.Columns.Add("Company", typeof(string));
        dt.Columns.Add("OddsType", typeof(string));
        dt.Columns.Add("IsOpening", typeof(bool));
        foreach (var c in new[] { "HomeWin", "Draw", "AwayWin", "ReturnRate", "KellyWin", "KellyDraw",
                                  "KellyLoss", "Handicap", "HomeWater", "AwayWater", "TotalLine",
                                  "OverWater", "UnderWater" })
            dt.Columns.Add(c, typeof(decimal));

        foreach (var r in rows)
        {
            // 防护：网页偶现异常超长/掩码公司名（>40 字符）曾导致整批 odds-backfill SqlBulkCopy 失败。
            var company = r.Company ?? "";
            if (company.Length > 40) company = company[..40];
            dt.Rows.Add(
                r.MatchId, r.CompanyId, company, r.OddsType, r.IsOpening,
                (object?)r.HomeWin ?? DBNull.Value, (object?)r.Draw ?? DBNull.Value,
                (object?)r.AwayWin ?? DBNull.Value, (object?)r.ReturnRate ?? DBNull.Value,
                (object?)r.KellyWin ?? DBNull.Value, (object?)r.KellyDraw ?? DBNull.Value,
                (object?)r.KellyLoss ?? DBNull.Value, (object?)r.Handicap ?? DBNull.Value,
                (object?)r.HomeWater ?? DBNull.Value, (object?)r.AwayWater ?? DBNull.Value,
                (object?)r.TotalLine ?? DBNull.Value, (object?)r.OverWater ?? DBNull.Value,
                (object?)r.UnderWater ?? DBNull.Value);
        }
        return dt;
    }

    private static DataTable BuildMarkTable(IEnumerable<MatchOddsResult> results)
    {
        var dt = new DataTable();
        dt.Columns.Add("MatchId", typeof(long));
        dt.Columns.Add("OddsStatus", typeof(byte));
        dt.Columns.Add("CompanyCount", typeof(short));
        foreach (var r in results)
            dt.Rows.Add(r.MatchId, (byte)r.Status, (short)Math.Min(r.CompanyCount, short.MaxValue));
        return dt;
    }

    /// <summary>
    /// 取需要采集赔率的赛事。
    /// 排序按「有无竞彩编号 → 联赛档位 → 时间」：回补额度有限（每次 900 场），
    /// 原来单纯按 MatchTime 升序，10-04 一天的野鸡联赛就能吃掉全部额度，
    /// 导致 10-21 之后欧冠/欧国联/亚冠等重头戏一直排不到（2026-11-04 实测 100 场竞彩场次无欧赔）。
    /// </summary>
    public async Task<List<MatchBrief>> GetMatchIdsForOddsAsync(DateTime from, DateTime to, bool onlyMissing,
        int take, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<MatchBrief>(@"
SELECT TOP (@Take) m.MatchId, m.MatchTime, COALESCE(l.Name, m.LeagueName, N'未知') AS LeagueName,
       m.HomeTeamName, m.AwayTeamName, m.Status, m.OddsStatus, m.OddsCheckedAt, m.OddsCompanyCount
FROM dbo.FbMatch m
LEFT JOIN dbo.FbLeague l ON l.LeagueId = m.LeagueId
WHERE m.MatchTime >= @From AND m.MatchTime < @To
  AND (@OnlyMissing = 0
       OR (m.MatchTime >= DATEADD(MINUTE, 10, SYSDATETIME())
           AND (m.OddsCheckedAt IS NULL
                OR (m.OddsStatus IN (0, 2) AND m.OddsCheckedAt < DATEADD(HOUR, -20, SYSDATETIME())))))
ORDER BY
  -- 未开赛（留 10 分钟安全缓冲）的受注场次（BettingCard / 竞彩）最优先，确保每日回补先拿到赛前 EU/AH/OU，
  -- 避免刚开赛场次被排进队首写成赛后盘；其次历史竞彩 / BettingCard，其余垫底。
  CASE WHEN m.MatchTime >= DATEADD(MINUTE, 10, SYSDATETIME())
            AND (EXISTS (SELECT 1 FROM dbo.BettingCard c WHERE c.MatchId = m.MatchId)
                 OR EXISTS (SELECT 1 FROM dbo.FbJcOddsHistory j WHERE j.MatchId = m.MatchId)) THEN 0
       WHEN EXISTS (SELECT 1 FROM dbo.FbJcOddsHistory j WHERE j.MatchId = m.MatchId) THEN 1
       WHEN EXISTS (SELECT 1 FROM dbo.BettingCard c WHERE c.MatchId = m.MatchId) THEN 2
       ELSE 3 END,
  -- 其次是主流联赛，野鸡联赛垫底
  CASE WHEN m.LeagueName IN (N'英超',N'英冠',N'西甲',N'西乙',N'意甲',N'意乙',N'德甲',N'德乙',
        N'法甲',N'法乙',N'荷甲',N'葡超',N'比甲',N'苏超',N'土超',N'俄超',N'欧冠',N'欧罗巴',N'欧协联',
        N'欧国联',N'世预赛',N'亚冠杯',N'亚冠联2',N'日职',N'日职乙',N'K1联赛',N'K2联赛',
        N'巴甲',N'巴乙',N'阿甲',N'美职联',N'墨西联',N'中超',N'中甲') THEN 0 ELSE 1 END,
  m.MatchTime", new
        {
            Take = take <= 0 ? 100000 : take,
            From = from,
            To = to,
            OnlyMissing = onlyMissing
        });
        return rows.ToList();
    }

    /// <summary>
    /// 盘口薄的场次（< 8 家公司、不在售）最长多久必须重采一次。
    ///
    /// 存在的意义：这类场次原来被三条筛选条件一起排除，采过一次就永久出局，
    /// 价格停在开盘那一刻。生产上表现为「今晚开踢的越南国奥 vs 泰国国奥，
    /// 欧赔还是 50 小时前的」。
    ///
    /// 公开成常量是因为判据侧要用它：RecommendationService 的盘口新鲜度容忍窗口
    /// 必须大于这个周期，否则会出现「刚采回来就被判为过期」的抖动 —— 采了等于没采。
    /// </summary>
    public const int StaleResampleHours = 6;

    /// <summary>
    /// 取需要做赔率轨迹采样的赛事。
    /// 时间窗内的场次 + 当前在售受注场（竞彩/北单/胜负彩），避免窗口太短漏掉周六日精选。
    /// 首次采样（OddsSampledAt IS NULL）不设公司数门槛；之后优先采多家公司报价的场次。
    ///
    /// staleHours（2026-11-10 加）：盘口薄的场次也要按长间隔重采。
    ///
    /// 原来三条筛选是纯「或」关系，且第二条要求 OddsCompanyCount >= 8、第三条要求在售，
    /// 于是「公司数不足 8 家 + 不在售」的场次被永久排除：它们第一次被采时 OddsSampledAt
    /// 被打上时间戳，之后三条分支全不成立，再也不会被选中。
    ///
    /// 实测代价（2026-11-10 18:00）：今晚 20:00 的越南国奥 vs 泰国国奥，欧赔停在 11-08 16:05，
    /// 也就是 50 小时前的价，而它 2 小时后就开踢；同批还有卡卡瓦蒂克、加蓬女足等 8 场。
    /// 这些正是小联赛/国家队/女足 —— 开盘的公司本来就只有 1~3 家，恰恰最需要临场价。
    ///
    /// 现在补一条兜底：不管公司数和在售状态，超过 staleHours 就必须重采一次。
    /// 这不是「多采」，是「原来一条都没采到过」。
    /// </summary>
    public async Task<List<MatchBrief>> GetMatchesForSamplingAsync(DateTime from, DateTime to, int take,
        int recheckMinutes, int minCompanies = 8, CancellationToken ct = default,
        int staleHours = StaleResampleHours, bool inplayOnly = false)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<MatchBrief>(@"
SELECT TOP (@Take) m.MatchId, m.MatchTime, COALESCE(l.Name, m.LeagueName, N'未知') AS LeagueName,
       m.HomeTeamName, m.AwayTeamName, m.Status, m.OddsStatus, m.OddsCheckedAt, m.OddsCompanyCount
FROM dbo.FbMatch m
LEFT JOIN dbo.FbLeague l ON l.LeagueId = m.LeagueId
WHERE m.MatchTime > DATEADD(HOUR, -2, SYSDATETIME())
  -- 赛中专用（2026-11-11 加）：只留「已经开赛且未满 115 分钟」的场次。
  --
  -- 为什么必须显式写，而不是靠 from/to 窗口：窗口只决定「谁能在候选池里」，
  -- 决定「谁被 LIMIT 截走」的是下面的 ORDER BY——在售场次（BettingCard 命中）永远排第一。
  -- 实测 17:06 跑 inplay-sample：窗口确实是 now-2.2h ~ now+6min，但 Limit=8 全给了
  -- 18:10/18:40 那批在售赛前场次，正在踢的一场都没进来，写出来的 496 行全是 Phase 0/1。
  -- 窗口和排序是两件事，改窗口不改排序，等于没改。
  AND (@InplayOnly = 0
       OR (m.MatchTime <= SYSDATETIME()
           AND m.MatchTime >= DATEADD(MINUTE, -115, SYSDATETIME())))
  AND (
        (m.MatchTime >= @From AND m.MatchTime <= @To)
        OR EXISTS (
            SELECT 1 FROM dbo.BettingCard c
            WHERE c.MatchId = m.MatchId
              AND c.CapturedAt = (SELECT MAX(CapturedAt) FROM dbo.BettingCard b WHERE b.Board = c.Board)
        )
      )
  AND (
        m.OddsSampledAt IS NULL
        OR (ISNULL(m.OddsCompanyCount, 0) >= @MinCompanies
            AND m.OddsSampledAt < DATEADD(MINUTE, -@Recheck, SYSDATETIME()))
        OR (
            EXISTS (
                SELECT 1 FROM dbo.BettingCard c
                WHERE c.MatchId = m.MatchId
                  AND c.CapturedAt = (SELECT MAX(CapturedAt) FROM dbo.BettingCard b WHERE b.Board = c.Board)
            )
            AND m.OddsSampledAt < DATEADD(MINUTE, -@Recheck, SYSDATETIME())
        )
        -- 兜底：盘口薄（< MinCompanies）又不在售的场次。
        -- 上面三条都不认它们，它们就会一直停在第一次采样的价格上。
        OR m.OddsSampledAt < DATEADD(HOUR, -@Stale, SYSDATETIME())
      )
ORDER BY CASE
           WHEN EXISTS (
             SELECT 1 FROM dbo.BettingCard c
             WHERE c.MatchId = m.MatchId
               AND c.CapturedAt = (SELECT MAX(CapturedAt) FROM dbo.BettingCard b WHERE b.Board = c.Board)
           ) THEN 0 ELSE 1 END,
         CASE WHEN m.OddsSampledAt IS NULL THEN 0 ELSE 1 END,
         -- 超过 staleHours 的场次排在「公司数多」之前（2026-11-10 加）。
         --
         -- 第一版只把兜底条件写进 WHERE，没有动排序，结果一场都没采到：
         -- 它们确实进了候选池，但按「公司数 DESC」排序时，只有 1~3 家公司报价的
         -- 小联赛永远排在最后，Limit=30 每次都把它们截在门外。
         -- 实测 18:20 那轮采了 30 场，越南国奥的 OddsSampledAt 仍停在 11-08（49 小时前）。
         --
         -- 判据里加了这一档，等于「陈旧本身就是一种优先级」：
         -- 一场 49 小时没更新的场次，比一场 10 分钟前刚采过、只是公司多几家的场次更该被刷。
         -- 它们数量很少（实测超 12 小时的 8 场），一轮就能消化完，不会长期挤占配额。
         CASE WHEN m.OddsSampledAt < DATEADD(HOUR, -@Stale, SYSDATETIME())
              THEN 0 ELSE 1 END,
         ISNULL(m.OddsCompanyCount, 0) DESC, m.MatchTime", new
        {
            Take = take <= 0 ? 100000 : take,
            From = from,
            To = to,
            Recheck = recheckMinutes,
            MinCompanies = minCompanies,
            Stale = staleHours <= 0 ? 6 : staleHours,
            InplayOnly = inplayOnly ? 1 : 0
        });
        return rows.ToList();
    }

    public async Task<List<FbOddsView>> GetOddsAsync(long matchId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<FbOddsView>(@"
SELECT CompanyId, Company, OddsType, IsOpening, HomeWin, Draw, AwayWin, ReturnRate,
       KellyWin, KellyDraw, KellyLoss, Handicap, HomeWater, AwayWater, TotalLine, OverWater, UnderWater
FROM dbo.FbOdds WHERE MatchId = @MatchId
ORDER BY CASE OddsType WHEN 'EU' THEN 0 WHEN 'AH' THEN 1 ELSE 2 END, IsOpening DESC,
         CASE WHEN CompanyId = 0 THEN 0 ELSE 1 END, CompanyId",
            new { MatchId = matchId });
        return rows.ToList();
    }

    /// <summary>赔率覆盖情况统计。</summary>
    public async Task<dynamic?> GetCoverageAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync(@"
SELECT (SELECT COUNT(*) FROM dbo.FbMatch)                                     AS MatchTotal,
       (SELECT COUNT(*) FROM dbo.FbMatch WHERE OddsCheckedAt IS NULL)          AS Unchecked,
       (SELECT COUNT(*) FROM dbo.FbMatch WHERE OddsStatus = 1)                 AS WithOdds,
       (SELECT COUNT(*) FROM dbo.FbMatch WHERE OddsStatus = 0)                 AS NoOdds,
       (SELECT COUNT(*) FROM dbo.FbMatch WHERE OddsStatus = 2)                 AS Failed,
       (SELECT COUNT(*) FROM dbo.FbOdds)                                       AS OddsRows,
       (SELECT COUNT(DISTINCT MatchId) FROM dbo.FbOdds)                        AS OddsMatches,
       (SELECT COUNT(DISTINCT CompanyId) FROM dbo.FbOdds WHERE CompanyId > 0)  AS Companies,
       (SELECT COUNT(*) FROM dbo.FbOdds WHERE OddsType = 'EU')                 AS EuRows,
       (SELECT COUNT(*) FROM dbo.FbOdds WHERE OddsType = 'AH')                 AS AhRows,
       (SELECT COUNT(*) FROM dbo.FbOdds WHERE OddsType = 'OU')                 AS OuRows,
       (SELECT COUNT(*) FROM dbo.FbMatch WHERE OddsStatus = 1 AND Status = 3)  AS FinishedWithOdds");
        return rows.FirstOrDefault();
    }

    /// <summary>
    /// 初盘 → 终盘变化方向与赛果的关系（只在已完场且有赔率的赛事上统计）。
    /// </summary>
    public async Task<dynamic?> GetSignalStatsAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);

        var eu = await conn.QueryAsync(@"
WITH m AS (
    SELECT MatchId,
           AVG(CASE WHEN IsOpening = 1 THEN HomeWin END) AS OpenHome,
           AVG(CASE WHEN IsOpening = 0 THEN HomeWin END) AS CloseHome
    FROM dbo.FbOdds WHERE OddsType = 'EU' AND CompanyId > 0
    GROUP BY MatchId
)
SELECT CASE WHEN m.CloseHome < m.OpenHome - 0.02 THEN N'主胜赔率下降'
            WHEN m.CloseHome > m.OpenHome + 0.02 THEN N'主胜赔率上升'
            ELSE N'基本持平' END AS Direction,
       COUNT(*) AS Matches,
       CAST(ROUND(AVG(CASE WHEN f.ResultSpf = '3' THEN 100.0 ELSE 0 END), 1) AS FLOAT) AS HomeWinPct,
       CAST(ROUND(AVG(CASE WHEN f.ResultSpf = '1' THEN 100.0 ELSE 0 END), 1) AS FLOAT) AS DrawPct,
       CAST(ROUND(AVG(CASE WHEN f.ResultSpf = '0' THEN 100.0 ELSE 0 END), 1) AS FLOAT) AS AwayWinPct
FROM m
JOIN dbo.FbMatch f ON f.MatchId = m.MatchId AND f.Status = 3
WHERE m.OpenHome IS NOT NULL AND m.CloseHome IS NOT NULL
GROUP BY CASE WHEN m.CloseHome < m.OpenHome - 0.02 THEN N'主胜赔率下降'
              WHEN m.CloseHome > m.OpenHome + 0.02 THEN N'主胜赔率上升'
              ELSE N'基本持平' END
ORDER BY COUNT(*) DESC");

        var ah = await conn.QueryAsync(@"
WITH m AS (
    SELECT MatchId,
           AVG(CASE WHEN IsOpening = 1 THEN Handicap END) AS OpenHcp,
           AVG(CASE WHEN IsOpening = 0 THEN Handicap END) AS CloseHcp
    FROM dbo.FbOdds WHERE OddsType = 'AH' AND CompanyId > 0
    GROUP BY MatchId
)
SELECT CASE WHEN m.CloseHcp < m.OpenHcp - 0.2 THEN N'盘口加深（更看好主队）'
            WHEN m.CloseHcp > m.OpenHcp + 0.2 THEN N'盘口变浅'
            ELSE N'盘口稳定' END AS Direction,
       COUNT(*) AS Matches,
       CAST(ROUND(AVG(CASE WHEN f.HomeScore + m.CloseHcp - f.AwayScore > 0 THEN 100.0 ELSE 0 END), 1) AS FLOAT) AS HomeCoverPct,
       CAST(ROUND(AVG(CASE WHEN f.ResultSpf = '3' THEN 100.0 ELSE 0 END), 1) AS FLOAT) AS HomeWinPct
FROM m
JOIN dbo.FbMatch f ON f.MatchId = m.MatchId AND f.Status = 3
WHERE m.OpenHcp IS NOT NULL AND m.CloseHcp IS NOT NULL
GROUP BY CASE WHEN m.CloseHcp < m.OpenHcp - 0.2 THEN N'盘口加深（更看好主队）'
              WHEN m.CloseHcp > m.OpenHcp + 0.2 THEN N'盘口变浅'
              ELSE N'盘口稳定' END
ORDER BY COUNT(*) DESC");

        return new { eu = eu.ToList(), ah = ah.ToList() };
    }

    /// <summary>初盘 → 终盘的平均变化（按玩法聚合），用于验证数据有效性。</summary>
    public async Task<List<dynamic>> GetMovementStatsAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync(@"
WITH o AS (
    SELECT MatchId, CompanyId, OddsType,
           MAX(CASE WHEN IsOpening = 1 THEN HomeWin END)  AS OpenHome,
           MAX(CASE WHEN IsOpening = 1 THEN Draw END)     AS OpenDraw,
           MAX(CASE WHEN IsOpening = 1 THEN AwayWin END)  AS OpenAway,
           MAX(CASE WHEN IsOpening = 0 THEN HomeWin END)  AS CloseHome,
           MAX(CASE WHEN IsOpening = 0 THEN Draw END)     AS CloseDraw,
           MAX(CASE WHEN IsOpening = 0 THEN AwayWin END)  AS CloseAway,
           MAX(CASE WHEN IsOpening = 1 THEN Handicap END) AS OpenHcp,
           MAX(CASE WHEN IsOpening = 0 THEN Handicap END) AS CloseHcp,
           MAX(CASE WHEN IsOpening = 1 THEN TotalLine END) AS OpenLine,
           MAX(CASE WHEN IsOpening = 0 THEN TotalLine END) AS CloseLine
    FROM dbo.FbOdds WHERE CompanyId > 0
    GROUP BY MatchId, CompanyId, OddsType
)
SELECT OddsType,
       COUNT(*) AS Samples,
       CAST(ROUND(AVG(CASE WHEN OddsType = 'EU' AND CloseHome <> OpenHome THEN 1.0 ELSE 0 END) * 100, 2) AS FLOAT) AS HomeChangedPct,
       CAST(ROUND(AVG(CASE WHEN OddsType = 'AH' AND CloseHcp <> OpenHcp THEN 1.0 ELSE 0 END) * 100, 2) AS FLOAT) AS LineChangedPct,
       CAST(ROUND(AVG(CASE WHEN OddsType = 'OU' AND CloseLine <> OpenLine THEN 1.0 ELSE 0 END) * 100, 2) AS FLOAT) AS TotalChangedPct,
       CAST(ROUND(AVG(CloseHome - OpenHome), 4) AS FLOAT) AS AvgHomeDelta
FROM o GROUP BY OddsType");
        return rows.ToList();
    }
}
