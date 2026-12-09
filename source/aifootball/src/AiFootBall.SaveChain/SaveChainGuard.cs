using Microsoft.Data.SqlClient;

namespace AiFootBall.SaveChain;

/// <summary>连接专用测试库之前的拒绝条件。不打开连接，也不建库。</summary>
public static class SaveChainGuard
{
    public static readonly string[] SystemDatabases = { "master", "tempdb", "model", "msdb" };

    public const string ForbiddenDatabase = "AiFootBall";

    public static string? RejectConnection(string? connectionString, string? expectedDatabase, string? expectedServer)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            return "没有连接串。";
        if (string.IsNullOrWhiteSpace(expectedDatabase))
            return "没有 --database。必须显式写出专用测试库名。";
        if (string.IsNullOrWhiteSpace(expectedServer))
            return "没有 --server。必须显式写出预期的 @@SERVERNAME。";

        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex)
        {
            return "连接串无法解析：" + ex.Message;
        }

        var catalog = builder.InitialCatalog?.Trim() ?? "";
        if (catalog.Length == 0)
            return "连接串没有库名。不会改用登录默认库，也不会创建 AiFootBall。";
        if (IsForbidden(catalog))
            return "拒绝库名 " + catalog + "。专用测试库不能是 AiFootBall 或系统库。";
        if (!string.Equals(catalog, expectedDatabase.Trim(), StringComparison.OrdinalIgnoreCase))
            return "连接串库名 " + catalog + " 与 --database " + expectedDatabase.Trim() + " 不一致。";
        if (string.IsNullOrWhiteSpace(builder.DataSource))
            return "连接串没有服务器。";
        return null;
    }

    public static string? RejectLive(string? actualServer, string? actualDatabase, string expectedServer, string expectedDatabase)
    {
        if (string.IsNullOrWhiteSpace(actualDatabase))
            return "DB_NAME() 为空。";
        if (IsForbidden(actualDatabase))
            return "实际库是 " + actualDatabase + "。拒绝系统库和默认库 AiFootBall。";
        if (!string.Equals(actualDatabase.Trim(), expectedDatabase.Trim(), StringComparison.OrdinalIgnoreCase))
            return "实际库 " + actualDatabase.Trim() + " 与预期 " + expectedDatabase.Trim() + " 不一致。";
        if (string.IsNullOrWhiteSpace(actualServer))
            return "@@SERVERNAME 为空。";
        if (!string.Equals(actualServer.Trim(), expectedServer.Trim(), StringComparison.OrdinalIgnoreCase))
            return "实际服务器 " + actualServer.Trim() + " 与 --server " + expectedServer.Trim() + " 不一致。";
        return null;
    }

    public static bool IsForbidden(string name)
    {
        if (string.Equals(name.Trim(), ForbiddenDatabase, StringComparison.OrdinalIgnoreCase))
            return true;
        return SystemDatabases.Any(s => string.Equals(s, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
