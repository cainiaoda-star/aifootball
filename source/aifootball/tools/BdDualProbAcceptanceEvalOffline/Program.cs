using System.Globalization;
using System.Text;
using System.Text.Json;
using AiFootBall.Core.Models;
using Microsoft.Data.SqlClient;

// 只读预跑（2026-12-15 17:17 口径）。不写库、不回填 FinalOdds、不改 Current。
var outDir = args.ElementAtOrDefault(0)
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        "北单验收评估口径落地-WinSev25Data-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
Directory.CreateDirectory(outDir);

var exportPath = Path.Combine(outDir, "fbbdspfpick-dualprob-settled-export.csv");
var detailPath = Path.Combine(outDir, "dualprob-eval-detail.csv");
var summaryPath = Path.Combine(outDir, "dualprob-eval-summary.json");

Console.WriteLine($"outDir={outDir}");
var queriedAt = DateTime.Now;
var rows = await LoadResolvedAsync(exportPath);
Console.WriteLine($"loaded={rows.Count} queriedAt={queriedAt:yyyy-MM-dd HH:mm:ss}");

var before = BdTicketAcceptance.Current.DualProbSettledSamples;
var summary = BdDualProbAcceptanceEval.Evaluate(rows);
if (BdTicketAcceptance.Current.DualProbSettledSamples != before)
    throw new InvalidOperationException("Current evidence mutated");

WriteDetail(detailPath, rows);
var payload = new
{
    machine = "WinSev25Data",
    zone = "Asia/Shanghai",
    queriedAt = queriedAt.ToString("yyyy-MM-dd HH:mm:ss"),
    kind = "预跑只验证流程，不是验收；样本不足 200 → 无法判定",
    acceptedPolicyAt = "2026-12-15 17:17 Asia/Shanghai 用户原话：按照你的建议来",
    coverageThreshold = new
    {
        minPaySpCoverage = BdDualProbAcceptanceEval.MinPaySpCoverage,
        userConfirmed = BdDualProbAcceptanceEval.CoverageThresholdUserConfirmed,
        source = "2026-12-15 用户授权安排的正式阈值 95%（非用户逐字）",
        compareUnrounded = true,
        coverageRatio = summary.FinalSpCoverageRatio,
        coveragePctDisplay = summary.FinalSpCoveragePct,
        coverageMeetsThreshold = summary.CoverageMeetsThreshold
    },
    compareTo_1711 = new
    {
        sample = 78,
        roiFinal = 0.483m,
        avgPxSp = 1.1925m,
        avgPxSpN = 14,
        hitMissingFinalOdds = 24,
        note = "本跑对缺 FinalOdds 命中只读匹配方向 ResultSp 入账"
    },
    frozenEvidenceUntouched = new
    {
        DualProbSettledSamples = BdTicketAcceptance.Current.DualProbSettledSamples,
        Passed = BdTicketAcceptance.Current.Passed
    },
    minFloor = BdTicketAcceptance.MinDualProbSettledSamples,
    summary,
    artifacts = new { exportPath, detailPath, summaryPath }
};
await File.WriteAllTextAsync(summaryPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(new
{
    sample = summary.SampleCount,
    steady = summary.SteadyCount,
    reverse = summary.ReverseCount,
    hits = summary.Hits,
    hitsWithPay = summary.HitsWithPaySp,
    miss = summary.HitMissingPaySp,
    amb = summary.HitAmbiguousPaySp,
    coveragePct = summary.FinalSpCoveragePct,
    coverageRatio = summary.FinalSpCoverageRatio,
    coverageMeets = summary.CoverageMeetsThreshold,
    minPaySpCoverage = BdDualProbAcceptanceEval.MinPaySpCoverage,
    roi = summary.RoiFinal,
    avgPxSp = summary.AvgPxSp,
    avgN = summary.AvgPxSpN,
    mono = summary.MonotonicityVerdict,
    posExp = summary.PositiveExpectationVerdict,
    paySources = summary.PaySources,
    summaryPath
}));

static async Task<List<BdDualProbAcceptanceEval.BetRow>> LoadResolvedAsync(string path)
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
SELECT PickId, PickDate, Kind, MatchId, MatchNo, HomeTeam, AwayTeam, MatchTime,
       HandicapSide, Side, Handicap,
       HandicapModelProb, HandicapMarketProb, Hit, FinalOdds, HandicapOdds
