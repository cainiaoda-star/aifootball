using AiFootBall.Data;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>bd-history MERGE 幂等与 COALESCE 保护（无库；锁死 SQL 文本口径）。</summary>
public class BdHistoryUpsertSqlTests
{
    [Fact]
    public void MergeSql_Uses_Expect_MatchNo_Key()
    {
        var sql = BdHistoryRepository.UpsertMergeSql;
        Assert.Contains("t.Expect = s.Expect AND t.MatchNo = s.MatchNo", sql, StringComparison.Ordinal);
        Assert.Contains("WHEN NOT MATCHED THEN INSERT", sql, StringComparison.Ordinal);
        Assert.Contains("WHEN MATCHED THEN UPDATE SET", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void MergeSql_Coalesce_Protects_ResultSp_And_Scores()
    {
        var sql = BdHistoryRepository.UpsertMergeSql;
        Assert.Contains("HomeScore = COALESCE(@HomeScore, t.HomeScore)", sql, StringComparison.Ordinal);
        Assert.Contains("AwayScore = COALESCE(@AwayScore, t.AwayScore)", sql, StringComparison.Ordinal);
        Assert.Contains("ResultCode = COALESCE(@ResultCode, t.ResultCode)", sql, StringComparison.Ordinal);
        Assert.Contains("ResultSp = COALESCE(@ResultSp, t.ResultSp)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void MergeSql_Coalesce_Protects_AvgOdds()
    {
        var sql = BdHistoryRepository.UpsertMergeSql;
        Assert.Contains("AvgHome = COALESCE(@AvgHome, t.AvgHome)", sql, StringComparison.Ordinal);
        Assert.Contains("AvgDraw = COALESCE(@AvgDraw, t.AvgDraw)", sql, StringComparison.Ordinal);
        Assert.Contains("AvgAway = COALESCE(@AvgAway, t.AvgAway)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void MergeSql_Does_Not_Blind_Overwrite_ResultSp_With_Bare_Param()
    {
        // 禁止旧写法 ResultSp = @ResultSp（无 COALESCE）把非空盖回 NULL
        var sql = BdHistoryRepository.UpsertMergeSql;
        Assert.DoesNotContain("ResultSp = @ResultSp,", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("HomeScore = @HomeScore,", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Coalesce_Semantics_Incoming_Null_Keeps_Existing()
    {
        decimal? existing = 2.35m;
        decimal? incoming = null;
        Assert.Equal(existing, incoming ?? existing);
        int? scoreExisting = 3;
        int? scoreIncoming = null;
        Assert.Equal(scoreExisting, scoreIncoming ?? scoreExisting);
    }

    [Fact]
    public void Coalesce_Semantics_Incoming_Value_Replaces()
    {
        decimal? existing = 2.35m;
        decimal? incoming = 2.80m;
        Assert.Equal(2.80m, incoming ?? existing);
    }
}
