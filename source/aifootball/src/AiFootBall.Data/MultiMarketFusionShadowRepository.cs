using AiFootBall.Core.Models;
using Dapper;

namespace AiFootBall.Data;

/// <summary>
/// 纯只读辅助仓储：
///   1) 为 <see cref="MilkPickMath.SuggestJqAdjacent"/> 提供每场最新 JQ 邻档盘口赔率（按 1/odds 比较概率）；
///   2) 运行 EU+AH+OU 多盘口 Logistic 融合的**只读影子对照**报表（不改动任何正式推荐）。
/// </summary>
public sealed class MultiMarketFusionShadowRepository
{
    private readonly SqlConnectionFactory _factory;

    public MultiMarketFusionShadowRepository(SqlConnectionFactory factory) => _factory = factory;

    /// <summary>读取指定场次最新的竞彩总进球（JQ）各档位赔率：MatchId → (OptionCode → Odds)。</summary>
    public async Task<Dictionary<long, Dictionary<string, decimal>>> GetLatestJqOddsByMatchAsync(
        IReadOnlyCollection<long> matchIds, CancellationToken ct = default)
    {
        var result = new Dictionary<long, Dictionary<string, decimal>>();
        if (matchIds.Count == 0) return result;

        var ids = matchIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0) return result;

        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<JqOddsRow>(new CommandDefinition(
            @"WITH L AS (
                  SELECT h.MatchId, h.OptionCode, h.Odds,
                         ROW_NUMBER() OVER (PARTITION BY h.MatchId, h.OptionCode ORDER BY h.CapturedAt DESC, h.Id DESC) AS rn
                  FROM dbo.FbJcOddsHistory h
                  JOIN dbo.FbMatch m ON m.MatchId = h.MatchId
                  WHERE h.PlayType = 'JQ' AND h.Odds > 1 AND h.MatchId IN @ids
                    AND m.MatchTime IS NOT NULL AND h.CapturedAt <= m.MatchTime
              )
              SELECT MatchId, OptionCode, Odds FROM L WHERE rn = 1",
            new { ids }, cancellationToken: ct));

        foreach (var r in rows)
        {
            if (!result.TryGetValue(r.MatchId, out var map))
                result[r.MatchId] = map = new Dictionary<string, decimal>(StringComparer.Ordinal);
            map[r.OptionCode] = r.Odds;
        }
        return result;
    }

    /// <summary>批量读取指定场次最新的赛前 500 大小球盘口（CompanyId=0, IsOpening=0, CapturedAt &lt;= MatchTime）。</summary>
    public async Task<Dictionary<long, decimal>> GetPreKickOuLinesByMatchAsync(
        IReadOnlyCollection<long> matchIds, CancellationToken ct = default)
    {
        var result = new Dictionary<long, decimal>();
        if (matchIds.Count == 0) return result;

        var ids = matchIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0) return result;

        await using var conn = await _factory.OpenAsync(ct);
        foreach (var chunk in ids.Chunk(1000))
        {
            var rows = await conn.QueryAsync<(long MatchId, decimal TotalLine)>(new CommandDefinition(
                @"WITH OU AS (
                      SELECT o.MatchId, o.TotalLine,
                             ROW_NUMBER() OVER (PARTITION BY o.MatchId ORDER BY o.CapturedAt DESC) AS rn
                      FROM dbo.FbOdds o
                      JOIN dbo.FbMatch m ON m.MatchId = o.MatchId
                      WHERE o.OddsType = 'OU' AND o.CompanyId = 0 AND o.IsOpening = 0
                        AND o.TotalLine IS NOT NULL AND m.MatchTime IS NOT NULL
                        AND o.CapturedAt <= m.MatchTime AND o.MatchId IN @ids
                  )
                  SELECT MatchId, TotalLine FROM OU WHERE rn = 1",
                new { ids = chunk }, cancellationToken: ct));
            foreach (var r in rows) result[r.MatchId] = r.TotalLine;
        }
        return result;
    }

    /// <summary>
    /// 只读影子对照：在近 N 天已完场且具备完整 EU+AH+OU（初盘+即时）盘口的比赛上，
    /// 对比 EU 收盘市场 vs <see cref="MultiMarketFusionModel"/> 的 LogLoss、Brier 与命中率。
    /// </summary>
    public async Task<FusionShadowReport> GetShadowReportAsync(int days = 30, CancellationToken ct = default)
    {
        var n = Math.Clamp(days, 1, 180);
        await using var conn = await _factory.OpenAsync(ct);
        var rows = (await conn.QueryAsync<FusionRow>(new CommandDefinition(
            @"WITH FM AS (
                  SELECT MatchId, MatchTime, CAST(HomeScore AS int) AS HomeScore, CAST(AwayScore AS int) AS AwayScore
                  FROM dbo.FbMatch
                  WHERE HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                    AND MatchTime >= '2026-11-14'
                    AND MatchTime >= DATEADD(day, -@n, CAST(SYSDATETIME() AS DATE))
              ),
              EU AS (
                  SELECT o.MatchId,
                    AVG(CASE WHEN o.IsOpening=1 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.HomeWin)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuOPh,
                    AVG(CASE WHEN o.IsOpening=1 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.Draw)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuOPd,
                    AVG(CASE WHEN o.IsOpening=1 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.AwayWin)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuOPa,
                    AVG(CASE WHEN o.IsOpening=0 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.HomeWin)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuCPh,
                    AVG(CASE WHEN o.IsOpening=0 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.Draw)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuCPd,
                    AVG(CASE WHEN o.IsOpening=0 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.AwayWin)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuCPa,
                    STDEV(CASE WHEN o.IsOpening=0 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.HomeWin)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuStdPh,
                    STDEV(CASE WHEN o.IsOpening=0 AND o.HomeWin>1 AND o.Draw>1 AND o.AwayWin>1 THEN (1.0/o.AwayWin)/((1.0/o.HomeWin)+(1.0/o.Draw)+(1.0/o.AwayWin)) END) AS EuStdPa,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.ReturnRate AS float) END) AS EuRet,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.KellyWin AS float) END) AS EuKh,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.KellyDraw AS float) END) AS EuKd,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.KellyLoss AS float) END) AS EuKa,
                    COUNT(DISTINCT CASE WHEN o.IsOpening=0 THEN o.CompanyId END) AS EuN
                  FROM dbo.FbOdds o JOIN FM ON FM.MatchId = o.MatchId
                  WHERE o.OddsType='EU' AND o.CapturedAt <= FM.MatchTime
                  GROUP BY o.MatchId
              ),
              AH AS (
                  SELECT o.MatchId,
                    AVG(CASE WHEN o.IsOpening=1 THEN CAST(o.Handicap AS float) END) AS AhOLine,
                    AVG(CASE WHEN o.IsOpening=1 THEN CAST(o.HomeWater AS float) END) AS AhOHw,
                    AVG(CASE WHEN o.IsOpening=1 THEN CAST(o.AwayWater AS float) END) AS AhOAw,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.Handicap AS float) END) AS AhCLine,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.HomeWater AS float) END) AS AhCHw,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.AwayWater AS float) END) AS AhCAw,
                    STDEV(CASE WHEN o.IsOpening=0 THEN CAST(o.Handicap AS float) END) AS AhStdLine,
                    STDEV(CASE WHEN o.IsOpening=0 THEN CAST(o.HomeWater AS float) END) AS AhStdHw,
                    COUNT(DISTINCT CASE WHEN o.IsOpening=0 THEN o.CompanyId END) AS AhN
                  FROM dbo.FbOdds o JOIN FM ON FM.MatchId = o.MatchId
                  WHERE o.OddsType='AH' AND o.CapturedAt <= FM.MatchTime
                  GROUP BY o.MatchId
              ),
              OU AS (
                  SELECT o.MatchId,
                    AVG(CASE WHEN o.IsOpening=1 THEN CAST(o.TotalLine AS float) END) AS OuOLine,
                    AVG(CASE WHEN o.IsOpening=1 THEN CAST(o.OverWater AS float) END) AS OuOOw,
                    AVG(CASE WHEN o.IsOpening=1 THEN CAST(o.UnderWater AS float) END) AS OuOUw,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.TotalLine AS float) END) AS OuCLine,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.OverWater AS float) END) AS OuCOw,
                    AVG(CASE WHEN o.IsOpening=0 THEN CAST(o.UnderWater AS float) END) AS OuCUw,
                    STDEV(CASE WHEN o.IsOpening=0 THEN CAST(o.TotalLine AS float) END) AS OuStdLine,
                    STDEV(CASE WHEN o.IsOpening=0 THEN CAST(o.OverWater AS float) END) AS OuStdOw,
                    COUNT(DISTINCT CASE WHEN o.IsOpening=0 THEN o.CompanyId END) AS OuN
                  FROM dbo.FbOdds o JOIN FM ON FM.MatchId = o.MatchId
                  WHERE o.OddsType='OU' AND o.CapturedAt <= FM.MatchTime
                  GROUP BY o.MatchId
              )
              SELECT fm.MatchId, fm.MatchTime, fm.HomeScore, fm.AwayScore,
                     EU.EuOPh, EU.EuOPd, EU.EuOPa, EU.EuCPh, EU.EuCPd, EU.EuCPa,
                     EU.EuStdPh, EU.EuStdPa, EU.EuRet, EU.EuKh, EU.EuKd, EU.EuKa,
                     AH.AhOLine, AH.AhOHw, AH.AhOAw, AH.AhCLine, AH.AhCHw, AH.AhCAw, AH.AhStdLine, AH.AhStdHw,
                     OU.OuOLine, OU.OuOOw, OU.OuOUw, OU.OuCLine, OU.OuCOw, OU.OuCUw, OU.OuStdLine, OU.OuStdOw
              FROM FM fm
              JOIN EU ON EU.MatchId = fm.MatchId
              JOIN AH ON AH.MatchId = fm.MatchId
              JOIN OU ON OU.MatchId = fm.MatchId
              WHERE EU.EuOPh IS NOT NULL AND EU.EuCPh IS NOT NULL
                AND AH.AhOLine IS NOT NULL AND AH.AhCLine IS NOT NULL
                AND OU.OuOLine IS NOT NULL AND OU.OuCLine IS NOT NULL
                AND EU.EuN >= 5 AND AH.AhN >= 3 AND OU.OuN >= 3",
            new { n }, cancellationToken: ct))).ToList();

        int count = 0, hitBase = 0, hitFusion = 0, flipCount = 0, flipBaseHit = 0, flipFusionHit = 0;
        double llBase = 0, llFusion = 0, brierBase = 0, brierFusion = 0;

        foreach (var r in rows)
        {
            var input = new MultiMarketOddsInput(
                r.EuOPh, r.EuOPd, r.EuOPa, r.EuCPh, r.EuCPd, r.EuCPa,
                r.EuStdPh ?? double.NaN, r.EuStdPa ?? double.NaN, r.EuRet ?? double.NaN,
                r.EuKh ?? double.NaN, r.EuKd ?? double.NaN, r.EuKa ?? double.NaN,
                r.AhOLine, r.AhOHw ?? double.NaN, r.AhOAw ?? double.NaN, r.AhCLine, r.AhCHw ?? double.NaN, r.AhCAw ?? double.NaN,
                r.AhStdLine ?? double.NaN, r.AhStdHw ?? double.NaN,
                r.OuOLine, r.OuOOw ?? double.NaN, r.OuOUw ?? double.NaN, r.OuCLine, r.OuCOw ?? double.NaN, r.OuCUw ?? double.NaN,
                r.OuStdLine ?? double.NaN, r.OuStdOw ?? double.NaN);
            if (MultiMarketFusionModel.Predict(input) is not { } pred) continue;

            int y = r.HomeScore > r.AwayScore ? 0 : (r.HomeScore == r.AwayScore ? 1 : 2);
            double[] bp = { pred.BaseHome, pred.BaseDraw, pred.BaseAway };
            double[] fp = { pred.Home, pred.Draw, pred.Away };

            llBase -= Math.Log(Math.Clamp(bp[y], 1e-6, 1 - 1e-6));
            llFusion -= Math.Log(Math.Clamp(fp[y], 1e-6, 1 - 1e-6));
            for (int k = 0; k < 3; k++)
            {
                double t = k == y ? 1 : 0;
                brierBase += (t - bp[k]) * (t - bp[k]);
                brierFusion += (t - fp[k]) * (t - fp[k]);
            }

            int pickBase = ArgMax3(bp[0], bp[1], bp[2]);
            int pickFusion = ArgMax3(fp[0], fp[1], fp[2]);
            if (pickBase == y) hitBase++;
            if (pickFusion == y) hitFusion++;
            if (pickBase != pickFusion)
            {
                flipCount++;
                if (pickBase == y) flipBaseHit++;
                if (pickFusion == y) flipFusionHit++;
            }
            count++;
        }

        return new FusionShadowReport
        {
            ModelVersion = MultiMarketFusionModel.Version,
            Days = n,
            Matches = count,
            EuCloseLogLoss = count > 0 ? Math.Round(llBase / count, 5) : 0,
            FusionLogLoss = count > 0 ? Math.Round(llFusion / count, 5) : 0,
            DeltaLogLoss = count > 0 ? Math.Round((llFusion - llBase) / count, 5) : 0,
            EuCloseBrier = count > 0 ? Math.Round(brierBase / count, 5) : 0,
            FusionBrier = count > 0 ? Math.Round(brierFusion / count, 5) : 0,
            EuCloseHitRatePct = count > 0 ? Math.Round(100.0 * hitBase / count, 2) : 0,
            FusionHitRatePct = count > 0 ? Math.Round(100.0 * hitFusion / count, 2) : 0,
            FlipMatches = flipCount,
            FlipBaseHits = flipBaseHit,
            FlipFusionHits = flipFusionHit,
            Note = "纯只读影子对照（不改动正式推荐）；2026-11-14 之前的样本位于离线训练集，评估泛化请看近 30~45 天未见比赛。"
        };
    }

    /// <summary>
    /// 纯只读 JQ 大小球条件基线影子对照：统计近 N 天官方已发布 JQ 推荐的赛前 OU 覆盖、
    /// 若按 <see cref="JqOuLineBaseline"/> 选主档有多少场会改判，以及已结算子集的表现（不改动正式推荐）。
    /// </summary>
    public async Task<JqOuShadowReport> GetJqOuShadowReportAsync(int days = 60, CancellationToken ct = default)
    {
        var n = Math.Clamp(days, 1, 180);
        await using var conn = await _factory.OpenAsync(ct);
        var rows = (await conn.QueryAsync<JqOuShadowRow>(new CommandDefinition(
            @"WITH JQ AS (
                  SELECT p.PickDate, p.MatchId, p.MatchNo, p.OptionCode, p.Odds, p.Hit, p.ActualScore,
                         ROW_NUMBER() OVER (PARTITION BY p.PickDate, p.MatchId, p.OptionCode ORDER BY p.PickId ASC) AS rn
                  FROM dbo.FbMilkPick p
                  JOIN dbo.FbMilkRun r ON r.RunId = p.RunId AND r.Status = 'success'
                  WHERE p.PlayType = 'JQ' AND p.Voided = 0
                    AND p.PickDate >= DATEADD(day, -@n, CAST(SYSDATETIME() AS DATE))
              ),
              OU AS (
                  SELECT o.MatchId, o.TotalLine,
                         ROW_NUMBER() OVER (PARTITION BY o.MatchId ORDER BY o.CapturedAt DESC) AS rn
                  FROM dbo.FbOdds o
                  JOIN dbo.FbMatch m ON m.MatchId = o.MatchId
                  WHERE o.OddsType = 'OU' AND o.CompanyId = 0 AND o.IsOpening = 0
                    AND o.TotalLine IS NOT NULL AND o.CapturedAt <= m.MatchTime
              )
              SELECT j.PickDate, j.MatchId, j.MatchNo, j.OptionCode, j.Odds, j.Hit,
                     m.HomeScore, m.AwayScore, ou.TotalLine
              FROM JQ j
              LEFT JOIN dbo.FbMatch m ON m.MatchId = j.MatchId
              LEFT JOIN OU ou ON ou.MatchId = j.MatchId AND ou.rn = 1
              WHERE j.rn = 1
              ORDER BY j.PickDate DESC, j.MatchId DESC",
            new { n }, cancellationToken: ct))).ToList();

        var items = new List<JqOuShadowItem>(rows.Count);
        int withOu = 0, wouldSwitch = 0, settledWithOu = 0, currHits = 0, condHits = 0;
        int settledFlat = 0, hitsFlat = 0, settledSharp = 0, hitsSharp = 0;

        foreach (var r in rows)
        {
            var bucket = JqOuLineBaseline.BucketName(r.TotalLine);
            var condTop = JqOuLineBaseline.TopOptionCode(r.TotalLine);
            var condPct = JqOuLineBaseline.Pct(r.TotalLine, r.OptionCode);
            var hasOu = r.TotalLine is > 0m;
            if (hasOu) withOu++;
            var switched = hasOu && !string.Equals(r.OptionCode, condTop, StringComparison.Ordinal);
            if (switched) wouldSwitch++;

            bool? condHit = null;
            if (hasOu && r.Hit is not null)
            {
                settledWithOu++;
                if (r.Hit == true) currHits++;
                if (r.TotalLine!.Value >= BoardCuratedDisplay.MaxJqCuratedOuLine)
                {
                    settledFlat++;
                    if (r.Hit == true) hitsFlat++;
                }
                else
                {
                    settledSharp++;
                    if (r.Hit == true) hitsSharp++;
                }
                if (r.HomeScore is int hs && r.AwayScore is int as_)
                {
                    var totalGoals = hs + as_;
                    var topGoals = int.TryParse(condTop, out var tg) ? tg : -1;
                    condHit = topGoals >= 7 ? totalGoals >= 7 : totalGoals == topGoals;
                    if (condHit == true) condHits++;
                }
            }

            items.Add(new JqOuShadowItem
            {
                PickDate = r.PickDate.ToString("yyyy-MM-dd"),
                MatchId = r.MatchId,
                MatchNo = r.MatchNo ?? "",
                PickedCode = r.OptionCode,
                Odds = r.Odds,
                TotalLine = r.TotalLine,
                OuBucket = bucket,
                CondPct = condPct,
                CondTopCode = condTop,
                WouldSwitch = switched,
                Hit = r.Hit,
                CondTopHit = condHit
            });
        }

        return new JqOuShadowReport
        {
            Days = n,
            TotalPicks = rows.Count,
            WithPreOu = withOu,
            WouldSwitchCount = wouldSwitch,
            SettledWithOu = settledWithOu,
            CurrHitsWithOu = currHits,
            CondTopHitsWithOu = condHits,
            SettledFlatOu = settledFlat,
            HitsFlatOu = hitsFlat,
            SettledSharpOu = settledSharp,
            HitsSharpOu = hitsSharp,
            Note = "后台全量记账对照：display=curated 已默认过滤 OU>=3.25 大球摊平局，display=all 仍保留全量。",
            RecentItems = items.Take(20).ToList()
        };
    }

    private static int ArgMax3(double a, double b, double c) => a >= b && a >= c ? 0 : (b >= c ? 1 : 2);

    private sealed class JqOuShadowRow
    {
        public DateTime PickDate { get; set; }
        public long MatchId { get; set; }
        public string? MatchNo { get; set; }
        public string OptionCode { get; set; } = "";
        public decimal Odds { get; set; }
        public bool? Hit { get; set; }
        public int? HomeScore { get; set; }
        public int? AwayScore { get; set; }
        public decimal? TotalLine { get; set; }
    }

    private sealed class JqOddsRow
    {
        public long MatchId { get; set; }
        public string OptionCode { get; set; } = "";
        public decimal Odds { get; set; }
    }

    private sealed class FusionRow
    {
        public long MatchId { get; set; }
        public DateTime MatchTime { get; set; }
        public int HomeScore { get; set; }
        public int AwayScore { get; set; }
        public double EuOPh { get; set; }
        public double EuOPd { get; set; }
        public double EuOPa { get; set; }
        public double EuCPh { get; set; }
        public double EuCPd { get; set; }
        public double EuCPa { get; set; }
        public double? EuStdPh { get; set; }
        public double? EuStdPa { get; set; }
        public double? EuRet { get; set; }
        public double? EuKh { get; set; }
        public double? EuKd { get; set; }
        public double? EuKa { get; set; }
        public double AhOLine { get; set; }
        public double? AhOHw { get; set; }
        public double? AhOAw { get; set; }
        public double AhCLine { get; set; }
        public double? AhCHw { get; set; }
        public double? AhCAw { get; set; }
        public double? AhStdLine { get; set; }
        public double? AhStdHw { get; set; }
        public double OuOLine { get; set; }
        public double? OuOOw { get; set; }
        public double? OuOUw { get; set; }
        public double OuCLine { get; set; }
        public double? OuCOw { get; set; }
        public double? OuCUw { get; set; }
        public double? OuStdLine { get; set; }
        public double? OuStdOw { get; set; }
    }
}

