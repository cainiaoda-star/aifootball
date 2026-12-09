using System.Reflection;
using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 从编译后的 Data.dll 读取启动链 SQL，并调用 RecommendationSchema 的同一执行入口。
/// 不连接数据库，不访问源站。这不是真实库迁移验收，也不是真实 HTTP 验收。
/// </summary>
public class StartupSqlIsolationTests
{
    private static Assembly DataAssembly => typeof(RecommendationSchema).Assembly;

    private static string ReadStartupResource(string fileName)
    {
        var resource = RecommendationSchema.ResourcePrefix + fileName;
        using var stream = DataAssembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("编译程序集里没有 " + resource);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Compiled_Startup_Scripts_Do_Not_Switch_Or_Create_Database()
    {
        Assert.DoesNotContain(RecommendationSchema.StartupScriptNames, n => n.StartsWith("01_", StringComparison.Ordinal));
        Assert.DoesNotContain(RecommendationSchema.StartupScriptNames, n => n.StartsWith("02_", StringComparison.Ordinal));

        foreach (var file in RecommendationSchema.StartupScriptNames)
        {
            var sql = ReadStartupResource(file);
            Assert.DoesNotContain("USE AiFootBall", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
            foreach (var batch in RecommendationSchema.SplitBatches(sql))
                RecommendationSchema.RejectDatabaseSwitch(batch, file);
        }
    }

    [Fact]
    public void Manual_Deploy_Scripts_Stay_Out_Of_Startup()
    {
        var names = DataAssembly.GetManifestResourceNames();
        Assert.Contains(names, n => n.EndsWith("01_schema.sql", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(names, n => n.EndsWith("02_seed.sql", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("01_schema.sql", RecommendationSchema.StartupScriptNames);
        Assert.DoesNotContain("02_seed.sql", RecommendationSchema.StartupScriptNames);
        Assert.DoesNotContain("00_isolate_base.sql", RecommendationSchema.StartupScriptNames);
        Assert.Contains(names, n => n.EndsWith("00_isolate_base.sql", StringComparison.OrdinalIgnoreCase));
        var prelude = ReadStartupResource("00_isolate_base.sql");
        Assert.Contains("dbo.Recommendation", prelude, StringComparison.Ordinal);
        Assert.Contains("dbo.FbMatch", prelude, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v3", prelude, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v4", prelude, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v5", prelude, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v6", prelude, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v7", prelude, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v8", prelude, StringComparison.Ordinal);
        Assert.DoesNotContain(IsolateChainSchema.ScriptName, RecommendationSchema.StartupScriptNames);
        var chain = IsolateChainSchema.Load();
        Assert.Contains("AiFootBall_Accept_20261120v5", chain, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v6", chain, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v7", chain, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v8", chain, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE dbo.FbJcOddsHistory", chain, StringComparison.Ordinal);
        var oddsIndex = ReadStartupResource("15_jc_odds_index.sql");
        Assert.DoesNotContain("CREATE TABLE dbo", oddsIndex, StringComparison.OrdinalIgnoreCase);
        var traffic = RecommendationSchema.IsolatedTrafficOrder();
        var firstChain = traffic.ToList().IndexOf(IsolateChainSchema.ScriptName);
        var oddsAt = traffic.ToList().IndexOf("15_jc_odds_index.sql");
        Assert.True(firstChain >= 0 && oddsAt > firstChain);
        Assert.Equal(IsolateChainSchema.ScriptName, traffic[^1]);
        Assert.DoesNotContain("CREATE DATABASE", chain, StringComparison.OrdinalIgnoreCase);
        foreach (var batch in RecommendationSchema.SplitBatches(chain))
            RecommendationSchema.RejectDatabaseSwitch(batch, IsolateChainSchema.ScriptName);
        Assert.DoesNotContain("CREATE DATABASE", prelude, StringComparison.OrdinalIgnoreCase);
        foreach (var batch in RecommendationSchema.SplitBatches(prelude))
            RecommendationSchema.RejectDatabaseSwitch(batch, "00_isolate_base.sql");
    }

    [Fact]
    public async Task Execute_Uses_Configured_Database_And_Does_Not_Insert_Use()
    {
        var seen = new List<string>();
        var sql = ReadStartupResource("03_recommendation_integrity.sql");
        var expected = RecommendationSchema.SplitBatches(sql).ToList();

        await RecommendationSchema.ExecuteStartupAsync(
            "Sql2025Test_MilkOfficial",
            file => file == "03_recommendation_integrity.sql"
                ? sql
                : "SELECT 1 AS StartupProbe;",
            (batch, _) =>
            {
                seen.Add(batch);
                return Task.CompletedTask;
            });

        Assert.Equal(expected.Count + RecommendationSchema.StartupScriptNames.Length - 1, seen.Count);
        Assert.Equal(expected, seen.Take(expected.Count));
        Assert.All(seen, batch =>
        {
            Assert.DoesNotContain("USE ", batch, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CREATE DATABASE", batch, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("AiFootBall", batch, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Use_Statement_Fails_Before_Any_Batch_Runs()
    {
        var ran = 0;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecommendationSchema.ExecuteStartupAsync(
                "Sql2025Test_MilkOfficial",
                file => file == "03_recommendation_integrity.sql"
                    ? "USE AiFootBall;\nGO\nSELECT 1;"
                    : "SELECT 1;",
                (_, _) =>
                {
                    ran++;
                    return Task.CompletedTask;
                }));
        Assert.Contains("USE", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, ran);
    }

    [Fact]
    public async Task Create_Database_And_Cross_Db_Fail_Without_Fallback()
    {
        var ran = 0;
        Task Run(string sql) => RecommendationSchema.ExecuteStartupAsync(
            "Sql2025Test_MilkOfficial",
            _ => sql,
            (_, _) =>
            {
                ran++;
                return Task.CompletedTask;
            });

        var created = await Assert.ThrowsAsync<InvalidOperationException>(() => Run("CREATE DATABASE AiFootBall;"));
        Assert.Contains("CREATE DATABASE", created.Message, StringComparison.OrdinalIgnoreCase);
        var crossed = await Assert.ThrowsAsync<InvalidOperationException>(() => Run("UPDATE AiFootBall.dbo.Recommendation SET Hit = NULL;"));
        Assert.Contains("跨库", crossed.Message, StringComparison.Ordinal);
        Assert.Equal(0, ran);
    }

    [Fact]
    public void Missing_Catalog_Fails_And_Does_Not_Name_A_Fallback_Execution()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecommendationSchema.RequireConfiguredDatabase(
                "Server=127.0.0.1;User Id=sa;Password=x;TrustServerCertificate=True"));
        Assert.Contains("Initial Catalog", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("不会创建", ex.Message, StringComparison.Ordinal);

        var named = RecommendationSchema.RequireConfiguredDatabase(
            "Server=127.0.0.1;Database=Sql2025Test_MilkOfficial;User Id=sa;Password=x;TrustServerCertificate=True");
        Assert.Equal("Sql2025Test_MilkOfficial", named);
    }
}
