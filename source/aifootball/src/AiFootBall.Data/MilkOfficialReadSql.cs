namespace AiFootBall.Data;

/// <summary>
/// 按受注日读大奶的官方口径。只认绑定到该受注日、且 <c>FbMilkRun.Status='success'</c> 的行。
/// 没有成功轮就返回空榜。不得把 <c>RunId IS NULL</c> 的升级前行读成榜或官方票。
/// </summary>
public static class MilkOfficialReadSql
{
    /// <summary>
    /// 榜面：<c>@run</c> 是该受注日最新成功轮。没有成功轮时 <c>@run</c> 为 null，本谓词一行都不返回。
    /// </summary>
    public const string BoardDayWhere =
        "PickDate=@d AND @run IS NOT NULL AND RunId=@run";

    /// <summary>
    /// 该受注日最新一个成功轮。关联列用别名 <c>p</c>。
    /// </summary>
    public const string LatestSuccessRun =
        "(SELECT TOP 1 rd.RunId FROM dbo.FbMilkRunDate rd "
        + "JOIN dbo.FbMilkRun r ON r.RunId = rd.RunId "
        + "WHERE rd.SalesDate = p.PickDate AND r.Status = 'success' "
        + "ORDER BY r.StartedAt DESC, rd.RunId DESC)";

    /// <summary>在榜：行的 RunId 等于该受注日最新成功轮。空 RunId 不在内。别名必须是 p。</summary>
    public const string LatestSuccessOnly =
        "p.RunId IS NOT NULL AND p.RunId = " + LatestSuccessRun;

    /// <summary>
    /// 曾经发布过的官方票：这一行自己的轮次对它的受注日是 success。
    /// 用于中/失与战绩，不含失败轮，也不含升级前空 RunId。别名必须是 p。
    /// </summary>
    public const string SuccessOnly =
        "EXISTS (SELECT 1 FROM dbo.FbMilkRunDate rd "
        + "JOIN dbo.FbMilkRun r ON r.RunId = rd.RunId "
        + "WHERE rd.RunId = p.RunId AND rd.SalesDate = p.PickDate AND r.Status = 'success')";
}
