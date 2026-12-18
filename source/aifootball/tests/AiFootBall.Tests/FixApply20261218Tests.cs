using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class CriticalJobsTests
{
    [Fact]
    public void Evaluate_Lists_Job_When_DefaultOn_And_OverlayOff()
    {
        var defaults = new[] { ("odds-sample", true), ("other", true) };
        var overrides = new[] { ("odds-sample", false) };
        var list = CriticalJobs.Evaluate(defaults, overrides);
        Assert.Contains("odds-sample", list);
    }

    [Fact]
    public void Evaluate_Empty_When_All_Critical_Enabled()
    {
        var defaults = CriticalJobs.Names.Select(n => (n, true)).ToArray();
        var overrides = Array.Empty<(string, bool)>();
        Assert.Empty(CriticalJobs.Evaluate(defaults, overrides));
    }
}

public sealed class RecommendDataCompletenessTests
{
    [Fact]
    public void Missing_Eu_Shows_In_EndNote()
    {
        var recs = new List<MatchRecommendation>
        {
            new() { HasEuDelta = false, HasTotalLine = true, HasExchange = true },
            new() { HasEuDelta = true, HasTotalLine = false, HasExchange = false }
        };
        var note = RecommendDataCompleteness.FormatEndNote(recs);
        Assert.Contains("本批 2", note);
        Assert.Contains("缺欧赔升降 1", note);
        Assert.Contains("缺大小球 1", note);
        Assert.Contains("缺必发 1", note);
    }
}

public sealed class BdSpfPickStrongTests
{
    [Fact]
    public void IsStrong_At_55_Threshold()
    {
        var below = new BdSpfPick { HandicapProbability = 54.9m };
        var at = new BdSpfPick { HandicapProbability = 55.0m };
        Assert.False(below.IsStrong);
        Assert.True(at.IsStrong);
    }
}

public sealed class BdNetRoiTests
{
    [Fact]
    public void NetRoi_Is_Gross_Times_65_Percent()
    {
        Assert.Equal(0.650m, FinalPriceMath.NetRoi(1, 1.0m));
    }
}

public sealed class BdDualProbNetFieldTests
{
    [Fact]
    public void Summary_Includes_Net_Fields_Without_Changing_Verdict()
    {
        var rows = Enumerable.Range(0, 200).Select(i => new BdDualProbAcceptanceEval.BetRow(
            i, DateTime.Today, "steady", i, "m", "h", "a", '3', '3', -1m,
            80m, 50m, true, 2.0m, 2.0m, 2.0m, 2.0m, "FinalOdds")).ToList();
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.True(s.NetRoiFinal > 0);
        Assert.True(s.NetEv > 0);
        Assert.True(s.NetRoiFinalGt1);
        Assert.True(s.NetEvGt1);
        Assert.Equal(s.PositiveExpectationVerdict,
            BdDualProbAcceptanceEval.JudgePositiveExpectation(
                s.SampleGe200, s.CoverageMeetsThreshold, s.FinalSpCoverageRatio,
                s.FinalSpCoveragePct, s.NetRoiFinalGt1, s.NetEvGt1, s.NetRoiFinal, s.NetEv).Verdict);
    }

    [Fact]
    public void NetJudgment_Gross_Above_One_But_Net_Below_Is_Not_Proven()
    {
        var rows = Enumerable.Range(1, 200).Select(i => new BdDualProbAcceptanceEval.BetRow(
            i, DateTime.Today, "steady", i, "m", "h", "a", '3', '3', -1m,
            50m, 40m, true, 1.5m, 1.5m, 1.5m, 1.5m, "FinalOdds")).ToList();
        var s = BdDualProbAcceptanceEval.Evaluate(rows);
        Assert.True(s.RoiFinalGt1);
        Assert.False(s.NetRoiFinalGt1);
        Assert.Equal(BdDualProbAcceptanceEval.PosExpNotProven, s.PositiveExpectationVerdict);
    }
}

public sealed class PersistenceSemanticsTests
{
    [Fact]
    public void Recommendation_Delete_Protects_Started_Matches()
    {
        Assert.Contains("MatchTime > SYSDATETIME()", RecommendationPersistenceSql.DeleteRecommendationsByBoardDate);
        Assert.Contains("MatchTime > SYSDATETIME()", RecommendationPersistenceSql.DeleteVetoesByBoardDate);
    }

    [Fact]
    public void BdSpfPick_Delete_And_Insert_Guard_Clauses()
    {
        Assert.Contains("MatchTime > SYSDATETIME()", BdSpfPickPersistenceSql.DeleteUnsettledByPickDate);
        Assert.Contains("NOT EXISTS", BdSpfPickPersistenceSql.InsertPickIfNotExists);
    }
}

public sealed class BdSpfPickRuleFilterTests
{
    [Fact]
    public void Deep_No_Total_Flags_Bd_Pick()
    {
        var rec = new MatchRecommendation { Handicap = -2m, TotalLine = null };
        RecommendationSelection.ApplyBdHandicap(rec, 2m, 3m, 3m, null, 2m, 3m, 3m, null);
        Assert.True(RecommendationSelection.IsBdDeepWithoutTotal(rec));
    }

    [Fact]
    public void Extreme_Hot_Ratio_Uses_Scoring_Constant()
    {
        Assert.Equal(75m, RecommendationScoring.ExtremeHotRatio);
    }
}