FROM dbo.FbBdSpfPick
WHERE SettledAt IS NOT NULL
  AND HandicapModelProb IS NOT NULL
  AND HandicapMarketProb IS NOT NULL
ORDER BY PickId";

    var raw = new List<(BdDualProbAcceptanceEval.BetRow Row, DateTime? MatchTime, char? Dir)>();
    await using (var r = await cmd.ExecuteReaderAsync())
    {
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
            var hside = ParseSide(8);
            var side = ParseSide(9);
            var dir = BdDualProbAcceptanceEval.ResolveSide(hside, side);
            var row = new BdDualProbAcceptanceEval.BetRow(
                Convert.ToInt64(r.GetValue(0)),
                r.IsDBNull(1) ? null : r.GetDateTime(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.IsDBNull(3) ? null : Convert.ToInt64(r.GetValue(3)),
                r.IsDBNull(4) ? null : Convert.ToString(r.GetValue(4), CultureInfo.InvariantCulture),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                hside, side,
                r.IsDBNull(10) ? null : r.GetDecimal(10),
                r.GetDecimal(11), r.GetDecimal(12),
                r.IsDBNull(13) ? null : Convert.ToBoolean(r.GetValue(13)),
                r.IsDBNull(14) ? null : r.GetDecimal(14),
                ResultSp: null,
                r.IsDBNull(15) ? null : r.GetDecimal(15));
            DateTime? mt = r.IsDBNull(7) ? (DateTime?)null : r.GetDateTime(7);
            raw.Add((row, mt, dir));
        }
    }

    // 为缺 FinalOdds 的命中只读查 ResultSp（方向 = ResultCode）
    var need = raw.Where(x => x.Row.Hit == true && x.Row.FinalOdds is not > 1m && x.Row.MatchId is > 0)
        .Select(x => x.Row.MatchId!.Value).Distinct().ToList();

    // MatchId → list of (ResultCode, ResultSp, Home, Away, EndTime)
    var hist = new Dictionary<long, List<(string Code, decimal Sp, string? Home, string? Away, DateTime? End)>>();
    foreach (var chunk in need.Chunk(80))
    {
        await using var hcmd = conn.CreateCommand();
        hcmd.CommandTimeout = 120;
        hcmd.CommandText = $@"
SELECT MatchId, ResultCode, ResultSp, HomeTeam, AwayTeam, EndTime
FROM dbo.FbBdHistory
WHERE MatchId IN ({string.Join(",", chunk)})
  AND ResultSp IS NOT NULL AND ResultSp > 1
  AND ResultCode IS NOT NULL";
        await using var hr = await hcmd.ExecuteReaderAsync();
        while (await hr.ReadAsync())
        {
            var mid = Convert.ToInt64(hr.GetValue(0));
            var code = Convert.ToString(hr.GetValue(1), CultureInfo.InvariantCulture) ?? "";
            var sp = hr.GetDecimal(2);
            var home = hr.IsDBNull(3) ? null : hr.GetString(3);
            var away = hr.IsDBNull(4) ? null : hr.GetString(4);
            var end = hr.IsDBNull(5) ? (DateTime?)null : hr.GetDateTime(5);
            if (!hist.TryGetValue(mid, out var list))
                hist[mid] = list = new List<(string, decimal, string?, string?, DateTime?)>();
            list.Add((code, sp, home, away, end));
        }
    }

    var resolved = new List<BdDualProbAcceptanceEval.BetRow>();
    foreach (var (row, mt, dir) in raw)
    {
        List<decimal>? candidates = null;
        decimal? resultSpForCompare = null;

        if (row.Hit == true && row.FinalOdds is > 1m)
        {
            // 对照：同 MatchId+方向的 ResultSp（若唯一）
            if (row.MatchId is long midFo && dir is char dirFo && hist.TryGetValue(midFo, out var rowsFo))
            {
                var same = rowsFo.Where(h => h.Code.Length > 0 && h.Code[0] == dirFo).Select(h => h.Sp).Distinct().ToList();
                if (same.Count == 1) resultSpForCompare = same[0];
            }
            var (payFo, srcFo) = BdDualProbAcceptanceEval.ResolvePaySp(true, row.FinalOdds, row.HandicapOdds, null);
            resolved.Add(row with { ResultSp = resultSpForCompare, ResolvedPaySp = payFo, PaySpSource = srcFo });
            continue;
        }

        if (row.Hit == true && row.FinalOdds is not > 1m)
        {
            candidates = new List<decimal>();
            if (row.MatchId is long midMiss && dir is char dirMiss && hist.TryGetValue(midMiss, out var rowsMiss))
            {
                var matched = rowsMiss.Where(h => h.Code.Length > 0 && h.Code[0] == dirMiss).ToList();
                // 队名辅助：若有队名则要求一致；时间差过大则剔除（>3 天）
                matched = matched.Where(h =>
                {
                    if (!string.IsNullOrEmpty(row.HomeTeam) && !string.IsNullOrEmpty(h.Home)
                        && !string.Equals(row.HomeTeam, h.Home, StringComparison.Ordinal))
                        return false;
                    if (!string.IsNullOrEmpty(row.AwayTeam) && !string.IsNullOrEmpty(h.Away)
                        && !string.Equals(row.AwayTeam, h.Away, StringComparison.Ordinal))
                        return false;
                    if (mt is DateTime t && h.End is DateTime e && Math.Abs((t - e).TotalDays) > 3)
                        return false;
                    return true;
                }).ToList();
                candidates = matched.Select(h => h.Sp).ToList();
            }
            var (payMiss, srcMiss) = BdDualProbAcceptanceEval.ResolvePaySp(true, null, row.HandicapOdds, candidates);
            resolved.Add(row with
            {
                ResultSp = payMiss,
                ResolvedPaySp = payMiss,
                PaySpSource = srcMiss
            });
            continue;
        }

        var (pay2, src2) = BdDualProbAcceptanceEval.ResolvePaySp(row.Hit, row.FinalOdds, row.HandicapOdds, null);
        resolved.Add(row with { ResolvedPaySp = pay2, PaySpSource = src2 });
    }

    await using var sw = new StreamWriter(path, false, new UTF8Encoding(true));
    await sw.WriteLineAsync("PickId,PickDate,Kind,MatchId,MatchNo,HomeTeam,AwayTeam,HandicapSide,Side,Handicap,HandicapModelProb,HandicapMarketProb,Hit,FinalOdds,HandicapOdds,ResultSp,ResolvedPaySp,PaySpSource");
    static string esc(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    static string d(decimal? x) => x?.ToString(CultureInfo.InvariantCulture) ?? "";
    static string dt(DateTime? x) => x?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
    foreach (var row in resolved)
    {
        await sw.WriteLineAsync(string.Join(",",
            row.PickId, dt(row.PickDate), esc(row.Kind), row.MatchId, esc(row.MatchNo), esc(row.HomeTeam), esc(row.AwayTeam),
            row.HandicapSide, row.Side, d(row.Handicap),
            d(row.HandicapModelProb), d(row.HandicapMarketProb),
            row.Hit, d(row.FinalOdds), d(row.HandicapOdds), d(row.ResultSp), d(row.ResolvedPaySp), row.PaySpSource));
    }
    return resolved;
}

