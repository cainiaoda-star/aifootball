using System.Reflection;
using System.Text.RegularExpressions;
using AiFootBall.Core.Models;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>
/// API 启动时执行的增量脚本。只作用在配置连接串里写明的数据库。
/// 不插入 USE，不把目录改成 AiFootBall，也不创建默认库。
/// 01_schema.sql / 02_seed.sql 是人工部署脚本，不在本列表里。
/// </summary>
public static class RecommendationSchema
{
    public const string ResourcePrefix = "Sql.";

    /// <summary>启动链实际加载的嵌入资源文件名。测试和 EnsureAsync 共用这一份。</summary>
    public static readonly string[] StartupScriptNames =
    {
        "03_recommendation_integrity.sql", "04_lotto_recommendation.sql",
        "06_recommendation_stale_results.sql", "07_recommendation_handicap.sql",
        "08_bd_history.sql", "09_calibration.sql",
        "10_ticket_kpi.sql", "11_recommendation_veto.sql", "12_ticket_leg_probability.sql",
        "13_deactivate_unsupported_lottery.sql",
        "14_milk_pick.sql",
        "15_jc_odds_index.sql",
        "16_lotto_user_ticket.sql",
        "18_milk_retry_task.sql",
        "25_lotto_d3_schema.sql",
        "25_lotto_d3_seed.sql"
    };

    private static readonly Regex GoSplitter = new(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    private static readonly Regex BlockComment = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex LineComment = new(@"--.*?$", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex UseStatement = new(
        @"(?<![@\w\]])USE\s+(?:\[[^\]]+\]|""[^""]+""|[A-Za-z_][\w]*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CreateDatabase = new(
        @"CREATE\s+DATABASE",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CrossDatabase = new(
        @"(?<![@\w\]])(?!dbo\b|sys\b|information_schema\b|guest\b)(?:\[[^\]]+\]|""[^""]+""|[A-Za-z_][\w]*)\s*\.\s*(?:\[(?:dbo|sys|INFORMATION_SCHEMA|guest)\]|(?:dbo|sys|INFORMATION_SCHEMA|guest))\s*\.\s*(?:\[[^\]]+\]|""[^""]+""|[A-Za-z_#][\w]*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static async Task EnsureAsync(SqlConnectionFactory factory, CancellationToken ct = default)
    {
        var configured = RequireConfiguredDatabase(factory.ConnectionString);
        await using var conn = await factory.OpenAsync(ct);
        if (!string.Equals(conn.Database, configured, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"连接打开后的数据库是「{conn.Database}」，与配置的「{configured}」不一致。启动迁移已停止，不会改切到其他库。");

        await ExecuteStartupAsync(configured, LoadScript, async (batch, token) =>
        {
            await using var cmd = new SqlCommand(batch, conn) { CommandTimeout = 60 };
            await cmd.ExecuteNonQueryAsync(token);
        }, ct);
    }

    /// <summary>
    /// 隔离库接流量前的顺序：00，然后 19，然后与生产相同的启动清单，最后再跑一次 19。
    /// 15 在表不存在时只跳过索引，所以赔率历史表必须先由 19 建好。
    /// 00 和 19 不进入生产启动清单。失败直接抛出，调用方不能跳过。
    /// </summary>
    public static IReadOnlyList<string> IsolatedTrafficOrder()
    {
        var order = new List<string> { "00_isolate_base.sql", IsolateChainSchema.ScriptName };
        order.AddRange(StartupScriptNames);
        order.Add(IsolateChainSchema.ScriptName);
        return order;
    }

    /// <summary>只在已授权的隔离库上执行。生产启动不走这里。</summary>
    public static async Task EnsureIsolatedAsync(SqlConnectionFactory factory, CancellationToken ct = default)
    {
        var configured = RequireConfiguredDatabase(factory.ConnectionString);
        if (AcceptDatabase.Forbidden(configured)
            || !AcceptDatabase.Authorized(configured)
            || !string.Equals(configured, AcceptDatabase.Requested(), StringComparison.Ordinal))
            throw new InvalidOperationException("隔离启动拒绝库 " + configured + "。基础脚本没有执行。");

        await using var conn = await factory.OpenAsync(ct);
        if (!string.Equals(conn.Database, configured, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"连接打开后的数据库是「{conn.Database}」，与配置的「{configured}」不一致。启动迁移已停止，不会改切到其他库。");

        foreach (var name in IsolatedTrafficOrder())
        {
            if (name == IsolateChainSchema.ScriptName)
            {
                await IsolateChainSchema.ExecuteAsync(conn, configured, ct);
                continue;
            }
            foreach (var batch in SplitBatches(LoadScript(name)))
            {
                RejectDatabaseSwitch(batch, name);
                await using var cmd = new SqlCommand(batch, conn) { CommandTimeout = 60 };
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
    }

    /// <summary>配置连接必须写明数据库。空目录直接失败，不改用登录默认库。</summary>
    public static string RequireConfiguredDatabase(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("连接串为空。启动迁移已停止，不会创建默认库 AiFootBall。");
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
            throw new InvalidOperationException(
                "连接串没有 Initial Catalog / Database。启动迁移已停止，不会改用登录默认库，也不会创建 AiFootBall。");
        return builder.InitialCatalog;
    }

    /// <summary>
    /// 启动迁移的唯一执行入口。按 GO 拆批后原样交给 <paramref name="executeBatch"/>。
    /// 不在批次前插入 USE，不替换 <paramref name="configuredDatabase"/>。
    /// </summary>
    public static async Task ExecuteStartupAsync(
        string configuredDatabase,
        Func<string, string> loadScript,
        Func<string, CancellationToken, Task> executeBatch,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(configuredDatabase))
            throw new InvalidOperationException("当前数据库未确定。启动迁移已停止，不会回退到默认库。");
        if (loadScript is null) throw new ArgumentNullException(nameof(loadScript));
        if (executeBatch is null) throw new ArgumentNullException(nameof(executeBatch));

        foreach (var file in StartupScriptNames)
        {
            var sql = loadScript(file)
                ?? throw new InvalidOperationException($"启动脚本 {file} 没有内容。");
            foreach (var batch in SplitBatches(sql))
            {
                RejectDatabaseSwitch(batch, file);
                await executeBatch(batch, ct);
            }
        }
    }

    public static IEnumerable<string> SplitBatches(string sql)
        => GoSplitter.Split(sql ?? "").Select(x => x.Trim()).Where(x => x.Length > 0);

    public static void RejectDatabaseSwitch(string batch, string scriptName)
    {
        var text = StripComments(batch);
        if (UseStatement.IsMatch(text))
            throw new InvalidOperationException(
                $"启动脚本 {scriptName} 含有 USE。迁移只能作用在配置连接当前库，不会执行切库。");
        if (CreateDatabase.IsMatch(text))
            throw new InvalidOperationException(
                $"启动脚本 {scriptName} 含有 CREATE DATABASE。启动迁移不会创建默认库。");
        if (CrossDatabase.IsMatch(text))
            throw new InvalidOperationException(
                $"启动脚本 {scriptName} 含有固定库名或跨库对象。启动迁移不会写入其他数据库。");
    }

    private static string StripComments(string sql)
    {
        var noBlock = BlockComment.Replace(sql, " ");
        return LineComment.Replace(noBlock, " ");
    }

    private static string LoadScript(string fileName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"未找到嵌入脚本 {fileName}");
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
