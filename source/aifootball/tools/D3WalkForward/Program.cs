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
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "d3-wf-compare.json");

var factory = new SqlConnectionFactory(cs);
var d3 = new LottoD3Repository(factory);
var profile = await d3.GetActiveFilterProfileAsync();

var report = new Dictionary<string, object>();

foreach (var code in new[] { LottoCodes.Fc3d, LottoCodes.Pl3 })
{
    await using var conn = await factory.OpenAsync();
    var lt = await conn.QuerySingleAsync<(int LotteryId, string Code)>(
        "SELECT LotteryId, Code FROM dbo.LotteryType WHERE Code=@code",
        new { code });

    var draws = (await conn.QueryAsync<DrawRow>(@"
SELECT d.Issue, d.DrawDate, n1.Number AS D1, n2.Number AS D2, n3.Number AS D3
FROM dbo.LotteryDraw d
JOIN dbo.LotteryDrawNumber n1 ON n1.LotteryId=d.LotteryId AND n1.Issue=d.Issue AND n1.Seq=1 AND n1.BallType='R'
JOIN dbo.LotteryDrawNumber n2 ON n2.LotteryId=d.LotteryId AND n2.Issue=d.Issue AND n2.Seq=2 AND n2.BallType='R'
JOIN dbo.LotteryDrawNumber n3 ON n3.LotteryId=d.LotteryId AND n3.Issue=d.Issue AND n3.Seq=3 AND n3.BallType='R'
WHERE d.LotteryId=@lotteryId
ORDER BY d.DrawDate ASC, d.Issue ASC", new { lotteryId = lt.LotteryId })).ToList();

    var histModes = new List<string?>();
    var evalInputs = new List<LottoD3WalkForwardEval.DrawEvalInput>();

    foreach (var d in draws)
    {
        var snap = LottoD3DrawMetrics.FromDigits(d.D1, d.D2, d.D3);
        var day = DateOnly.FromDateTime(d.DrawDate);
        var inf = LottoD3ModeInference.Infer(day, snap.WxH, snap.WxT, snap.WxU, histModes);
        histModes.Add(inf.ModeCode);
        await d3.UpsertDrawExtAsync(lt.LotteryId, d.Issue, snap, inf.ModeCode, inf.MicroAdjCode);
        evalInputs.Add(new LottoD3WalkForwardEval.DrawEvalInput(
            d.Issue, day, d.D1, d.D2, d.D3,
            snap.WuxingArchCode, inf.ModeCode, snap.WxH, snap.WxT, snap.WxU));
    }

    var before = LottoD3WalkForwardEval.Run(evalInputs, profile, pdfMicroTune: false);
    var after = LottoD3WalkForwardEval.Run(evalInputs, profile, pdfMicroTune: true);

    report[code] = new
    {
        drawCount = draws.Count,
        samplePeriod = draws.Count > 0
            ? new { from = draws[0].DrawDate.ToString("yyyy-MM-dd"), to = draws[^1].DrawDate.ToString("yyyy-MM-dd") }
            : null,
        beforeMicro = before,
        afterMicro = after,
        delta = new
        {
            directHitRate = after.DirectHitRate - before.DirectHitRate,
            wxConfigHitRate = after.WxConfigHitRate - before.WxConfigHitRate,
            archHitRate = after.ArchHitRate - before.ArchHitRate,
            modeHitRate = after.ModeHitRate - before.ModeHitRate,
            groupHitRate = after.GroupHitRate - before.GroupHitRate
        }
    };
}

var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
await File.WriteAllTextAsync(outPath, json, Encoding.UTF8);
Console.WriteLine(json);

file sealed class DrawRow
{
    public string Issue { get; init; } = "";
    public DateTime DrawDate { get; init; }
    public int D1 { get; init; }
    public int D2 { get; init; }
    public int D3 { get; init; }
}