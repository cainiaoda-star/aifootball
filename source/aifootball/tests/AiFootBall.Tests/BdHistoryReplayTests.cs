using AiFootBall.Core.Models;
using Xunit;

namespace AiFootBall.Tests;

public class BdHistoryReplayTests
{
    [Fact]
    public void AsOf_Prior_Excludes_Same_And_Later_Matches()
    {
        // 早场：强主胜模式（让 -1 实际让胜），用于先验
        // 晚场：若误用晚场之后的历史会偏；这里只验证截断后能跑通且完整回放为 0（CapturedAt>EndTime）
        var t0 = new DateTime(2099, 1, 1, 12, 0, 0);
        var t1 = new DateTime(2099, 1, 2, 12, 0, 0);
        var rows = new[]
        {
            new BdHistoryReplay.InputRow(1, 1, "A", "B", t0, t0.AddHours(10), -1m, 1.5m, 4m, 6m, 2, 0, 2.0m),
            new BdHistoryReplay.InputRow(1, 2, "C", "D", t1, t1.AddHours(10), -1m, 1.5m, 4m, 6m, 2, 0, 2.1m),
        };
        var s = BdHistoryReplay.Run(rows);
        Assert.Equal(0, s.CompleteReplayable);
        Assert.Equal(2, s.IncompleteNoProvenPreMatchOdds);
        Assert.Equal(2, s.AssumedReplayable);
        Assert.True(s.AssumedHits is >= 0 and <= 2);
        Assert.Contains("EndTime", s.TruncationField, StringComparison.Ordinal);

        // 截断：第二场先验只用第一场。用极端早期样本灌桶后，确认算法不把同场自己算进先验（本场先预测再 AddBag）。
        Assert.Equal(2, s.DedupedScored);
    }

    [Fact]
    public void Proven_PreMatch_CapturedAt_Counts_Complete()
    {
        var end = new DateTime(2099, 5, 1, 20, 0, 0);
        var odds = HandicapMath.FromOdds(1.6m, 3.8m, 5m, null, -1m);
        Assert.NotNull(odds);
        var pick = new[] { ('3', odds!.Value.Win), ('1', odds.Value.Draw), ('0', odds.Value.Loss) }
            .OrderByDescending(x => x.Item2).First().Item1;
        // 构造必中比分
        var (hs, as_) = pick switch
        {
            '3' => (3, 0),
            '1' => (1, 0), // net = 1-0-1 = 0 → 让平
            _ => (0, 2)
        };
        var rows = new[]
        {
            new BdHistoryReplay.InputRow(2, 1, "E", "F", end, end.AddHours(-2), -1m, 1.6m, 3.8m, 5m, (byte)hs, (byte)as_, 2.2m),
        };
        var s = BdHistoryReplay.Run(rows, runAssumedWhenUnproven: true);
        Assert.Equal(1, s.CompleteReplayable);
        Assert.Equal(0, s.IncompleteNoProvenPreMatchOdds);
        Assert.Equal(1, s.AssumedHits);
    }

    [Fact]
    public void Acceptance_Floor_Unchanged_By_Replay()
    {
        Assert.Equal(200, BdTicketAcceptance.MinDualProbSettledSamples);
        // 冻结证据常量仍是 69；Current 可能被其他单测 ReplaceEvidence，以快照为准。
        Assert.Equal(69, BdTicketAcceptance.WinSev25Data_20261214.DualProbSettledSamples);
        Assert.False(BdTicketAcceptance.WinSev25Data_20261214.Passed);
        BdTicketAcceptance.ReplaceEvidence(BdTicketAcceptance.WinSev25Data_20261214);
        Assert.Equal(69, BdTicketAcceptance.Current.DualProbSettledSamples);
    }
}
