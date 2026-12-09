using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.SaveChain;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 验收入口的拒绝条件和脚本边界。不连接数据库，不访问源站。
/// 不能据此声称 SaveMilkAsync 已经在 SQL Server 上跑过。
/// </summary>
public class SaveChainEntryTests
{
    [Fact]
    public void Guard_Rejects_Missing_Forbidden_And_Mismatched_Databases()
    {
        Assert.Contains("没有库名", SaveChainGuard.RejectConnection(
            "Server=localhost;User Id=sa;Password=x", "Synthetic", "SRV"));
        Assert.Contains("AiFootBall", SaveChainGuard.RejectConnection(
            "Server=localhost;Database=AiFootBall;User Id=sa;Password=x", "AiFootBall", "SRV"));
        Assert.Contains("系统库", SaveChainGuard.RejectConnection(
            "Server=localhost;Initial Catalog=master;User Id=sa;Password=x", "master", "SRV"));
        Assert.Contains("不一致", SaveChainGuard.RejectConnection(
            "Server=localhost;Database=Other;User Id=sa;Password=x", "Synthetic", "SRV"));
        Assert.Null(SaveChainGuard.RejectConnection(
            "Server=localhost;Database=Synthetic;User Id=sa;Password=x", "Synthetic", "SRV"));
        Assert.Contains("不一致", SaveChainGuard.RejectLive("OTHER", "Synthetic", "SRV", "Synthetic"));
        Assert.Contains("不一致", SaveChainGuard.RejectLive("SRV", "WrongDb", "SRV", "Synthetic"));
        Assert.Contains("AiFootBall", SaveChainGuard.RejectLive("SRV", "AiFootBall", "SRV", "AiFootBall"));
        Assert.Contains("系统库", SaveChainGuard.RejectLive("SRV", "master", "SRV", "master"));
        Assert.Contains("DB_NAME() 为空", SaveChainGuard.RejectLive("SRV", "", "SRV", "Synthetic"));
        Assert.Contains("@@SERVERNAME 为空", SaveChainGuard.RejectLive("  ", "Synthetic", "SRV", "Synthetic"));
        Assert.Null(SaveChainGuard.RejectLive("SRV", "Synthetic", "srv", "synthetic"));
    }