public sealed class FusionShadowReport
{
    public string ModelVersion { get; set; } = "";
    public int Days { get; set; }
    public int Matches { get; set; }
    public double EuCloseLogLoss { get; set; }
    public double FusionLogLoss { get; set; }
    public double DeltaLogLoss { get; set; }
    public double EuCloseBrier { get; set; }
    public double FusionBrier { get; set; }
    public double EuCloseHitRatePct { get; set; }
    public double FusionHitRatePct { get; set; }
    public int FlipMatches { get; set; }
    public int FlipBaseHits { get; set; }
    public int FlipFusionHits { get; set; }
    public string Note { get; set; } = "";
}

public sealed class JqOuShadowReport
{
    public int Days { get; set; }
    public int TotalPicks { get; set; }
    public int WithPreOu { get; set; }
    public int WouldSwitchCount { get; set; }
    public int SettledWithOu { get; set; }
    public int CurrHitsWithOu { get; set; }
    public int CondTopHitsWithOu { get; set; }
    public int SettledFlatOu { get; set; }
    public int HitsFlatOu { get; set; }
    public int SettledSharpOu { get; set; }
    public int HitsSharpOu { get; set; }
    public string Note { get; set; } = "";
    public List<JqOuShadowItem> RecentItems { get; set; } = new();
}

public sealed class JqOuShadowItem
{
    public string PickDate { get; set; } = "";
    public long MatchId { get; set; }
    public string MatchNo { get; set; } = "";
    public string PickedCode { get; set; } = "";
    public decimal Odds { get; set; }
    public decimal? TotalLine { get; set; }
    public string OuBucket { get; set; } = "";
    public decimal? CondPct { get; set; }
    public string CondTopCode { get; set; } = "";
    public bool WouldSwitch { get; set; }
    public bool? Hit { get; set; }
    public bool? CondTopHit { get; set; }
}
