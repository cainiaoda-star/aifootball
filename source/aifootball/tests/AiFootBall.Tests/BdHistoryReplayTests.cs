using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public class BdHistoryReplayTests
{
    [Fact]
    public void AsOf_Prior_Excludes_Later_EndTime()
    {
        var t0 = new DateTime(2099, 1, 1, 12, 0, 0);
        var t1 = new DateTime(2099, 1, 2, 12, 0, 0);
        var rows = new[]
        {
            new BdHistoryReplay.InputRow(1, 1, "A", "B", t0, t0.AddHours(10), -1m, 1.5m, 4m, 6m, 2, 0, 2.0m),
            new BdHistoryReplay.InputRow(1, 2, "C", "D", t1, t1.AddHours(10), -1m, 1.5m, 4m, 6m, 2, 0, 2.1m),
        };
        var s = BdHistoryReplay.Run(rows);
        Assert.Equal(0, s.CompleteReplayable);
        Assert.Equal(2, s.AssumedReplayable);
        Assert.Contains("严格早于", s.TruncationField, StringComparison.Ordinal);
        Assert.Contains("入库", s.CapturedAtMeaning, StringComparison.Ordinal);
    }

    /// <summary>
    /// 同一 EndTime：改变其中一场赛果，不得改变另一场的推荐或三项概率。
    /// 用 priorMinSamples=1、weight=1 放大先验，使旧 bug（组内先 AddBag）必然改概率。
    /// </summary>
    [Fact]
    public void Same_EndTime_Sibling_Result_Does_Not_Change_Other_Pick_Or_Probs()
    {
        var end = new DateTime(2099, 6, 1, 20, 0, 0);
        // 目标场：欧赔接近均势，先验权重大时会明显带动三项
        var targetOdds = (2.8m, 3.2m, 2.6m);
        var siblingWin = new BdHistoryReplay.InputRow(
            10, 1, "同刻主A", "同刻客A", end, end.AddHours(5), -1m, 1.8m, 3.5m, 4.5m, 3, 0, 2.0m);
        var siblingLoss = siblingWin with { HomeScore = 0, AwayScore = 2, ResultSp = 3.5m };
        var target = new BdHistoryReplay.InputRow(
            10, 2, "同刻主B", "同刻客B", end, end.AddHours(5), -1m,
            targetOdds.Item1, targetOdds.Item2, targetOdds.Item3, 1, 0, 2.2m);

        var (_, picksWin) = BdHistoryReplay.RunWithPicks(
            new[] { siblingWin, target }, priorWeight: 1m, priorMinSamples: 1);
        var (_, picksLoss) = BdHistoryReplay.RunWithPicks(
            new[] { siblingLoss, target }, priorWeight: 1m, priorMinSamples: 1);

        var a = picksWin.Single(p => p.MatchNo == 2);
        var b = picksLoss.Single(p => p.MatchNo == 2);
        Assert.Equal(a.Pick, b.Pick);
        Assert.Equal(a.Win, b.Win);
        Assert.Equal(a.Draw, b.Draw);
        Assert.Equal(a.Loss, b.Loss);
        Assert.False(a.UsedPrior); // 同刻组内无更早 EndTime，先验桶应为空
        Assert.False(b.UsedPrior);
    }

    [Fact]
    public void Earlier_EndTime_Result_Can_Enter_Later_Prior()
    {
        var t0 = new DateTime(2099, 7, 1, 12, 0, 0);
        var t1 = new DateTime(2099, 7, 2, 12, 0, 0);
        var early = new BdHistoryReplay.InputRow(
            11, 1, "早主", "早客", t0, t0.AddHours(3), -1m, 1.7m, 3.6m, 5m, 3, 0, 2.1m);
        var late = new BdHistoryReplay.InputRow(
            11, 2, "晚主", "晚客", t1, t1.AddHours(3), -1m, 2.8m, 3.2m, 2.6m, 1, 0, 2.0m);

        var (_, picks) = BdHistoryReplay.RunWithPicks(
            new[] { early, late }, priorWeight: 1m, priorMinSamples: 1);
        var latePick = picks.Single(p => p.MatchNo == 2);
        Assert.True(latePick.UsedPrior);
    }

    [Fact]
    public void CapturedAt_Is_WriteTime_Not_Odds_Observation_Complete_Still_Zero()
    {
        // 即使 CapturedAt 早于 EndTime，也不能据此宣称完整回放（入库时间≠赔率观察时间）
        var end = new DateTime(2099, 5, 1, 20, 0, 0);
        var rows = new[]
        {
            new BdHistoryReplay.InputRow(2, 1, "E", "F", end, end.AddHours(-2), -1m, 1.6m, 3.8m, 5m, 2, 0, 2.2m),
        };
        var s = BdHistoryReplay.Run(rows);
        Assert.Equal(0, s.CompleteReplayable);
        Assert.Equal(1, s.AssumedReplayable);
        Assert.Contains("入库", s.CapturedAtMeaning, StringComparison.Ordinal);
        Assert.DoesNotContain("证明 Avg* 不是赛前", s.Notes, StringComparison.Ordinal);
    }

    [Fact]
    public void Acceptance_Floor_Unchanged_By_Replay()
    {
        Assert.Equal(200, BdTicketAcceptance.MinDualProbSettledSamples);
        Assert.Equal(69, BdTicketAcceptance.WinSev25Data_20261214.DualProbSettledSamples);
        Assert.False(BdTicketAcceptance.WinSev25Data_20261214.Passed);
        BdTicketAcceptance.ReplaceEvidence(BdTicketAcceptance.WinSev25Data_20261214);
        Assert.Equal(69, BdTicketAcceptance.Current.DualProbSettledSamples);
    }
}