    [Fact]
    public void Live_Identity_Sql_Quotes_Reserved_Aliases_And_Keeps_The_Same_Mapping()
    {
        var sql = SaveChainRunner.LiveIdentitySql;
        Assert.Contains("AS [Server]", sql, StringComparison.Ordinal);
        Assert.Contains("AS [Database]", sql, StringComparison.Ordinal);
        Assert.Contains("@@SERVERNAME", sql, StringComparison.Ordinal);
        Assert.Contains("DB_NAME()", sql, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\bAS\s+Server\b", sql);
        Assert.DoesNotMatch(@"\bAS\s+Database\b", sql);

        var runner = File.ReadAllText(SaveChainSource("SaveChainRunner.cs"));
        var program = File.ReadAllText(SaveChainSource("Program.cs"));
        Assert.Contains("QuerySingleAsync<(string Server, string Database)>(LiveIdentitySql)", runner, StringComparison.Ordinal);
        Assert.Contains("SaveChainGuard.RejectLive(live.Server, live.Database, server, database)", runner, StringComparison.Ordinal);
        Assert.Equal(1, Count(runner, "await ReadLiveAsync("));
        Assert.Equal(2, Count(runner, "await GuardAsync("));
        Assert.Contains("return await SaveChainRunner.GuardAsync(", program, StringComparison.Ordinal);
        Assert.Contains("return await SaveChainRunner.PrepareAsync(", program, StringComparison.Ordinal);
        Assert.Contains("return await SaveChainRunner.RunScenarioAsync(", program, StringComparison.Ordinal);
        Assert.Equal(1, Count(program, "SaveChainRunner.GuardAsync("));
        Assert.DoesNotContain("DB_NAME()", program, StringComparison.Ordinal);
    }

    [Fact]
    public void Product_Self_Heal_Adds_The_Eight_Save_Columns_From_Existing_Definitions()
    {
        var repo = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.Data", "MilkPickRepository.cs")));
        Assert.Contains("ADD CounterHigh bit NOT NULL CONSTRAINT DF_FbMilkPick_CounterHigh DEFAULT(0)", repo, StringComparison.Ordinal);
        Assert.Contains("ADD BaselineProbability decimal(6,2) NULL", repo, StringComparison.Ordinal);
        Assert.Contains("ADD BaselineEv decimal(8,3) NULL", repo, StringComparison.Ordinal);
        Assert.Contains("ADD ModelLowConfidence bit NOT NULL CONSTRAINT DF_FbMilkPick_LowConf DEFAULT(0)", repo, StringComparison.Ordinal);
        Assert.Contains("ADD ModelOverconfident bit NOT NULL CONSTRAINT DF_FbMilkPick_OverConf DEFAULT(0)", repo, StringComparison.Ordinal);
        Assert.Contains("ADD DivergenceTag nvarchar(16) NULL", repo, StringComparison.Ordinal);
        Assert.Contains("ADD DivergenceNote nvarchar(400) NULL", repo, StringComparison.Ordinal);
        Assert.Contains("ADD ModelVsMarketRatio decimal(8,4) NULL", repo, StringComparison.Ordinal);

        Assert.Equal("bit", Column("CounterHigh").TypeName);
        Assert.False(Column("CounterHigh").Nullable);
        Assert.Equal((byte)6, Column("BaselineProbability").Precision);
        Assert.Equal((byte)2, Column("BaselineProbability").Scale);
        Assert.True(Column("BaselineProbability").Nullable);
        Assert.Equal((byte)8, Column("BaselineEv").Precision);
        Assert.Equal((byte)3, Column("BaselineEv").Scale);
        Assert.Equal((byte)4, Column("ModelVsMarketRatio").Scale);
        Assert.Equal(32, Column("DivergenceTag").MaxLength);
        Assert.Equal(800, Column("DivergenceNote").MaxLength);
    }

    [Fact]
    public void Prepare_Reports_Missing_Contract_And_Does_Not_Claim_Success()
    {
        var runner = File.ReadAllText(SaveChainSource("SaveChainRunner.cs"));
        var heal = runner.IndexOf("ApplyProductSelfHealAsync", StringComparison.Ordinal);
        var startup = runner.IndexOf("RecommendationSchema.EnsureAsync", StringComparison.Ordinal);
        var read = runner.IndexOf("SaveChainContract.ReadGapsAsync", StringComparison.Ordinal);
        var ok = runner.IndexOf("STEP prepare ok", StringComparison.Ordinal);
        Assert.True(heal > 0 && startup > heal && read > startup && ok > read);
        Assert.Contains("return 3;", runner, StringComparison.Ordinal);

        var complete = CompleteMetadata();
        Assert.Empty(SaveChainContract.Gaps(complete.Tables, complete.Columns, complete.Indexes));

        complete.Columns.Remove(("FbMilkPick", "CounterHigh"));
        var missing = SaveChainContract.Gaps(complete.Tables, complete.Columns, complete.Indexes);
        Assert.Contains(missing, x => x.Contains("FbMilkPick.CounterHigh", StringComparison.Ordinal) && x.Contains("缺少列", StringComparison.Ordinal));

        var wrong = CompleteMetadata();
        wrong.Columns[("FbMilkPick", "BaselineEv")] = new SaveChainContract.ColumnMeta
        {
            TableName = "FbMilkPick", ColumnName = "BaselineEv", TypeName = "decimal",
            Precision = 8, Scale = 4, Nullable = true
        };
        var typed = SaveChainContract.Gaps(wrong.Tables, wrong.Columns, wrong.Indexes);
        Assert.Contains(typed, x => x.Contains("BaselineEv", StringComparison.Ordinal) && x.Contains("类型不符", StringComparison.Ordinal));
    }

    [Fact]
    public void Phase_Source_Matches_The_Input_And_Does_Not_Invent_Rejections()
    {
        Assert.Equal(new[] { "A", "B", "C-prior", "C-after", "D-prior", "D-fault", "E", "F" },
            SaveChainPhases.All.Select(p => p.Name).ToArray());
        foreach (var phase in SaveChainPhases.All)
        {
            Assert.Same(phase.Matches, phase.SourceMatches);
            Assert.Same(phase.Matches, phase.InputMatches);
            Assert.NotEmpty(phase.Matches);
        }

        Assert.Equal(new[] { SaveChainRunner.NormalMatch }, SaveChainPhases.A.Matches);
        Assert.Equal(new[] { SaveChainRunner.NormalMatch }, SaveChainPhases.CPrior.Matches);
        Assert.Equal(new[] { SaveChainRunner.NormalMatch }, SaveChainPhases.DPrior.Matches);
        Assert.Equal(new[] { SaveChainRunner.NormalMatch }, SaveChainPhases.DFault.Matches);
        Assert.Equal(new[] { SaveChainRunner.NormalMatch }, SaveChainPhases.E.Matches);
        Assert.Equal(new[] { SaveChainRunner.NormalMatch }, SaveChainPhases.F.Matches);
        Assert.Equal(SaveChainPhases.StandardBfImplied, SaveChainPhases.A.BfImpliedSum);
        Assert.Equal(SaveChainPhases.StandardBfImplied, SaveChainPhases.B.BfImpliedSum);
        Assert.Equal(SaveChainPhases.WideBfImplied, SaveChainPhases.F.BfImpliedSum);
        Assert.False(SaveChainPhases.F.RequiresPriorSuccess);
        Assert.Equal(
            new[] { SaveChainRunner.NormalMatch, SaveChainRunner.UnnormalizedMatch, SaveChainRunner.UnitMatch },
            SaveChainPhases.B.Matches);
        Assert.Equal(
            new[] { SaveChainRunner.UnnormalizedMatch, SaveChainRunner.UnitMatch },
            SaveChainPhases.CAfter.Matches);
        Assert.DoesNotContain(SaveChainRunner.NormalMatch, SaveChainPhases.CAfter.Matches);

        Assert.False(SaveChainPhases.A.RequiresPriorSuccess);
        Assert.True(SaveChainPhases.CAfter.RequiresPriorSuccess);
        Assert.True(SaveChainPhases.DFault.RequiresPriorSuccess);
        Assert.False(SaveChainPhases.DPrior.RequiresPriorSuccess);

        var trim = SaveChainPhases.FixtureSourceTrimSql;
        Assert.Contains("BETWEEN 910000101 AND 910000103", trim, StringComparison.Ordinal);
        Assert.Contains("NOT IN @keep", trim, StringComparison.Ordinal);
        Assert.DoesNotContain("FbMilkPick", trim, StringComparison.Ordinal);
        Assert.DoesNotContain("FbMilkRun", trim, StringComparison.Ordinal);
        Assert.DoesNotContain("FbMilkRunDate", trim, StringComparison.Ordinal);

        var runner = File.ReadAllText(SaveChainSource("SaveChainRunner.cs"));
        Assert.Contains("AlignSourceAsync(conn, slate, phase, serverNow)", runner, StringComparison.Ordinal);
        Assert.Contains("SaveAsync(service, slate, phase.Matches)", runner, StringComparison.Ordinal);
        Assert.Contains("Book(id, no, captured, phase.BfImpliedSum)", runner, StringComparison.Ordinal);
        Assert.DoesNotContain("MarketPct =", runner, StringComparison.Ordinal);
        Assert.DoesNotContain("new[] { NormalMatch, UnnormalizedMatch, UnitMatch }", runner, StringComparison.Ordinal);

        var narrow = SaveChainRunner.PreviewBfMarketSum(SaveChainPhases.StandardBfImplied);
        var wide = SaveChainRunner.PreviewBfMarketSum(SaveChainPhases.WideBfImplied);
        Assert.InRange(narrow, 99m, 101m);
        Assert.InRange(wide, 103.425m, 103.536m);
        Assert.NotEqual(narrow, wide);
    }

    [Fact]
    public void Official_Face_Reads_Persisted_Odds_And_Startup_Schema_Is_Complete()
    {
        var repo = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.Data", "MilkPickRepository.cs")));
        var face = MilkPickRepository.OfficialFaceSql;
        Assert.Contains("FROM dbo.FbMilkPick", face, StringComparison.Ordinal);
        Assert.Contains("Odds", face, StringComparison.Ordinal);
        Assert.Contains("RunId=@run", face, StringComparison.Ordinal);
        Assert.Contains("PickDate=@d", face, StringComparison.Ordinal);
        Assert.DoesNotContain("FbJcOddsHistory", face, StringComparison.Ordinal);
        Assert.Contains("public const string OfficialFaceSql", repo, StringComparison.Ordinal);

        var service = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.Sources", "RecommendationService.cs")));
        Assert.Contains("await OfficialFaceAsync(pickDate, runId)", service, StringComparison.Ordinal);
        Assert.DoesNotContain("plan.Writes.SelectMany(w => w.Picks).ToList()", service, StringComparison.Ordinal);

        var runner = File.ReadAllText(SaveChainSource("SaveChainRunner.cs"));
        Assert.Contains("GetOfficialFaceAsync", runner, StringComparison.Ordinal);
        Assert.Contains("odds != row.Odds", runner, StringComparison.Ordinal);

        Assert.Equal((byte)8, Column("Odds").Precision);
        Assert.Equal((byte)2, Column("Odds").Scale);
        Assert.False(Column("Odds").Nullable);
        Assert.Equal("date", Column("RecDate").TypeName);
        Assert.False(Column("RecDate").Nullable);
        Assert.Equal(40, Column("MatchNo").MaxLength);

        var objects = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "schema", "00_objects.sql")));
        var official = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "db", "01_schema.sql")));
        var prepared = RecommendationColumns(objects);
        var defined = RecommendationColumns(official);
        Assert.Equal(defined.OrderBy(x => x, StringComparer.Ordinal), prepared.OrderBy(x => x, StringComparer.Ordinal));
        foreach (var name in new[] { "MatchNo", "RecDate", "ActualScore", "ActualGoals", "ActualResult" })
            Assert.Contains(("Recommendation", name), SaveChainContract.Columns.Concat(
                SaveChainContract.TypedColumns.Select(x => (x.Table, x.Column))));
        Assert.Contains("LottoRecommendation", SaveChainContract.Tables);
        Assert.Contains("FbBdHistory", SaveChainContract.Tables);
        Assert.Contains("RecommendationVeto", SaveChainContract.Tables);
        Assert.Contains("LottoUserTicket", SaveChainContract.Tables);
        Assert.Contains(("Recommendation", "UQ_Recommendation_Slot"), SaveChainContract.Indexes);
        Assert.Contains(("FbJcOddsHistory", "IX_JcOddsHistory_ByMatch"), SaveChainContract.Indexes);

        var missing = CompleteMetadata();
        missing.Columns.Remove(("Recommendation", "MatchNo"));
        Assert.Contains(SaveChainContract.Gaps(missing.Tables, missing.Columns, missing.Indexes),
            x => x.Contains("Recommendation.MatchNo", StringComparison.Ordinal));
    }

    private static HashSet<string> RecommendationColumns(string sql)
    {
        var start = sql.IndexOf("CREATE TABLE dbo.Recommendation", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var open = sql.IndexOf('(', start);
        var depth = 0;
        var end = open;
        for (var i = open; i < sql.Length; i++)
        {
            if (sql[i] == '(') depth++;
            else if (sql[i] == ')' && --depth == 0)
            {
                end = i;
                break;
            }
        }
        var body = sql[open..end];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
            body, @"(?m)^\s*([A-Za-z][A-Za-z0-9]*)\s+(?:BIGINT|VARCHAR|NVARCHAR|CHAR|DECIMAL|INT|BIT|DATE|DATETIME2)\b"))
            names.Add(match.Groups[1].Value);
        Assert.Contains("MatchNo", names);
        return names;
    }

    [Fact]
    public void Tool_Sql_Has_No_Other_Unquoted_Reserved_Aliases()
    {
        var root = Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(), "src", "AiFootBall.SaveChain"));
        Assert.True(Directory.Exists(root), root);
        var hits = new List<string>();
        foreach (var file in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                continue;
            var ext = Path.GetExtension(file);
            if (ext is not ".cs" and not ".sql") continue;
            var text = File.ReadAllText(file);
            foreach (var word in new[] { "Database", "Server" })
            {
                foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                    text, @"\bAS\s+" + word + @"\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    hits.Add(Path.GetFileName(file) + ":" + match.Value);
            }
        }
        Assert.Empty(hits);
    }

    [Fact]
    public void Schema_Scripts_Do_Not_Create_Or_Switch_Database()
    {
        var dir = Path.Combine(FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "schema");
        dir = Path.GetFullPath(dir);
        Assert.True(Directory.Exists(dir), dir);
        foreach (var file in Directory.GetFiles(dir, "*.sql"))
        {
            var sql = File.ReadAllText(file);
            var executable = System.Text.RegularExpressions.Regex.Replace(sql, @"/\*.*?\*/", " ", System.Text.RegularExpressions.RegexOptions.Singleline);
            executable = System.Text.RegularExpressions.Regex.Replace(executable, @"--.*?$", " ", System.Text.RegularExpressions.RegexOptions.Multiline);
            Assert.DoesNotContain("CREATE DATABASE", executable, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("USE ", executable, StringComparison.OrdinalIgnoreCase);
            foreach (var batch in RecommendationSchema.SplitBatches(sql))
                RecommendationSchema.RejectDatabaseSwitch(batch, Path.GetFileName(file));
        }
        var order = File.ReadAllText(Path.Combine(dir, "order.txt"));
        Assert.DoesNotContain("01_schema", order, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("90_fault", order, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("19_sync_log.sql", order, StringComparison.Ordinal);
    }

    [Fact]
    public void Api_Project_Does_Not_Reference_The_Tool()
    {
        var csproj = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.Api", "AiFootBall.Api.csproj")));
        Assert.DoesNotContain("AiFootBall.SaveChain", csproj, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unconfigured_Save_Does_Not_Call_The_Network()
    {
        var blocker = new BlockingHandler();
        var svc = new RecommendationService(
            new BettingCardSource(new HttpClient(blocker)),
            new BettingRepository(new SqlConnectionFactory("Server=127.0.0.1;Database=Synthetic;User Id=sa;Password=x")),
            new JcOddsRepository(new SqlConnectionFactory("Server=127.0.0.1;Database=Synthetic;User Id=sa;Password=x")));
        Assert.Null(svc.BeforeQuarantine);
        var outcome = await svc.SaveMilkAsync(new List<MatchRecommendation>(), default);
        Assert.Equal(MilkSaveKind.NotConfigured, outcome.Kind);
        Assert.Equal(0, blocker.Attempts);
    }

    private static SaveChainContract.TypedColumn Column(string name)
        => Assert.Single(SaveChainContract.TypedColumns, x => x.Column == name);

    private static (HashSet<string> Tables, Dictionary<(string Table, string Column), SaveChainContract.ColumnMeta> Columns, HashSet<(string Table, string Index)> Indexes) CompleteMetadata()
    {
        var tables = SaveChainContract.Tables.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var columns = new Dictionary<(string Table, string Column), SaveChainContract.ColumnMeta>();
        foreach (var column in SaveChainContract.Columns)
            columns[(column.Table, column.Column)] = new SaveChainContract.ColumnMeta
            {
                TableName = column.Table, ColumnName = column.Column, TypeName = "nvarchar", Nullable = true
            };
        foreach (var typed in SaveChainContract.TypedColumns)
            columns[(typed.Table, typed.Column)] = new SaveChainContract.ColumnMeta
            {
                TableName = typed.Table, ColumnName = typed.Column, TypeName = typed.TypeName,
                Precision = typed.Precision, Scale = typed.Scale, MaxLength = typed.MaxLength, Nullable = typed.Nullable
            };
        var indexes = SaveChainContract.Indexes.ToHashSet();
        return (tables, columns, indexes);
    }

    private static string SaveChainSource(string file)
        => Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(), "src", "AiFootBall.SaveChain", file));

    private static int Count(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }
}
