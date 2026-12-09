using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.SaveChain;

/// <summary>
/// prepare 结束后用数据库元数据核对保存、读榜和 API 启动实际点名的对象。
/// 八列的类型见 MilkPickRepository.EnsureColumnsAsync。
/// Recommendation 的类型见 db\01_schema.sql。FbMilkPick.Odds 保持 decimal(8,2)，不放宽。
/// </summary>
public static class SaveChainContract
{
    public readonly record struct TypedColumn(
        string Table, string Column, string TypeName, byte Precision, byte Scale, int MaxLength, bool Nullable);

    public static readonly TypedColumn[] TypedColumns =
    {
        new("FbMilkPick", "CounterHigh", "bit", 0, 0, 0, false),
        new("FbMilkPick", "BaselineProbability", "decimal", 6, 2, 0, true),
        new("FbMilkPick", "BaselineEv", "decimal", 8, 3, 0, true),
        new("FbMilkPick", "ModelLowConfidence", "bit", 0, 0, 0, false),
        new("FbMilkPick", "ModelOverconfident", "bit", 0, 0, 0, false),
        new("FbMilkPick", "DivergenceTag", "nvarchar", 0, 0, 32, true),
        new("FbMilkPick", "DivergenceNote", "nvarchar", 0, 0, 800, true),
        new("FbMilkPick", "ModelVsMarketRatio", "decimal", 8, 4, 0, true),
        new("FbMilkPick", "Odds", "decimal", 8, 2, 0, false),
        new("Recommendation", "MatchNo", "nvarchar", 0, 0, 40, true),
        new("Recommendation", "RecDate", "date", 0, 0, 0, false),
        new("Recommendation", "ActualScore", "nvarchar", 0, 0, 20, true),
        new("Recommendation", "ActualGoals", "int", 0, 0, 0, true),
        new("Recommendation", "ActualResult", "char", 0, 0, 0, true),
        new("Recommendation", "RecResult", "char", 0, 0, 0, true),
        new("Recommendation", "Confidence", "decimal", 6, 2, 0, true),
        new("Recommendation", "Hit", "bit", 0, 0, 0, true),
    };

    public static readonly string[] Tables =
    {
        "FbMatch", "BettingCard", "FbJcOddsHistory", "FbOdds", "FbExchange", "Recommendation",
        "FbMilkPick", "FbMilkGate", "FbMilkProbSnapshot", "FbMilkInput", "FbMilkRun", "FbMilkRunDate",
        "FbMilkSourceMatch", "FbMilkCounterCandidate", "FbTurnAlert", "TicketPlan", "TicketPlanLine",
        "FbMilkModelFitContent", "FbMilkModelFitInstance", "FbMilkModelFitSample",
        "FbMilkModelFitLeague", "FbMilkModelFitTeamLeague", "FbMilkModelFitTeam",
        "LottoRecommendation", "FbBdHistory", "RecommendationVeto", "LottoUserTicket",
        "FbMilkRetryTask", "SyncLog",
    };

