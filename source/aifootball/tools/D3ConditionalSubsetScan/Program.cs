using System.Text.Json;
using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;
using Dapper;

string cs =
    Environment.GetEnvironmentVariable("AIFOOTBALL_CONNECTION") ?? "Server=localhost,1433;Database=AiFootBall;User Id=sa;Password=;TrustServerCertificate=True;Encrypt=False";

var outPath = args.Length > 0
    ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "d3-conditional-subset-scan.json");
var runWalkForward = args.Contains("--wf");

var factory = new SqlConnectionFactory(cs);
var report = new Dictionary<string, object?>
{
    ["generatedAt"] = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz"),
    ["scope"] = "fc3d+pl3 full LottoD3DrawExt (read-only)",
    ["uniformRankBaselinePct"] = 20.0
};

var combinedZu6Zu3 = new Zu6StreakAgg();
var combinedRankAbs = new RankAbsenceAgg();

foreach (var (code, lotteryId) in new[] { (LottoCodes.Fc3d, 2), (LottoCodes.Pl3, 4) })
{
    var series = await LoadSeriesAsync(factory, lotteryId);
    var zu6 = AnalyzeZu6StreakToZu3(series);
    var rankAbs = AnalyzeRankAbsence(series);
    combinedZu6Zu3.Merge(zu6);
    combinedRankAbs.Merge(rankAbs);

    report[code] = new
    {
        lotteryId,
        sampleN = series.Count,
        issueRange = series.Count > 0 ? new { min = series[0].Issue, max = series[^1].Issue } : null,
        drawFormBaseline = BaselineForms(series),
        afterZu6StreakNextZu3 = zu6.ToRows(),
        rankAbsenceNextHit = rankAbs.ToSummaryRows()
    };

    if (runWalkForward)
    {
        report[$"{code}_setMetrics"] = await RunSetMetricsReadOnlyAsync(factory, code, lotteryId);
    }
}

report["combined_fc3d_pl3"] = new
{
    sampleN = combinedZu6Zu3.TotalDraws,
    drawFormBaseline = combinedZu6Zu3.BaselineForms(),
    afterZu6StreakNextZu3 = combinedZu6Zu3.ToRows(),
    rankAbsenceNextHit = combinedRankAbs.ToSummaryRows(),
    otherSignals = ScanOtherUniformSignals(combinedZu6Zu3, combinedRankAbs)
};

var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
await File.WriteAllTextAsync(outPath, json);
Console.WriteLine($"Wrote {outPath}");

