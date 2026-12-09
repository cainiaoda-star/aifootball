using System.Reflection;
using System.Text.RegularExpressions;
using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 核对编译进 Data.dll 的 15 号脚本，以及 EnsureAsync 使用的同一拆批入口。
/// 不连接数据库。不能据此声称 SQL Server 已经按缺表、缺列或完整表执行过。
/// </summary>
public class JcOddsIndexStartupTests
{
    private static readonly string[] IndexColumns =
    {
        "MatchId", "PlayType", "CapturedAt", "OptionCode", "OptionName", "Odds"
    };

    private static string ReadEmbedded(string fileName)
    {
        var name = RecommendationSchema.ResourcePrefix + fileName;
        using var stream = typeof(RecommendationSchema).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("没有嵌入资源 " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string WithoutStrings(string batch)
    {
        var noN = Regex.Replace(batch, @"N'(?:[^']|'')*'", " ");
        return Regex.Replace(noN, @"'(?:[^']|'')*'", " ");
    }

    [Fact]
    public void Startup_List_Has_No_Return_Then_Later_Batch()
    {
        foreach (var file in RecommendationSchema.StartupScriptNames)
        {
            var batches = RecommendationSchema.SplitBatches(ReadEmbedded(file)).ToList();
            for (var i = 0; i < batches.Count; i++)
            {
                if (!Regex.IsMatch(batches[i], @"(?im)(?<![@\w])RETURN\b")) continue;
                for (var j = i + 1; j < batches.Count; j++)
                {
                    var later = WithoutStrings(batches[j]);
                    Assert.DoesNotMatch(
                        @"(?is)\b(CREATE|ALTER|DROP|INSERT|UPDATE|DELETE|MERGE)\b",
                        later);
                }
            }
        }
    }

    [Fact]
    public async Task Index_Script_Keeps_Create_Inside_The_Guarded_Batch()
    {
        var sql = ReadEmbedded("15_jc_odds_index.sql");
        var executable = Regex.Replace(sql, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        executable = Regex.Replace(executable, @"--.*?$", " ", RegexOptions.Multiline);
        Assert.Contains("15_jc_odds_index.sql", RecommendationSchema.StartupScriptNames);
        Assert.DoesNotContain("RETURN", executable, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE", executable, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ADD ", executable, StringComparison.OrdinalIgnoreCase);

        var batches = RecommendationSchema.SplitBatches(sql).ToList();
        var guarded = Assert.Single(batches, b => b.Contains("IX_JcOddsHistory_ByMatch", StringComparison.Ordinal));
        Assert.Contains("OBJECT_ID(N'dbo.FbJcOddsHistory'", guarded, StringComparison.Ordinal);
        Assert.Contains("THROW 50015", guarded, StringComparison.Ordinal);
        Assert.Contains("不自动加列", guarded, StringComparison.Ordinal);
        Assert.Contains("不存在", guarded, StringComparison.Ordinal);
        Assert.Contains("EXEC", guarded, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE", WithoutStrings(guarded), StringComparison.OrdinalIgnoreCase);

        var checkedColumns = Regex.Matches(guarded, @"COL_LENGTH\(N'dbo\.FbJcOddsHistory', N'([^']+)'\)")
            .Select(m => m.Groups[1].Value)
            .ToArray();
        Assert.Equal(IndexColumns, checkedColumns);

        foreach (var column in IndexColumns)
            Assert.Contains(column, guarded, StringComparison.Ordinal);

        var seen = new List<string>();
        await RecommendationSchema.ExecuteStartupAsync(
            "Sql2025Test_JcIndex",
            file => file == "15_jc_odds_index.sql" ? sql : "SELECT 1 AS OtherStartup;",
            (batch, _) =>
            {
                seen.Add(batch);
                return Task.CompletedTask;
            });

        Assert.Contains(seen, b => b == guarded);
        Assert.All(seen, batch =>
        {
            Assert.DoesNotContain("USE ", batch, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CREATE DATABASE", batch, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Embedded_Batch_Orders_Skip_Diagnose_Create_And_Repeat()
    {
        var batches = RecommendationSchema.SplitBatches(ReadEmbedded("15_jc_odds_index.sql")).ToList();
        var guarded = Assert.Single(batches, b => b.Contains("IX_JcOddsHistory_ByMatch", StringComparison.Ordinal));
        var index = batches.IndexOf(guarded);
        for (var later = index + 1; later < batches.Count; later++)
            Assert.DoesNotContain("CREATE", WithoutStrings(batches[later]), StringComparison.OrdinalIgnoreCase);

        var nullAt = guarded.IndexOf("IF @obj IS NULL", StringComparison.Ordinal);
        var elseAt = guarded.IndexOf("ELSE", nullAt, StringComparison.Ordinal);
        var throwAt = guarded.IndexOf("THROW 50015", elseAt, StringComparison.Ordinal);
        var existsAt = guarded.IndexOf("IF NOT EXISTS", throwAt, StringComparison.Ordinal);
        var execAt = guarded.IndexOf("EXEC", existsAt, StringComparison.Ordinal);
        var repeatAt = guarded.LastIndexOf("ELSE", StringComparison.Ordinal);
        Assert.True(nullAt >= 0 && elseAt > nullAt && throwAt > elseAt && existsAt > throwAt && execAt > existsAt && repeatAt > execAt);

        var missingTable = guarded[nullAt..elseAt];
        Assert.Contains("不存在", missingTable, StringComparison.Ordinal);
        Assert.DoesNotContain("EXEC", missingTable, StringComparison.Ordinal);
        Assert.DoesNotContain("THROW", missingTable, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE", missingTable, StringComparison.OrdinalIgnoreCase);

        var diagnose = guarded[elseAt..existsAt];
        foreach (var column in IndexColumns)
            Assert.Contains($"COL_LENGTH(N'dbo.FbJcOddsHistory', N'{column}')", diagnose, StringComparison.Ordinal);
        Assert.Contains("THROW 50015", diagnose, StringComparison.Ordinal);
        Assert.Contains("FbJcOddsHistory", diagnose, StringComparison.Ordinal);
        Assert.Contains("IX_JcOddsHistory_ByMatch", diagnose, StringComparison.Ordinal);
        Assert.Contains("不自动加列", diagnose, StringComparison.Ordinal);
        Assert.Contains("不猜测列类型", diagnose, StringComparison.Ordinal);
        Assert.DoesNotContain("EXEC", diagnose, StringComparison.Ordinal);

        var create = guarded[existsAt..repeatAt];
        Assert.Contains("key_ordinal = 1", create, StringComparison.Ordinal);
        Assert.Contains("c.name = N'MatchId'", create, StringComparison.Ordinal);
        Assert.Contains("EXEC(N'CREATE NONCLUSTERED INDEX IX_JcOddsHistory_ByMatch", create, StringComparison.Ordinal);
        foreach (var column in IndexColumns)
            Assert.Contains(column, create, StringComparison.Ordinal);

        var repeat = guarded[repeatAt..];
        Assert.Contains("不重复建", repeat, StringComparison.Ordinal);
        Assert.DoesNotContain("EXEC", repeat, StringComparison.Ordinal);
    }
}
