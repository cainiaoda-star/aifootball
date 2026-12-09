using System.Text.Encodings.Web;
using System.Text.Json;
using AiFootBall.Core.Models;

namespace AiFootBall.Sources;

/// <summary>
/// 按 RunId 留下与 FbMilkPick 一致的官方票快照。
/// 未发布轮只写「未刷新」清单，不写未采用行。
/// 目录在开发机上落在含 AiFootBall.sln 的仓库根，不写生产 deploy-package。
/// </summary>
public static class MilkOfficialSnapshot
{
    public const string NotOfficialCalibrationNote =
        "这不是大奶官方票。这是旧胜平负校准页（GET /api/recommend 的 page.json 与 dbo.Recommendation 的 database.json）。";

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DefaultRoot() => DeployPaths.Under("evidence", "milk-official");

    public static string WritePublished(string root, DateTime pickDate, string runId, IReadOnlyList<MilkPick> picks)
    {
        var dir = Dir(root, pickDate, runId);
        var rows = (picks ?? Array.Empty<MilkPick>()).Select(p => new
        {
            matchNo = p.MatchNo,
            matchId = p.MatchId,
            homeTeam = p.HomeTeam,
            awayTeam = p.AwayTeam,
            playType = p.PlayType,
            optionCode = p.OptionCode,
            optionName = p.OptionName,
            odds = p.Odds,
            pickDate = pickDate.ToString("yyyy-MM-dd"),
            runId,
            status = "published"
        }).ToList();
        File.WriteAllText(Path.Combine(dir, "official.json"), JsonSerializer.Serialize(new
        {
            status = "published",
            pickDate = pickDate.ToString("yyyy-MM-dd"),
            runId,
            count = rows.Count,
            picks = rows
        }, Json));
        return dir;
    }

    public static string WriteUnrefreshed(
        string root, DateTime pickDate, string? runId, string? reason,
        int written, int voided, int skipped, int unused)
    {
        var id = string.IsNullOrWhiteSpace(runId) ? "无 RunId" : runId;
        var folder = string.IsNullOrWhiteSpace(runId)
            ? "no-run-" + DateTime.Now.ToString("yyyyMMddHHmmss")
            : runId;
        var dir = Dir(root, pickDate, folder);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(new
        {
            status = "未刷新",
            pickDate = pickDate.ToString("yyyy-MM-dd"),
            runId = id,
            reason = string.IsNullOrWhiteSpace(reason) ? "无" : reason,
            written,
            voided,
            skipped,
            unused
        }, Json));
        return dir;
    }

    private static string Dir(string root, DateTime pickDate, string runFolder)
    {
        var dir = Path.Combine(root, pickDate.ToString("yyyy-MM-dd"), runFolder);
        Directory.CreateDirectory(dir);
        return dir;
    }
}
