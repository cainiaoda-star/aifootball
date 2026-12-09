using System;

namespace AiFootBall.Core.Models;

/// <summary>
/// 官方票与在榜的内存口径，和榜面 SQL 同一条规则。
/// 只认 <c>FbMilkRun.Status='success'</c> 且绑定到该受注日的行。
/// 没有成功轮时榜面为空。升级前 <c>RunId</c> 为空的行留在库里，但是非官方、非在榜。
/// 失败轮、未发布轮的未采用行同样不进榜。
/// </summary>
public static class MilkOfficialRows
{
    public static bool OnBoard(string? rowRunId, string? latestSuccessRunId)
    {
        if (string.IsNullOrEmpty(latestSuccessRunId) || string.IsNullOrEmpty(rowRunId))
            return false;
        return string.Equals(rowRunId, latestSuccessRunId, StringComparison.Ordinal);
    }

    /// <summary>官方票只认成功轮。空 RunId、失败轮、未发布轮都不是官方票。</summary>
    public static bool IsOfficialTicket(string? rowRunId, string? runStatus)
    {
        if (string.IsNullOrEmpty(rowRunId))
            return false;
        return string.Equals(runStatus, "success", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>升级前没有 RunId 的行。可以留在库里，但必须标成非官方、非在榜。</summary>
    public static bool IsLegacyNonOfficial(string? rowRunId) => string.IsNullOrEmpty(rowRunId);
}
