namespace AiFootBall.Core.Models;

/// <summary>
/// 下一轮预先点名的隔离库。v2 至 v9 都已经关闭，不得复用、清空或删除。
/// 名字先写明。没有把同一名字写入 AIFOOTBALL_ACCEPT_AUTHORIZED 之前，不得创建或连接。
/// 本轮拟验收库：AiFootBall_Accept_20261121v10。点名不等于授权创建。
/// </summary>
public static class AcceptDatabase
{
    public const string Proposed = "AiFootBall_Accept_20261121v10";
    public const string Next = Proposed;

    public static readonly string[] Closed =
    {
        "AiFootBall",
        "AiFootBall_FitTrace_Test",
        "AiFootBall_Accept_20261119v2",
        "AiFootBall_Accept_20261120v3",
        "AiFootBall_Accept_20261120v4",
        "AiFootBall_Accept_20261120v5",
        "AiFootBall_Accept_20261120v6",
        "AiFootBall_Accept_20261120v7",
        "AiFootBall_Accept_20261120v8",
        "AiFootBall_Accept_20261120v9"
    };

    public static bool Authorized(string? name)
    {
        var token = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED") ?? "";
        var value = (name ?? "").Trim();
        return token.Length > 0
            && string.Equals(token, value, StringComparison.Ordinal)
            && string.Equals(token, Proposed, StringComparison.Ordinal)
            && !Forbidden(token);
    }

    public static bool Forbidden(string? name)
    {
        var value = (name ?? "").Trim();
        foreach (var closed in Closed)
            if (string.Equals(closed, value, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static string Requested()
    {
        var named = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_DATABASE");
        return string.IsNullOrWhiteSpace(named) ? Next : named.Trim();
    }
}
