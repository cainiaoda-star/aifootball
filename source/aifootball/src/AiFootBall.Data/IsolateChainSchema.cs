using System.Text.RegularExpressions;
using AiFootBall.Core.Models;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>
/// 正式竞彩链提交前的结构升级。只作用在已授权的隔离库。
/// 表已存在时补缺列，表不存在时建表。不切换数据库，不创建数据库。
/// </summary>
public static class IsolateChainSchema
{
    public const string ScriptName = "19_isolate_chain.sql";

    public static void RefuseUnlessAuthorized(string? configured)
    {
        var name = (configured ?? "").Trim();
        if (AcceptDatabase.Forbidden(name)
            || !AcceptDatabase.Authorized(name)
            || !string.Equals(name, AcceptDatabase.Requested(), StringComparison.Ordinal))
            throw new InvalidOperationException("隔离链结构升级拒绝库 " + name + "。升级没有执行。");
    }

    public static string Load()
    {
        var asm = typeof(IsolateChainSchema).Assembly;
        var resource = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(ScriptName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("未找到嵌入脚本 " + ScriptName);
        using var stream = asm.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static async Task EnsureAsync(SqlConnectionFactory factory, CancellationToken ct)
    {
        var configured = RecommendationSchema.RequireConfiguredDatabase(factory.ConnectionString);
        RefuseUnlessAuthorized(configured);
        await using var conn = await factory.OpenAsync(ct);
        if (!string.Equals(conn.Database, configured, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "连接打开后的数据库是「" + conn.Database + "」，与配置的「" + configured + "」不一致。结构升级已停止。");
        await ExecuteAsync(conn, configured, ct);
    }

    public static async Task ExecuteAsync(SqlConnection conn, string configured, CancellationToken ct)
    {
        RefuseUnlessAuthorized(configured);
        if (!string.Equals(conn.Database, configured, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "当前数据库是「" + conn.Database + "」，不是获准的「" + configured + "」。结构升级已停止。");
        foreach (var batch in RecommendationSchema.SplitBatches(Load()))
        {
            RecommendationSchema.RejectDatabaseSwitch(batch, ScriptName);
            await using var cmd = new SqlCommand(batch, conn) { CommandTimeout = 60 };
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>
    /// 从脚本里抽出「缺表则建」和「缺列则补」。供无库回归对照三种初始形状。
    /// 这不是已在数据库上执行过的证据。
    /// </summary>
    public static ChainSchemaPlan Plan(string sql)
    {
        var creates = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var alters = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in CreateTable.Matches(sql))
        {
            var table = match.Groups[1].Value;
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match column in ColumnLine.Matches(match.Groups[2].Value))
                columns.Add(column.Groups[1].Value);
            creates[table] = columns;
        }
        foreach (Match match in AddColumn.Matches(sql))
        {
            var table = match.Groups[1].Value;
            if (!alters.TryGetValue(table, out var columns))
            {
                columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                alters[table] = columns;
            }
            columns.Add(match.Groups[2].Value);
        }
        return new ChainSchemaPlan(creates, alters);
    }

    private static readonly Regex CreateTable = new(
        @"IF OBJECT_ID\(N'dbo\.(\w+)', N'U'\) IS NULL\s+CREATE TABLE dbo\.\1\s*\((.*?)\)\s*;",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex ColumnLine = new(
        @"^\s*(\w+)\s+",
        RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex AddColumn = new(
        @"OBJECT_ID\(N'dbo\.(\w+)', N'U'\) IS NOT NULL AND COL_LENGTH\(N'dbo\.\1', N'(\w+)'\) IS NULL",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
}

public sealed class ChainSchemaPlan
{
    public ChainSchemaPlan(
        IReadOnlyDictionary<string, HashSet<string>> creates,
        IReadOnlyDictionary<string, HashSet<string>> alters)
    {
        Creates = creates;
        Alters = alters;
    }

    public IReadOnlyDictionary<string, HashSet<string>> Creates { get; }
    public IReadOnlyDictionary<string, HashSet<string>> Alters { get; }

    public Dictionary<string, HashSet<string>> Apply(IReadOnlyDictionary<string, IReadOnlyCollection<string>> existing)
    {
        var catalog = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in existing)
            catalog[table.Key] = new HashSet<string>(table.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var create in Creates)
        {
            if (catalog.ContainsKey(create.Key)) continue;
            catalog[create.Key] = new HashSet<string>(create.Value, StringComparer.OrdinalIgnoreCase);
        }
        foreach (var alter in Alters)
        {
            if (!catalog.TryGetValue(alter.Key, out var columns)) continue;
            foreach (var column in alter.Value)
                columns.Add(column);
        }
        return catalog;
    }
}
