using System.Globalization;
using System.Text;
using System.Text.Json;
using AiFootBall.Core.Models;
using Microsoft.Data.SqlClient;

// 只读预跑：导出 FbBdSpfPick 双概率已结算样本 → 评估。不写库、不改 Current、不宣布验收通过。
var outDir = args.ElementAtOrDefault(0)
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        "北单验收评估工具-WinSev25Data-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
Directory.CreateDirectory(outDir);

var exportPath = Path.Combine(outDir, "fbbdspfpick-dualprob-settled-export.csv");
var detailPath = Path.Combine(outDir, "dualprob-eval-detail.csv");
var summaryPath = Path.Combine(outDir, "dualprob-eval-summary.json");

Console.WriteLine($"outDir={outDir}");
var queriedAt = DateTime.Now;
var rows = await ExportAndLoadAsync(exportPath);
Console.WriteLine($"loaded={rows.Count} queriedAt={queriedAt:yyyy-MM-dd HH:mm:ss}");

// 确认未改冻结证据
var beforeSamples = BdTicketAcceptance.Current.DualProbSettledSamples;
var summary = BdDualProbAcceptanceEval.Evaluate(rows);
if (!ReferenceEquals(BdTicketAcceptance.Current, BdTicketAcceptance.WinSev25Data_20261214)
    && BdTicketAcceptance.Current.DualProbSettledSamples != beforeSamples)
    throw new InvalidOperationException("Current evidence mutated");

WriteDetail(detailPath, rows, summary);
var monoIntervals = BdDualProbAcceptanceEval.DescribeObservedMonotonicity(summary.IntervalBuckets);
var monoQuantile = BdDualProbAcceptanceEval.DescribeObservedMonotonicity(summary.QuantileBuckets);

var payload = new
{
    machine = "WinSev25Data",
    zone = "Asia/Shanghai",
    queriedAt = queriedAt.ToString("yyyy-MM-dd HH:mm:ss"),
    kind = "预跑只验证流程，不是验收；样本不足 200；分档边界待用户确认",
    frozenEvidenceUntouched = new
    {
        DualProbSettledSamples = BdTicketAcceptance.Current.DualProbSettledSamples,
        EdgeBucketsMonotonicOrInconclusive = BdTicketAcceptance.Current.EdgeBucketsMonotonicOrInconclusive,
        PositiveExpectationProven = BdTicketAcceptance.Current.PositiveExpectationProven,
        Passed = BdTicketAcceptance.Current.Passed
    },
    minFloor = BdTicketAcceptance.MinDualProbSettledSamples,
    summary,
    observedMonotonicityIntervals = monoIntervals,
    observedMonotonicityQuantiles = monoQuantile,
    snapshotReplayReferenceNotMerged = new
    {
        note = "17:03 快照参考回放，非双概率验收样本，未并入",
        sample = 355,
        edgePosRoi = 1.0255m,
        edgeNonPosRoi = 1.1114m
    },
    artifacts = new { exportPath, detailPath, summaryPath }
};

await File.WriteAllTextAsync(summaryPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(new
{
    sample = summary.SampleCount,
    steady = summary.SteadyCount,
    reverse = summary.ReverseCount,
    hits = summary.Hits,
    hitRate = summary.HitRatePct,
    roi = summary.RoiFinal,
    avgPxSp = summary.AvgPxSp,
    belowFloor = summary.SampleBelowFloor,
    missSp = summary.HitMissingFinalOdds,
    summaryPath
}));