static async Task<List<DrawPoint>> LoadSeriesAsync(SqlConnectionFactory factory, int lotteryId)
{
    await using var conn = await factory.OpenAsync();
    var rows = (await conn.QueryAsync<ExtRow>(@"
SELECT e.Issue, e.DrawForm, e.DayCoreWuxing, e.WxH, e.WxT, e.WxU, d.DrawDate
FROM dbo.LottoD3DrawExt e
JOIN dbo.LotteryDraw d ON d.LotteryId = e.LotteryId AND d.Issue = e.Issue
WHERE e.LotteryId = @lotteryId
  AND e.DayCoreWuxing IS NOT NULL
  AND e.WxH IS NOT NULL AND e.WxT IS NOT NULL AND e.WxU IS NOT NULL
ORDER BY d.DrawDate ASC, e.Issue ASC", new { lotteryId })).ToList();

    var list = new List<DrawPoint>(rows.Count);
    foreach (var r in rows)
    {
        var core = r.DayCoreWuxing![0];
        var path = LottoD3WuxingMath.FormatRankPath(r.WxH![0], r.WxT![0], r.WxU![0], core);
        if (path.Length != 3 || path.Any(c => c is < '1' or > '5')) continue;
        list.Add(new DrawPoint(r.Issue, r.DrawForm ?? "", path));
    }

    return list;
}

static object BaselineForms(List<DrawPoint> series)
{
    var n = series.Count;
    var zu3 = series.Count(p => p.Form == "组三");
    var zu6 = series.Count(p => p.Form == "组六");
    var bz = series.Count(p => p.Form == "豹子");
    return new
    {
        n,
        zu3Pct = Pct(zu3, n),
        zu6Pct = Pct(zu6, n),
        leopardPct = Pct(bz, n)
    };
}

static Zu6StreakAgg AnalyzeZu6StreakToZu3(List<DrawPoint> series)
{
    var agg = new Zu6StreakAgg { TotalDraws = series.Count };
    foreach (var p in series)
    {
        if (p.Form == "组三") agg.TotalZu3++;
        else if (p.Form == "组六") agg.TotalZu6++;
        else if (p.Form == "豹子") agg.TotalLeopard++;
    }

    for (var i = 1; i < series.Count; i++)
    {
        var streak = 0;
        for (var j = i - 1; j >= 0 && series[j].Form == "组六"; j--)
            streak++;
        if (streak == 0) continue;
        var bucket = streak >= 6 ? 6 : streak;
        agg.Inc(bucket, series[i].Form == "组三");
    }

    return agg;
}

static RankAbsenceAgg AnalyzeRankAbsence(List<DrawPoint> series)
{
    var agg = new RankAbsenceAgg();
    if (series.Count < 2) return agg;

    // pos 0..2, rank 1..5, absence streak before index i
    var streak = new int[3, 6];
    for (var i = 0; i < series.Count; i++)
    {
        var path = series[i].RankPath;
        for (var pos = 0; pos < 3; pos++)
        {
            var ch = path[pos];
            for (var rank = 1; rank <= 5; rank++)
            {
                if (i == 0) continue;
                var k = streak[pos, rank];
                if (k <= 0) continue;
                var bucket = k >= 6 ? 6 : k;
                agg.Record(pos, rank, bucket, ch == (char)('0' + rank));
            }

            for (var rank = 1; rank <= 5; rank++)
            {
                if (ch == (char)('0' + rank))
                    streak[pos, rank] = 0;
                else
                    streak[pos, rank]++;
            }
        }
    }

    return agg;
}

static object ScanOtherUniformSignals(Zu6StreakAgg zu6, RankAbsenceAgg rank)
{
    var signals = new List<object>();
    var baseline = zu6.BaselineZu3Pct();

    foreach (var row in zu6.ToRows())
    {
        var n = (int)row.GetType().GetProperty("n")!.GetValue(row)!;
        var rate = (double)row.GetType().GetProperty("nextZu3Pct")!.GetValue(row)!;
        if (n >= 200 && Math.Abs(rate - baseline) > 2.5 * Math.Sqrt(baseline * (100 - baseline) / n))
            signals.Add(new { type = "zu6_streak->zu3", row });
    }

    foreach (var row in rank.ToSummaryRows())
    {
        if (row.GetType().GetProperty("n") is null) continue;
        var n = (int)row.GetType().GetProperty("n")!.GetValue(row)!;
        var hitPct = (double)row.GetType().GetProperty("nextRankHitPct")!.GetValue(row)!;
        if (n >= 500 && Math.Abs(hitPct - 20.0) > 2.5 * Math.Sqrt(20 * 80.0 / n))
            signals.Add(new { type = "rank_absence_pooled", row });
    }

    return signals.Count == 0
        ? new { note = "未发现样本量充足且偏离 >2.5σ 的清晰非均匀信号" }
        : signals;
}

static async Task<object> RunSetMetricsReadOnlyAsync(SqlConnectionFactory factory, string code, int lotteryId)
{
    var d3 = new LottoD3Repository(factory);
    var profile = await d3.GetActiveFilterProfileAsync();
    await using var conn = await factory.OpenAsync();
    var draws = (await conn.QueryAsync<DrawRow>(@"
SELECT d.Issue, d.DrawDate, n1.Number AS D1, n2.Number AS D2, n3.Number AS D3
FROM dbo.LotteryDraw d
JOIN dbo.LotteryDrawNumber n1 ON n1.LotteryId=d.LotteryId AND n1.Issue=d.Issue AND n1.Seq=1 AND n1.BallType='R'
JOIN dbo.LotteryDrawNumber n2 ON n2.LotteryId=d.LotteryId AND n2.Issue=d.Issue AND n2.Seq=2 AND n2.BallType='R'
JOIN dbo.LotteryDrawNumber n3 ON n3.LotteryId=d.LotteryId AND n3.Issue=d.Issue AND n3.Seq=3 AND n3.BallType='R'
WHERE d.LotteryId=@lotteryId
ORDER BY d.DrawDate ASC, d.Issue ASC", new { lotteryId })).ToList();

    var histArch = new List<string>();
    var histModes = new List<string?>();
    var evalInputs = new List<LottoD3WalkForwardEval.DrawEvalInput>();

    foreach (var d in draws)
    {
        var snap = LottoD3DrawMetrics.FromDigits(d.D1, d.D2, d.D3);
        var day = DateOnly.FromDateTime(d.DrawDate);
        var inf = LottoD3ModeInference.Infer(day, snap.WxH, snap.WxT, snap.WxU, histModes);
        histArch.Add(snap.WuxingArchCode);
        histModes.Add(inf.ModeCode);
        evalInputs.Add(new LottoD3WalkForwardEval.DrawEvalInput(
            d.Issue, day, d.D1, d.D2, d.D3,
            snap.WuxingArchCode, inf.ModeCode, snap.WxH, snap.WxT, snap.WxU));
    }

    var m = LottoD3WalkForwardEval.RunSetMetrics(evalInputs, profile, pdfMicroTune: true);
    return new
    {
        walkForwardSamples = m.WalkForwardSamples,
        issueRange = new { first = m.FirstEvalIssue, last = m.LastEvalIssue },
        sixPoolHitRatePct = m.SixPoolHitRatePct,
        sixPoolRandomBaselinePct = m.SixPoolRandomBaselinePct,
        deltaPp = Math.Round(m.SixPoolHitRatePct - m.SixPoolRandomBaselinePct, 2),
        avgPoolDigits = m.AvgSixPoolDigitCount
    };
}

static double Pct(int x, int n) => n > 0 ? Math.Round(100.0 * x / n, 2) : 0;

file sealed record DrawPoint(string Issue, string Form, string RankPath);

file sealed class Zu6StreakAgg
{
    public int TotalDraws { get; set; }
    public int TotalZu3, TotalZu6, TotalLeopard;
    private readonly Dictionary<int, (int n, int zu3)> _buckets = new();

    public void Inc(int streakBucket, bool nextZu3)
    {
        var (n, z) = _buckets.GetValueOrDefault(streakBucket);
        _buckets[streakBucket] = (n + 1, z + (nextZu3 ? 1 : 0));
    }

    public void Merge(Zu6StreakAgg o)
    {
        TotalDraws += o.TotalDraws;
        TotalZu3 += o.TotalZu3;
        TotalZu6 += o.TotalZu6;
        TotalLeopard += o.TotalLeopard;
        foreach (var (k, (n, z)) in o._buckets)
        {
            var (n0, z0) = _buckets.GetValueOrDefault(k);
            _buckets[k] = (n0 + n, z0 + z);
        }
    }

    public double BaselineZu3Pct() => TotalDraws > 0 ? 100.0 * TotalZu3 / TotalDraws : 0;

    public object BaselineForms() => new
    {
        n = TotalDraws,
        zu3Pct = Math.Round(BaselineZu3Pct(), 2),
        zu6Pct = TotalDraws > 0 ? Math.Round(100.0 * TotalZu6 / TotalDraws, 2) : 0.0,
        leopardPct = TotalDraws > 0 ? Math.Round(100.0 * TotalLeopard / TotalDraws, 2) : 0.0
    };

    public List<object> ToRows() =>
        Enumerable.Range(1, 6).Select(k =>
        {
            var label = k < 6 ? $"连续{k}期组六后" : "连续≥6期组六后";
            var (n, z) = _buckets.GetValueOrDefault(k);
            var rate = n > 0 ? Math.Round(100.0 * z / n, 2) : 0.0;
            var baseZu3 = Math.Round(BaselineZu3Pct(), 2);
            return (object)new
            {
                condition = label,
                streakBucket = k,
                n,
                nextZu3 = z,
                nextZu3Pct = rate,
                baselineZu3Pct = baseZu3,
                deltaPp = Math.Round(rate - baseZu3, 2)
            };
        }).ToList();
}

file sealed class RankAbsenceAgg
{
    private readonly Dictionary<(int pos, int rank, int k), (int n, int hit)> _cells = new();
    private static readonly string[] PosNames = ["百位", "十位", "个位"];

    public void Record(int pos, int rank, int kBucket, bool hit)
    {
        var key = (pos, rank, kBucket);
        var (n, h) = _cells.GetValueOrDefault(key);
        _cells[key] = (n + 1, h + (hit ? 1 : 0));
    }

    public void Merge(RankAbsenceAgg o)
    {
        foreach (var (key, (n, h)) in o._cells)
        {
            var (n0, h0) = _cells.GetValueOrDefault(key);
            _cells[key] = (n0 + n, h0 + h);
        }
    }

    public List<object> ToSummaryRows()
    {
        var rows = new List<object>();
        foreach (var k in new[] { 1, 2, 3, 4, 5, 6 })
        {
            var label = k < 6 ? $"连续缺{k}期" : "连续缺≥6期";
            var totalN = 0;
            var totalHit = 0;
            for (var pos = 0; pos < 3; pos++)
            for (var rank = 1; rank <= 5; rank++)
            {
                var (n, h) = _cells.GetValueOrDefault((pos, rank, k));
                totalN += n;
                totalHit += h;
            }

            var rate = totalN > 0 ? Math.Round(100.0 * totalHit / totalN, 2) : 0.0;
            rows.Add(new
            {
                absenceBucket = k,
                condition = $"{label}（三位×5 rank  pooled）",
                n = totalN,
                nextRankHitPct = rate,
                baselinePct = 20.0,
                deltaPp = Math.Round(rate - 20.0, 2)
            });
        }

        // Top deviation per k (max |delta| among pos×rank cells with n>=100)
        foreach (var k in new[] { 3, 4, 5, 6 })
        {
            object? best = null;
            double bestAbs = 0;
            for (var pos = 0; pos < 3; pos++)
            for (var rank = 1; rank <= 5; rank++)
            {
                var (n, h) = _cells.GetValueOrDefault((pos, rank, k));
                if (n < 100) continue;
                var rate = 100.0 * h / n;
                var d = Math.Abs(rate - 20);
                if (d > bestAbs)
                {
                    bestAbs = d;
                    best = new
                    {
                        absenceBucket = k,
                        position = PosNames[pos],
                        rank,
                        n,
                        nextRankHitPct = Math.Round(rate, 2),
                        deltaPp = Math.Round(rate - 20.0, 2)
                    };
                }
            }

            if (best != null)
                rows.Add(new { note = $"k={k} 最大偏离（n≥100）", cell = best });
        }

        return rows;
    }
}

file sealed class ExtRow
{
    public string Issue { get; init; } = "";
    public string? DrawForm { get; init; }
    public string? DayCoreWuxing { get; init; }
    public string? WxH { get; init; }
    public string? WxT { get; init; }
    public string? WxU { get; init; }
    public DateTime DrawDate { get; init; }
}

file sealed class DrawRow
{
    public string Issue { get; init; } = "";
    public DateTime DrawDate { get; init; }
    public int D1 { get; init; }
    public int D2 { get; init; }
    public int D3 { get; init; }
}