    public static readonly (string Table, string Column)[] Columns =
    {
        ("FbMilkPick", "PickDate"), ("FbMilkPick", "MatchId"), ("FbMilkPick", "MatchNo"),
        ("FbMilkPick", "LeagueName"), ("FbMilkPick", "HomeTeam"), ("FbMilkPick", "AwayTeam"),
        ("FbMilkPick", "MatchTime"), ("FbMilkPick", "PlayType"), ("FbMilkPick", "OptionCode"),
        ("FbMilkPick", "OptionName"), ("FbMilkPick", "Odds"), ("FbMilkPick", "ModelProbability"),
        ("FbMilkPick", "Ev"), ("FbMilkPick", "HalfDrawRefined"), ("FbMilkPick", "FatigueTag"),
        ("FbMilkPick", "HomePriceRich"), ("FbMilkPick", "ModelPctPure"), ("FbMilkPick", "ModelVersion"),
        ("FbMilkPick", "RunId"), ("FbMilkPick", "AlertSeverity"), ("FbMilkPick", "AlertReason"),
        ("FbMilkPick", "Voided"), ("FbMilkPick", "VoidedAt"), ("FbMilkPick", "Handicap"),
        ("FbMilkPick", "ActualScore"), ("FbMilkPick", "ActualHalfScore"), ("FbMilkPick", "ActualGoals"),
        ("FbMilkPick", "Hit"), ("FbMilkPick", "SettledAt"),
        ("FbMilkGate", "GateDate"), ("FbMilkGate", "MatchId"), ("FbMilkGate", "RunId"),
        ("FbMilkGate", "Verdict"), ("FbMilkGate", "MarketSource"),
        ("FbMilkProbSnapshot", "SnapshotDate"), ("FbMilkProbSnapshot", "MatchId"),
        ("FbMilkProbSnapshot", "PlayType"), ("FbMilkProbSnapshot", "OptionCode"),
        ("FbMilkProbSnapshot", "MarketPct"), ("FbMilkProbSnapshot", "ModelPctPure"),
        ("FbMilkProbSnapshot", "BlendedPct"), ("FbMilkProbSnapshot", "RunId"),
        ("FbMilkInput", "InputDate"), ("FbMilkInput", "MatchId"), ("FbMilkInput", "RunId"),
        ("FbMilkInput", "ResolvedLeague"), ("FbMilkInput", "TotalLine"),
        ("FbMilkInput", "LambdaHome"), ("FbMilkInput", "LambdaAway"),
        ("FbMilkRun", "RunId"), ("FbMilkRun", "Status"), ("FbMilkRun", "PublishedAt"),
        ("FbMilkRun", "FailReason"), ("FbMilkRun", "ModelFitInstanceId"),
        ("FbMilkRunDate", "RunId"), ("FbMilkRunDate", "SalesDate"), ("FbMilkRunDate", "PickCount"),
        ("FbMilkSourceMatch", "RunId"), ("FbMilkSourceMatch", "MatchId"), ("FbMilkSourceMatch", "Outcome"),
        ("FbMilkCounterCandidate", "PickDate"), ("FbMilkCounterCandidate", "MatchId"),
        ("FbMilkCounterCandidate", "OptionCode"), ("FbMilkCounterCandidate", "Verdict"),
        ("TicketPlanLine", "PlayType"), ("TicketPlanLine", "PickCode"),
        ("TicketPlanLine", "LegProbability"), ("TicketPlanLine", "ModelProbability"),
        ("TicketPlanLine", "MarketProbability"),
        ("FbJcOddsHistory", "MatchId"), ("FbJcOddsHistory", "MatchNo"), ("FbJcOddsHistory", "PlayType"),
        ("FbJcOddsHistory", "OptionCode"), ("FbJcOddsHistory", "OptionName"), ("FbJcOddsHistory", "Odds"),
        ("FbJcOddsHistory", "CapturedAt"),
        ("FbTurnAlert", "SignalCode"), ("FbTurnAlert", "ClearedAt"),
        ("FbMatch", "HomeScore"), ("FbMatch", "AwayScore"), ("FbMatch", "ResultSpf"), ("FbMatch", "Status"),
        ("Recommendation", "RecId"), ("Recommendation", "Board"), ("Recommendation", "Expect"),
        ("Recommendation", "MatchId"), ("Recommendation", "HomeTeam"), ("Recommendation", "AwayTeam"),
        ("Recommendation", "MatchTime"), ("Recommendation", "SignalLevel"), ("Recommendation", "IsCoverAll"),
        ("Recommendation", "SignalDesc"), ("Recommendation", "Score1"), ("Recommendation", "Score2"),
        ("Recommendation", "Goals1"), ("Recommendation", "Goals2"), ("Recommendation", "RecHandicap"),
        ("Recommendation", "RecHalfFull"), ("Recommendation", "CreatedAt"),
        ("Recommendation", "Handicap"), ("Recommendation", "HandicapHit"),
        ("Recommendation", "HitProbability"), ("Recommendation", "HitProbNote"),
        ("Recommendation", "PickOdds"), ("Recommendation", "MarketProb"),
        ("Recommendation", "ModelTag"), ("Recommendation", "DataAt"),
        ("FbMilkRetryTask", "SalesDate"), ("FbMilkRetryTask", "SlotAt"),
        ("FbMilkRetryTask", "SourceRunId"), ("FbMilkRetryTask", "FailedAt"),
        ("FbMilkRetryTask", "NotBefore"), ("FbMilkRetryTask", "AttemptCount"),
        ("FbMilkRetryTask", "ReclaimCount"), ("FbMilkRetryTask", "Status"),
        ("FbMilkRetryTask", "Owner"), ("FbMilkRetryTask", "LeaseUntil"),
        ("FbMilkRetryTask", "ResultRunId"), ("FbMilkRetryTask", "ResultNote"),
        ("FbMilkRetryTask", "FinishedAt"),
        ("SyncLog", "TaskName"), ("SyncLog", "Source"), ("SyncLog", "StartedAt"),
        ("SyncLog", "Status"), ("SyncLog", "Message"),
    };

