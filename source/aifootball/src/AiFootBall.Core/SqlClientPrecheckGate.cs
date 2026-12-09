namespace AiFootBall.Core.Models;

/// <summary>
/// 父子进程 SQL 预检职责分离：子进程只输出结构化 SQL 结果并退出；
/// 父进程等待退出后删除独立副本，再独立判定 SQL 结果与清理结果。
/// 不得因“子进程自删加载目录失败”而在父进程清理成功后仍拒绝已 opened 的预检。
/// </summary>
public static class SqlClientPrecheckGate
{
    /// <summary>子进程在仅因清理失败而退出时使用的历史退出码（加载目录仍被占用）。</summary>
    public const int ChildCleanupExit = 4;

    public static string DecideOpen(int exitCode, string? reportResult, bool hostCleaned, bool reportPresent)
    {
        if (!hostCleaned)
            return "sqlclient-precheck-host-retained";
        if (!reportPresent)
            return AbnormalOrMissing(exitCode, "sqlclient-precheck-missing");
        var result = (reportResult ?? "").Trim();
        if (string.Equals(result, "opened", StringComparison.Ordinal))
        {
            if (exitCode == 0 || exitCode == ChildCleanupExit)
                return "opened";
            return "sqlclient-child-abnormal-exit";
        }
        if (IsAbnormalExit(exitCode))
            return "sqlclient-child-abnormal-exit";
        return result.Length == 0 ? "sqlclient-open-failed" : result;
    }

    public static string DecideCheck(int exitCode, bool windowsClient, bool hostCleaned, bool reportPresent)
    {
        if (!hostCleaned)
            return "sqlclient-precheck-host-retained";
        if (!reportPresent && !windowsClient)
            return AbnormalOrMissing(exitCode, "sqlclient-precheck-missing");
        if (windowsClient)
        {
            if (exitCode == 0 || exitCode == ChildCleanupExit)
                return "windows-client";
            return "sqlclient-child-abnormal-exit";
        }
        if (IsAbnormalExit(exitCode))
            return "sqlclient-child-abnormal-exit";
        return "sqlclient-check-failed";
    }

    public static bool IsAbnormalExit(int exitCode)
        => exitCode < 0 || (exitCode != 0 && exitCode != ChildCleanupExit);

    static string AbnormalOrMissing(int exitCode, string missingToken)
        => IsAbnormalExit(exitCode) || exitCode == ChildCleanupExit
            ? "sqlclient-child-abnormal-exit"
            : missingToken;

    public static string? ReadResultLine(string reportText)
    {
        if (string.IsNullOrWhiteSpace(reportText)) return null;
        foreach (var raw in reportText.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("result=", StringComparison.Ordinal))
                return line["result=".Length..];
        }
        return null;
    }
}
