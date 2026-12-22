using System.Text;
using System.Text.Json;
using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;
using Dapper;

string cs =
    Environment.GetEnvironmentVariable("AIFOOTBALL_CONNECTION") ?? "Server=localhost,1433;Database=AiFootBall;User Id=sa;Password=;TrustServerCertificate=True;Encrypt=False";

var outPath = args.Length > 0
    ? args[0]
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "d3-rankpath-stats.json");

var factory = new SqlConnectionFactory(cs);
var payload = new Dictionary<string, object>();
var combinedPaths = new Dictionary<string, int>(StringComparer.Ordinal);
var combinedPathsNoLeopard = new Dictionary<string, int>(StringComparer.Ordinal);
var combinedH = new int[6];
var combinedT = new int[6];
var combinedU = new int[6];
var combinedN = 0;
var combinedNNoLeopard = 0;

foreach (var (code, lotteryId) in new[] { (LottoCodes.Fc3d, 2), (LottoCodes.Pl3, 4) })
{
    await using var conn = await factory.OpenAsync();
    var issueRange = await conn.QuerySingleOrDefaultAsync<(string? MinIssue, string? MaxIssue)>(@"
SELECT MIN(e.Issue) AS MinIssue, MAX(e.Issue) AS MaxIssue
FROM dbo.LottoD3DrawExt e WHERE e.LotteryId = @lotteryId AND e.DayCoreWuxing IS NOT NULL",
        new { lotteryId });

    var rows = (await conn.QueryAsync<ExtRow>(@"
SELECT e.Issue, e.DrawForm, e.DayCoreWuxing, e.WxH, e.WxT, e.WxU, e.RankPath
FROM dbo.LottoD3DrawExt e
WHERE e.LotteryId = @lotteryId
  AND e.DayCoreWuxing IS NOT NULL
  AND e.WxH IS NOT NULL", new { lotteryId })).ToList();

    var rankPaths = new Dictionary<string, int>(StringComparer.Ordinal);
    var rankPathsNoLeopard = new Dictionary<string, int>(StringComparer.Ordinal);
    var rankH = new int[6];
    var rankT = new int[6];
    var rankU = new int[6];
    var nAll = 0;
    var nNoLeopard = 0;

    foreach (var r in rows)
    {
        var core = r.DayCoreWuxing![0];
        var path = string.IsNullOrEmpty(r.RankPath)
            ? LottoD3WuxingMath.FormatRankPath(r.WxH![0], r.WxT![0], r.WxU![0], core)
            : r.RankPath;
        if (path.Length != 3 || path.Any(c => c is < '1' or > '5')) continue;

        nAll++;
        rankPaths[path] = rankPaths.GetValueOrDefault(path) + 1;
        rankH[path[0] - '0']++;
        rankT[path[1] - '0']++;
        rankU[path[2] - '0']++;
        combinedPaths[path] = combinedPaths.GetValueOrDefault(path) + 1;
        combinedH[path[0] - '0']++;
        combinedT[path[1] - '0']++;
        combinedU[path[2] - '0']++;
        combinedN++;

        if (r.DrawForm != "豹子")
        {
            nNoLeopard++;
            rankPathsNoLeopard[path] = rankPathsNoLeopard.GetValueOrDefault(path) + 1;
            combinedPathsNoLeopard[path] = combinedPathsNoLeopard.GetValueOrDefault(path) + 1;
            combinedNNoLeopard++;
        }
    }

    payload[code] = new
    {
        lotteryId,
        issueRange = issueRange.MinIssue is null ? null : new { min = issueRange.MinIssue, max = issueRange.MaxIssue },
        sampleN = nAll,
        sampleNExclLeopard = nNoLeopard,
        distinctRankPaths = rankPaths.Count,
        rankPathTop20 = TopN(rankPaths, nAll, 20),
        rankPathTop20ExclLeopard = TopN(rankPathsNoLeopard, nNoLeopard, 20),
        perPositionPct = new
        {
            hundred = PosPct(rankH, nAll),
            ten = PosPct(rankT, nAll),
            unit = PosPct(rankU, nAll)
        }
    };
}

payload["combined_fc3d_pl3"] = new
{
    sampleN = combinedN,
    sampleNExclLeopard = combinedNNoLeopard,
    distinctRankPaths = combinedPaths.Count,
    rankPathTop20 = TopN(combinedPaths, combinedN, 20),
    rankPathTop20ExclLeopard = TopN(combinedPathsNoLeopard, combinedNNoLeopard, 20),
    perPositionPct = new
    {
        hundred = PosPct(combinedH, combinedN),
        ten = PosPct(combinedT, combinedN),
        unit = PosPct(combinedU, combinedN)
    },
    uniformNote = "独立均匀：每位 rank 1–5 各 20%；125 种 RankPath 各 0.8%"
};

var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
await File.WriteAllTextAsync(outPath, json, Encoding.UTF8);
Console.WriteLine($"Wrote {outPath}");
Console.WriteLine(json);

static List<object> TopN(Dictionary<string, int> map, int denom, int take) =>
    map.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Take(take)
        .Select(kv => (object)new
        {
            rankPath = kv.Key,
            count = kv.Value,
            pct = denom > 0 ? Math.Round(100.0 * kv.Value / denom, 2) : 0
        }).ToList();

static double[] PosPct(int[] ranks, int n) =>
    Enumerable.Range(1, 5).Select(i => n > 0 ? Math.Round(100.0 * ranks[i] / n, 2) : 0).ToArray();

file sealed class ExtRow
{
    public string Issue { get; init; } = "";
    public string? DrawForm { get; init; }
    public string? DayCoreWuxing { get; init; }
    public string? WxH { get; init; }
    public string? WxT { get; init; }
    public string? WxU { get; init; }
    public string? RankPath { get; init; }
}