static void WriteDetail(string path, List<BdDualProbAcceptanceEval.BetRow> rows)
{
    using var sw = new StreamWriter(path, false, new UTF8Encoding(true));
    sw.WriteLine("PickId,PickDate,Kind,MatchId,MatchNo,Home,Away,Side,Handicap,ModelProbPct,MarketProbPct,EdgePoints,Hit,FinalOdds,HandicapOdds,ResultSp,ResolvedPaySp,PaySpSource,ModelProbDecimal,PxSp");
    foreach (var r in rows)
    {
        var edge = BdDualProbAcceptanceEval.EdgePoints(r.HandicapModelProb, r.HandicapMarketProb);
        var side = BdDualProbAcceptanceEval.ResolveSide(r.HandicapSide, r.Side);
        var p = BdDualProbAcceptanceEval.ModelProbDecimal(r.HandicapModelProb);
        var px = r.ResolvedPaySp is > 1m ? p * r.ResolvedPaySp.Value : (decimal?)null;
        static string esc(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        static string d(decimal? x) => x?.ToString(CultureInfo.InvariantCulture) ?? "";
        sw.WriteLine(string.Join(",",
            r.PickId, r.PickDate?.ToString("yyyy-MM-dd"), esc(r.Kind), r.MatchId, esc(r.MatchNo),
            esc(r.HomeTeam), esc(r.AwayTeam), side, d(r.Handicap),
            d(r.HandicapModelProb), d(r.HandicapMarketProb), d(edge),
            r.Hit, d(r.FinalOdds), d(r.HandicapOdds), d(r.ResultSp), d(r.ResolvedPaySp), r.PaySpSource,
            d(p), d(px)));
    }
}