static async Task<List<BdDualProbAcceptanceEval.BetRow>> ExportAndLoadAsync(string path)
{
    var prodPath = @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\deploy-package\app\api\appsettings.json";
    var json = await File.ReadAllTextAsync(prodPath);
    var cs = System.Text.RegularExpressions.Regex.Match(json, @"""AiFootBall""\s*:\s*""([^""]+)""").Groups[1].Value;
    await using var conn = new SqlConnection(cs);
    await conn.OpenAsync();
    await using (var nameCmd = conn.CreateCommand())
    {
        nameCmd.CommandText = "SELECT DB_NAME()";
        var db = (string)(await nameCmd.ExecuteScalarAsync())!;
        if (!string.Equals(db, "AiFootBall", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("unexpected db " + db);
    }

    await using var cmd = conn.CreateCommand();
    cmd.CommandTimeout = 120;
    cmd.CommandText = @"
SELECT PickId, PickDate, Kind, MatchId, MatchNo, HomeTeam, AwayTeam,
       HandicapSide, Side, Handicap,
       HandicapModelProb, HandicapMarketProb, Hit, FinalOdds, HandicapOdds
FROM dbo.FbBdSpfPick
WHERE SettledAt IS NOT NULL
  AND HandicapModelProb IS NOT NULL
  AND HandicapMarketProb IS NOT NULL
ORDER BY PickId";
    await using var r = await cmd.ExecuteReaderAsync();
    var list = new List<BdDualProbAcceptanceEval.BetRow>();
    while (await r.ReadAsync())
    {
        char? ParseSide(int i)
        {
            if (r.IsDBNull(i)) return null;
            var v = r.GetValue(i);
            if (v is string s && s.Length > 0) return s[0];
            if (v is char c) return c;
            return Convert.ToString(v, CultureInfo.InvariantCulture) is { Length: > 0 } t ? t[0] : null;
        }
        list.Add(new BdDualProbAcceptanceEval.BetRow(
            Convert.ToInt64(r.GetValue(0)),
            r.IsDBNull(1) ? null : r.GetDateTime(1),
            r.IsDBNull(2) ? null : r.GetString(2),
            r.IsDBNull(3) ? null : Convert.ToInt64(r.GetValue(3)),
            r.IsDBNull(4) ? null : Convert.ToString(r.GetValue(4), CultureInfo.InvariantCulture),
            r.IsDBNull(5) ? null : r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6),
            ParseSide(7), ParseSide(8),
            r.IsDBNull(9) ? null : r.GetDecimal(9),
            r.GetDecimal(10), r.GetDecimal(11),
            r.IsDBNull(12) ? null : Convert.ToBoolean(r.GetValue(12)),
            r.IsDBNull(13) ? null : r.GetDecimal(13),
            ResultSp: null,
            r.IsDBNull(14) ? null : r.GetDecimal(14)));
    }
    await r.CloseAsync();

    // 只读对照 FinalOdds vs ResultSp（按 MatchId 唯一完场）
    var midList = list.Where(x => x.MatchId is > 0 && x.Hit == true && x.FinalOdds is not null)
        .Select(x => x.MatchId!.Value).Distinct().ToList();
    var spByMid = new Dictionary<long, decimal>();
    foreach (var chunk in midList.Chunk(80))
    {
        await using var c2 = conn.CreateCommand();
        c2.CommandTimeout = 120;
        c2.CommandText = $@"
SELECT MatchId, MIN(ResultSp), COUNT(DISTINCT ResultSp)
FROM dbo.FbBdHistory
WHERE HomeScore IS NOT NULL AND AwayScore IS NOT NULL AND ResultSp IS NOT NULL
  AND MatchId IN ({string.Join(",", chunk)})
GROUP BY MatchId";
        await using var sr = await c2.ExecuteReaderAsync();
        while (await sr.ReadAsync())
        {
            if (Convert.ToInt32(sr.GetValue(2)) == 1)
                spByMid[Convert.ToInt64(sr.GetValue(0))] = sr.GetDecimal(1);
        }
    }

    for (var i = 0; i < list.Count; i++)
    {
        var row = list[i];
        if (row.MatchId is long mid && spByMid.TryGetValue(mid, out var sp))
            list[i] = row with { ResultSp = sp };
    }

    await using var sw = new StreamWriter(path, false, new UTF8Encoding(true));
    await sw.WriteLineAsync("PickId,PickDate,Kind,MatchId,MatchNo,HomeTeam,AwayTeam,HandicapSide,Side,Handicap,HandicapModelProb,HandicapMarketProb,Hit,FinalOdds,HandicapOdds,ResultSp");
    static string esc(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    static string d(decimal? x) => x?.ToString(CultureInfo.InvariantCulture) ?? "";
    static string dt(DateTime? x) => x?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
    foreach (var row in list)
    {
        await sw.WriteLineAsync(string.Join(",",
            row.PickId, dt(row.PickDate), esc(row.Kind), row.MatchId, esc(row.MatchNo), esc(row.HomeTeam), esc(row.AwayTeam),
            row.HandicapSide, row.Side, d(row.Handicap),
            d(row.HandicapModelProb), d(row.HandicapMarketProb),
            row.Hit, d(row.FinalOdds), d(row.HandicapOdds), d(row.ResultSp)));
    }
    return list;
}

static void WriteDetail(string path, List<BdDualProbAcceptanceEval.BetRow> rows, BdDualProbAcceptanceEval.Summary _)
{
    using var sw = new StreamWriter(path, false, new UTF8Encoding(true));
    sw.WriteLine("PickId,PickDate,Kind,MatchId,MatchNo,Home,Away,Side,Handicap,ModelProbPct,MarketProbPct,EdgePoints,Hit,FinalOdds,ResultSp,FinalOddsMatchesResultSp,ModelProbDecimal,PxSp");
    foreach (var r in rows)
    {
        var edge = BdDualProbAcceptanceEval.EdgePoints(r.HandicapModelProb, r.HandicapMarketProb);
        var side = BdDualProbAcceptanceEval.ResolveSide(r.HandicapSide, r.Side);
        var matchSp = r.FinalOdds is decimal fo && r.ResultSp is decimal rs ? (fo == rs ? "Y" : "N") : "";
        var p = BdDualProbAcceptanceEval.ModelProbDecimal(r.HandicapModelProb);
        var px = r.Hit == true && r.FinalOdds is > 1m ? p * r.FinalOdds.Value : (decimal?)null;
        static string esc(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        static string d(decimal? x) => x?.ToString(CultureInfo.InvariantCulture) ?? "";
        sw.WriteLine(string.Join(",",
            r.PickId, r.PickDate?.ToString("yyyy-MM-dd"), esc(r.Kind), r.MatchId, esc(r.MatchNo),
            esc(r.HomeTeam), esc(r.AwayTeam), side, d(r.Handicap),
            d(r.HandicapModelProb), d(r.HandicapMarketProb), d(edge),
            r.Hit, d(r.FinalOdds), d(r.ResultSp), matchSp, d(p), d(px)));
    }
}
