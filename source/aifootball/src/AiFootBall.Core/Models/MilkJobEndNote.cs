using System;

namespace AiFootBall.Core.Models;

/// <summary>
/// 出榜作业结束语。漏斗 jc N 是旧胜平负方向场次，不是大奶张数。
/// </summary>
public static class MilkJobEndNote
{
    public static string Format(
        bool published,
        string? runId,
        int written,
        int voided,
        int skipped,
        int unused,
        string? reason,
        string? funnel,
        int spfSample)
    {
        var id = string.IsNullOrWhiteSpace(runId) ? "无 RunId" : runId;
        var head = published ? "大奶榜已刷新" : "本轮未刷新";
        var why = string.IsNullOrWhiteSpace(reason) ? "无" : reason;
        var spf = spfSample == 0
            ? "今天没有可算的胜平负方向（不影响大奶）"
            : $"胜平负方向 {spfSample} 场只作校准样本，不对外发布";
        var funnelText = string.IsNullOrWhiteSpace(funnel) ? "无盘口" : funnel;
        return $"{head}（RunId={id}）；写入 {written}；撤销 {voided}；跳过 {skipped}；未采用 {unused}；原因 {why}；{spf}；漏斗 {funnelText}";
    }
}