    public static readonly (string Table, string Index)[] Indexes =
    {
        ("FbMilkPick", "UX_FbMilkPick_Run"),
        ("FbMilkGate", "UX_FbMilkGate_Run"),
        ("Recommendation", "UQ_Recommendation_Slot"),
        ("Recommendation", "IX_Recommendation_Calibration"),
        ("FbJcOddsHistory", "IX_JcOddsHistory_ByMatch"),
        ("FbMilkRetryTask", "UX_FbMilkRetryTask_Slot"),
    };

    public static IReadOnlyList<string> Gaps(
        IReadOnlySet<string> tables,
        IReadOnlyDictionary<(string Table, string Column), ColumnMeta> columns,
        IReadOnlySet<(string Table, string Index)> indexes)
    {
        var gaps = new List<string>();
        foreach (var table in Tables)
            if (!tables.Contains(table))
                gaps.Add("dbo." + table + " 缺少表");
        foreach (var column in Columns.Concat(TypedColumns.Select(x => (x.Table, x.Column))))
            if (!columns.ContainsKey(column))
                gaps.Add($"dbo.{column.Table}.{column.Column} 缺少列");
        foreach (var typed in TypedColumns)
        {
            if (!columns.TryGetValue((typed.Table, typed.Column), out var actual))
                continue;
            if (!string.Equals(actual.TypeName, typed.TypeName, StringComparison.OrdinalIgnoreCase)
                || actual.Nullable != typed.Nullable
                || (typed.TypeName == "decimal" && (actual.Precision != typed.Precision || actual.Scale != typed.Scale))
                || (typed.TypeName == "nvarchar" && actual.MaxLength != typed.MaxLength))
            {
                gaps.Add($"dbo.{typed.Table}.{typed.Column} 类型不符：实际 {actual.TypeName}({actual.Precision},{actual.Scale}) len={actual.MaxLength} null={actual.Nullable}");
            }
        }
        foreach (var index in Indexes)
            if (!indexes.Contains(index))
                gaps.Add($"dbo.{index.Table}.{index.Index} 缺少索引");
        return gaps;
    }

    public static async Task<IReadOnlyList<string>> ReadGapsAsync(string connection)
    {
        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        var tables = (await conn.QueryAsync<string>(
            "SELECT t.name FROM sys.tables t WHERE SCHEMA_NAME(t.schema_id)=N'dbo'")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var columnRows = await conn.QueryAsync<ColumnMeta>(
            """
            SELECT t.name AS TableName, c.name AS ColumnName, ty.name AS TypeName,
                   c.precision AS Precision, c.scale AS Scale, c.max_length AS MaxLength, c.is_nullable AS Nullable
            FROM sys.tables t
            JOIN sys.columns c ON c.object_id=t.object_id
            JOIN sys.types ty ON ty.user_type_id=c.user_type_id
            WHERE SCHEMA_NAME(t.schema_id)=N'dbo'
            """);
        var columns = columnRows.ToDictionary(x => (x.TableName, x.ColumnName), x => x);
        var indexRows = await conn.QueryAsync<(string TableName, string IndexName)>(
            """
            SELECT OBJECT_NAME(i.object_id) AS TableName, i.name AS IndexName
            FROM sys.indexes i
            JOIN sys.tables t ON t.object_id=i.object_id
            WHERE i.name IS NOT NULL AND SCHEMA_NAME(t.schema_id)=N'dbo'
            """);
        var indexes = indexRows.Select(x => (x.TableName, x.IndexName)).ToHashSet();
        return Gaps(tables, columns, indexes);
    }

    public sealed class ColumnMeta
    {
        public string TableName { get; set; } = "";
        public string ColumnName { get; set; } = "";
        public string TypeName { get; set; } = "";
        public byte Precision { get; set; }
        public byte Scale { get; set; }
        public int MaxLength { get; set; }
        public bool Nullable { get; set; }
    }
}
