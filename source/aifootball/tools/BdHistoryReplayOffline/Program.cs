using System.Text.Json;
using AiFootBall.Core.Models;
using Microsoft.Data.SqlClient;

// 只读回放 FbBdHistory → 桌面目录。不写库、不部署。
var outDir = args.ElementAtOrDefault(0)
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        "北单历史回放-WinSev25Data-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
Directory.CreateDirectory(outDir);

var prodPath = Path.Combine(
    @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\deploy-package\app\api",
    "appsettings.json");
var json = File.ReadAllText(prodPath);
var full = System.Text.RegularExpressions.Regex.Match(json, @"""AiFootBall""\s*:\s*""([^""]+)""").Groups[1].Value;

Console.WriteLine("Loading FbBdHistory (SELECT only)...");
var rows = new List<BdHistoryReplay.InputRow>();
await using (var conn = new SqlConnection(full))
{
    await conn.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = @"
SELECT Expect, MatchNo, HomeTeam, AwayTeam, EndTime, CapturedAt,
       Handicap, AvgHome, AvgDraw, AvgAway, HomeScore, AwayScore, ResultSp
FROM dbo.FbBdHistory
WHERE HomeScore IS NOT NULL AND AwayScore IS NOT NULL";
    cmd.CommandTimeout = 120;
    await using var r = await cmd.ExecuteReaderAsync();
    while (await r.ReadAsync())
    {
        rows.Add(new BdHistoryReplay.InputRow(
            r.GetInt32(0),
            r.GetInt32(1),
            r.IsDBNull(2) ? null : r.GetString(2),
            r.IsDBNull(3) ? null : r.GetString(3),
            r.IsDBNull(4) ? null : r.GetDateTime(4),
            r.IsDBNull(5) ? null : r.GetDateTime(5),
            r.IsDBNull(6) ? null : r.GetDecimal(6),
            r.IsDBNull(7) ? null : r.GetDecimal(7),
            r.IsDBNull(8) ? null : r.GetDecimal(8),
            r.IsDBNull(9) ? null : r.GetDecimal(9),
            r.IsDBNull(10) ? null : r.GetByte(10),
            r.IsDBNull(11) ? null : r.GetByte(11),
            r.IsDBNull(12) ? null : r.GetDecimal(12)));
    }
}

Console.WriteLine($"Loaded {rows.Count} scored rows. Running as-of replay...");
var summary = BdHistoryReplay.Run(rows);
var dual = 0;
await using (var conn = new SqlConnection(full))
{
    await conn.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = @"
SELECT COUNT(*) FROM dbo.FbBdSpfPick
WHERE SettledAt IS NOT NULL AND HandicapModelProb IS NOT NULL AND HandicapMarketProb IS NOT NULL";
    dual = (int)(await cmd.ExecuteScalarAsync())!;
}

var scored = rows.Count;
int midDistinct;
int teamTimeDistinct;
await using (var conn = new SqlConnection(full))
{
    await conn.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = @"
SELECT COUNT(*) FROM (SELECT DISTINCT MatchId FROM dbo.FbBdHistory WHERE HomeScore IS NOT NULL AND AwayScore IS NOT NULL AND MatchId IS NOT NULL) x;
SELECT COUNT(*) FROM (SELECT DISTINCT HomeTeam, AwayTeam, EndTime FROM dbo.FbBdHistory WHERE HomeScore IS NOT NULL AND AwayScore IS NOT NULL) x;";
    await using var r = await cmd.ExecuteReaderAsync();
    await r.ReadAsync();
    midDistinct = r.GetInt32(0);
    await r.NextResultAsync();
    await r.ReadAsync();
    teamTimeDistinct = r.GetInt32(0);
}

var payload = new
{
    machine = "WinSev25Data",
    generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
    zone = "Asia/Shanghai",
    database = "AiFootBall",
    readOnly = true,
    baselineBeforeFix = new
    {
        note = "ec9287d 修正前假设路径（含同一 EndTime 泄漏）；不得再当修正后结果",
        assumedReplayable = 110801,
        assumedHits = 48451,
        hitRate = 43.73m,
        roi = 1.0525m
    },
    historyCounts = new
    {
        scoredWithScores = scored,
        dedupeHomeAwayEndTime = teamTimeDistinct,
        dedupeMatchId = midDistinct
    },
    dualProbSettledSamples = dual,
    dualProbMinRequired = BdTicketAcceptance.MinDualProbSettledSamples,
    legacy55 = BdTicketAcceptance.Legacy55Conclusion,
    capturedAtMeaning = summary.CapturedAtMeaning,
    sameEndTimePriorExcluded = true,
    replay = summary,
    roi = summary.AssumedWithSp > 0
        ? Math.Round(summary.AssumedReturn / (BdTicketRules.UnitStake * summary.AssumedWithSp), 4)
        : 0m,
    hitRate = summary.AssumedReplayable > 0
        ? Math.Round(100m * summary.AssumedHits / summary.AssumedReplayable, 2)
        : 0m
};

var jsonOut = Path.Combine(outDir, "bd-history-replay.json");
await File.WriteAllTextAsync(jsonOut, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(jsonOut);
Console.WriteLine($"complete={summary.CompleteReplayable} incomplete={summary.IncompleteNoProvenPreMatchOdds} assumed={summary.AssumedReplayable} hits={summary.AssumedHits} avgPxSp={summary.AssumedAvgPxSp}");
