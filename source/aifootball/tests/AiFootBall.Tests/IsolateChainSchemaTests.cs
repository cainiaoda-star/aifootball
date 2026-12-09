using AiFootBall.Core.Models;
using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 结构升级的无库回归。对照空库、精简表和重复执行三种形状。
/// 不连接数据库，也不把字段核对写成已通过。
/// </summary>
public class IsolateChainSchemaTests
{
    [Fact]
    public void Script_stays_off_the_production_startup_list()
    {
        Assert.DoesNotContain(IsolateChainSchema.ScriptName, RecommendationSchema.StartupScriptNames);
        var sql = IsolateChainSchema.Load();
        Assert.Contains("THROW 50022", sql, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v5", sql, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v6", sql, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v7", sql, StringComparison.Ordinal);
        Assert.Contains("AiFootBall_Accept_20261120v8", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE dbo.FbJcOddsHistory", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("USE ", sql, StringComparison.OrdinalIgnoreCase);
        foreach (var batch in RecommendationSchema.SplitBatches(sql))
            RecommendationSchema.RejectDatabaseSwitch(batch, IsolateChainSchema.ScriptName);
    }

    [Fact]
    public void Empty_catalog_creates_the_tables_the_chain_reads_and_writes()
    {
        var created = IsolateChainSchema.Plan(IsolateChainSchema.Load())
            .Apply(new Dictionary<string, IReadOnlyCollection<string>>());
        Assert.Contains("StartedAt", created["FbMilkRun"]);
        Assert.Contains("RunDate", created["FbMilkRun"]);
        Assert.Contains("RunId", created["FbMilkPick"]);
        Assert.Contains("ModelVersion", created["FbMilkPick"]);
        Assert.Contains("DivergenceNote", created["FbMilkPick"]);
        Assert.Contains("SettledAt", created["FbMilkPick"]);
        Assert.Contains("SignalCode", created["FbTurnAlert"]);
        Assert.Contains("RunId", created["FbMilkRunDate"]);
        Assert.DoesNotContain("FbMatch", created.Keys);
    }

    [Fact]
    public void Slim_run_missing_pick_and_alert_upgrade_and_repeat_is_stable()
    {
        var plan = IsolateChainSchema.Plan(IsolateChainSchema.Load());
        var once = plan.Apply(new Dictionary<string, IReadOnlyCollection<string>>
        {
            ["FbMilkRun"] = new[] { "RunId", "Status" },
            ["FbMatch"] = new[] { "MatchId", "MatchTime" }
        });
        foreach (var column in new[]
        {
            "StartedAt", "RunDate", "PublishedAt", "FailReason", "RawMatches", "SalesDates",
            "InputCount", "SnapshotRows", "GateRows", "PickRows", "BoardMode", "Note", "VersionTag", "CreatedAt"
        })
            Assert.Contains(column, once["FbMilkRun"]);
        foreach (var column in new[]
        {
            "RunId", "ModelVersion", "DivergenceNote", "Odds", "ModelProbability", "Ev",
            "Hit", "ActualScore", "ActualGoals", "SettledAt", "PlayType", "OptionCode", "MatchTime"
        })
            Assert.Contains(column, once["FbMilkPick"]);
        Assert.Contains("ClearedAt", once["FbTurnAlert"]);
        foreach (var column in new[] { "LeagueName", "HomeTeamName", "AwayTeamName", "HomeScore", "AwayScore", "Handicap", "ResultSpf" })
            Assert.Contains(column, once["FbMatch"]);

        var twice = plan.Apply(once.ToDictionary(pair => pair.Key, pair => (IReadOnlyCollection<string>)pair.Value));
        Assert.Equal(once.Count, twice.Count);
        Assert.Equal(once["FbMilkRun"].Count, twice["FbMilkRun"].Count);
        Assert.Equal(once["FbMilkPick"].Count, twice["FbMilkPick"].Count);
        Assert.Equal(once["FbTurnAlert"].Count, twice["FbTurnAlert"].Count);
        Assert.Equal(once["FbMatch"].Count, twice["FbMatch"].Count);
    }

    [Fact]
    public void Cleanup_shape_then_ensure_creates_odds_history_and_upgrades_a_slim_one()
    {
        var plan = IsolateChainSchema.Plan(IsolateChainSchema.Load());
        var afterCleanup = plan.Apply(new Dictionary<string, IReadOnlyCollection<string>>
        {
            ["FbMilkRun"] = new[] { "RunId", "Status" }
        });
        foreach (var column in new[] { "MatchId", "MatchNo", "PlayType", "OptionCode", "OptionName", "Odds", "CapturedAt" })
            Assert.Contains(column, afterCleanup["FbJcOddsHistory"]);
        Assert.Contains("RunId", afterCleanup["FbMilkPick"]);
        Assert.Contains("SignalCode", afterCleanup["FbTurnAlert"]);

        var slimHistory = plan.Apply(new Dictionary<string, IReadOnlyCollection<string>>
        {
            ["FbJcOddsHistory"] = new[] { "MatchId", "PlayType", "OptionCode", "Odds", "CapturedAt" }
        });
        Assert.Contains("MatchNo", slimHistory["FbJcOddsHistory"]);
        Assert.Contains("OptionName", slimHistory["FbJcOddsHistory"]);
        Assert.DoesNotContain("INSERT", IsolateChainSchema.Load(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unauthorized_or_closed_name_is_refused_before_any_connection()
    {
        var previous = Environment.GetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED");
        Environment.SetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED", null);
        try
        {
            Assert.Throws<InvalidOperationException>(() => IsolateChainSchema.RefuseUnlessAuthorized(AcceptDatabase.Proposed));
            Assert.Throws<InvalidOperationException>(() => IsolateChainSchema.RefuseUnlessAuthorized("AiFootBall_Accept_20261120v8"));
            Assert.Throws<InvalidOperationException>(() => IsolateChainSchema.RefuseUnlessAuthorized("AiFootBall_Accept_20261120v7"));
            Assert.Throws<InvalidOperationException>(() => IsolateChainSchema.RefuseUnlessAuthorized("AiFootBall_Accept_20261120v6"));
            Assert.Throws<InvalidOperationException>(() => IsolateChainSchema.RefuseUnlessAuthorized("AiFootBall_Accept_20261120v5"));
            Assert.Throws<InvalidOperationException>(() => IsolateChainSchema.RefuseUnlessAuthorized("AiFootBall"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("AIFOOTBALL_ACCEPT_AUTHORIZED", previous);
        }
    }
}
