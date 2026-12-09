using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>发榜可靠性：隔离、空榜、告警、快照、T-60 窗口。不连库。</summary>
public class PublishReliabilityTests
{
    [Fact]
    public void MarketPct_Sum_Does_Not_Block_Or_Quarantine()
    {
        var issues = new[]
        {
            new MilkLedgerIssue
            {
                Table = "snapshot", Kind = "prob-not-normalized",
                Key = "1503020|BF|MarketPct|sum=103.506",
                Expected = 100, Actual = 104
            }
        };
        var part = MilkLedgerIsolation.Partition(issues);
        Assert.False(part.RunFatal);
        Assert.Empty(part.QuarantineMatchIds);
        Assert.Empty(part.Blocking);
    }

    [Fact]
    public void One_Match_Pure_Sum_Quarantines_Only_That_Match()
    {
        var issues = new[]
        {
            new MilkLedgerIssue
            {
                Table = "snapshot", Kind = "prob-not-normalized",
                Key = "1|BF|ModelPctPure|sum=80",
                Expected = 100, Actual = 80
            }
        };
        var part = MilkLedgerIsolation.Partition(issues);
        Assert.False(part.RunFatal);
        Assert.Equal(new long[] { 1 }, part.QuarantineMatchIds);
        var picks = new List<MilkPick>
        {
            new() { MatchId = 1, OptionCode = "1:0", OptionName = "1:0", Odds = 5.7m },
            new() { MatchId = 2, OptionCode = "0:0", OptionName = "0:0", Odds = 8m }
        };
        Assert.Equal(1, MilkLedgerIsolation.RemovePicks(picks, part.QuarantineMatchIds));
        Assert.Single(picks);
        Assert.Equal(2, picks[0].MatchId);
    }

    [Fact]
    public void Unit_Mismatch_Quarantines_That_Match()
    {
        var part = MilkLedgerIsolation.Partition(new[]
        {
            new MilkLedgerIssue
            {
                Table = "snapshot", Kind = "unit-mismatch",
                Key = "9|BF|pure=1|market=100",
                Expected = 1, Actual = 0
            }
        });
        Assert.Equal(new long[] { 9 }, part.QuarantineMatchIds);
        Assert.False(part.RunFatal);
    }

    [Fact]
    public void Source_Unavailable_Is_Run_Fatal()
    {
        var part = MilkLedgerIsolation.Partition(new[]
        {
            new MilkLedgerIssue
            {
                Table = "source", Kind = "source-unavailable",
                Key = "SqlException: timeout", Expected = 1, Actual = 0
            }
        });
        Assert.True(part.RunFatal);
        Assert.Empty(part.QuarantineMatchIds);
    }

    [Fact]
    public void All_Quarantined_Is_Not_An_Empty_Success()
    {
        Assert.True(MilkLedgerIsolation.NoPublishableLeft(picksBefore: 2, picksAfter: 0, quarantinedMatches: 1));
        Assert.False(MilkLedgerIsolation.NoPublishableLeft(picksBefore: 2, picksAfter: 1, quarantinedMatches: 1));
        Assert.False(MilkLedgerIsolation.NoPublishableLeft(picksBefore: 0, picksAfter: 0, quarantinedMatches: 0));
    }

    [Fact]
    public void No_Success_Run_Does_Not_Show_Failed_Rows()
    {
        Assert.False(MilkOfficialRows.OnBoard("20261117T114017-209f57", latestSuccessRunId: null));
        Assert.False(MilkOfficialRows.OnBoard("20261117T164001-a67bb5", latestSuccessRunId: null));
        Assert.False(MilkOfficialRows.OnBoard(null, latestSuccessRunId: null));
        Assert.True(MilkOfficialRows.IsLegacyNonOfficial(null));
        Assert.False(MilkOfficialRows.IsOfficialTicket(null, null));
    }

    [Fact]
    public void Board_Keeps_Only_The_Success_Run()
    {
        var success = "20261117T204019-35458e";
        Assert.False(MilkOfficialRows.OnBoard("20261117T114017-209f57", success));
        Assert.False(MilkOfficialRows.OnBoard(null, success));
        Assert.True(MilkOfficialRows.OnBoard(success, success));
        Assert.False(MilkOfficialRows.IsOfficialTicket("20261117T114017-209f57", "failed"));
        Assert.True(MilkOfficialRows.IsOfficialTicket(success, "success"));
        Assert.False(MilkOfficialRows.IsOfficialTicket(null, "success"));
    }

    [Fact]
    public void Board_Sql_Does_Not_Read_The_Whole_Day_When_Run_Is_Null()
    {
        Assert.DoesNotContain("RunId IS NULL", MilkOfficialReadSql.BoardDayWhere);
        Assert.DoesNotContain("RunId IS NULL", MilkOfficialReadSql.LatestSuccessOnly);
        Assert.DoesNotContain("RunId IS NULL", MilkOfficialReadSql.SuccessOnly);
        Assert.Contains("@run IS NOT NULL", MilkOfficialReadSql.BoardDayWhere);
        Assert.Contains("Status = 'success'", MilkOfficialReadSql.LatestSuccessOnly);
        Assert.Contains("Status = 'success'", MilkOfficialReadSql.SuccessOnly);
    }

    [Fact]
    public void End_Note_Has_Counts_And_Does_Not_Call_Funnel_A_Milk_Count()
    {
        var failed = MilkJobEndNote.Format(
            false, "20261117T114017-209f57", written: 9, voided: 0, skipped: 0, unused: 9,
            reason: "落库核对失败", funnel: "jc 0", spfSample: 0);
        Assert.StartsWith("本轮未刷新", failed);
        Assert.Contains("RunId=20261117T114017-209f57", failed);
        Assert.Contains("写入 9", failed);
        Assert.Contains("撤销 0", failed);
        Assert.Contains("跳过 0", failed);
        Assert.Contains("未采用 9", failed);
        Assert.Contains("不影响大奶", failed);
        Assert.Contains("漏斗 jc 0", failed);

        var skipped = MilkJobEndNote.Format(
            false, null, 0, 0, 0, 0, "本轮未刷新：开售前无竞彩批次", "无盘口", 0);
        Assert.Contains("无 RunId", skipped);
        Assert.Contains("本轮未刷新", skipped);
    }

    [Fact]
    public void Banner_Warns_On_Skip_And_On_Failure()
    {
        var day = new DateTime(2026, 11, 17);
        var pub = new DateTime(2026, 11, 16, 20, 40, 0);
        var skip = MilkBoardBanner.Text(day, pub, false, true, "本轮未刷新：开售前无竞彩批次", null, "skipped");
        Assert.StartsWith("本轮未刷新", skip);
        Assert.DoesNotContain("非失败", skip);
        Assert.Contains("当前榜面实际发布时间", skip);

        var fail = MilkBoardBanner.Text(day, null, true, false, "落库核对失败", null, "failed");
        Assert.StartsWith("本轮未刷新", fail);
        Assert.Contains("尚无成功发布", fail);
    }

    [Fact]
    public void Before_Open_Does_Not_Fetch_After_Open_Fetches_Once()
    {
        var yesterday = new DateTime(2026, 11, 16, 20, 30, 19);
        var morning = new DateTime(2026, 11, 17, 8, 40, 0);
        var after = new DateTime(2026, 11, 17, 9, 20, 0);
        var todayCap = new DateTime(2026, 11, 17, 9, 20, 5);
        Assert.False(MilkJcRecapture.ShouldFetch(morning, yesterday));
        Assert.True(MilkJcRecapture.ShouldFetch(after, yesterday));
        Assert.False(MilkJcRecapture.ShouldFetch(after, todayCap));
        Assert.False(MilkJcRecapture.ShouldWrite(0));
        Assert.True(MilkJcRecapture.ShouldWrite(3));
    }

    [Fact]
    public void Retry_Once_After_20_Minutes_Then_Stop()
    {
        var t0 = new DateTime(2026, 11, 17, 16, 40, 0);
        var state = new MilkSlotRetry.State(0, 0, false, null);
        Assert.Equal(MilkSlotRetry.Decision.Run, MilkSlotRetry.Decide(t0, state));
        state = new MilkSlotRetry.State(1, 0, false, t0);
        Assert.Equal(MilkSlotRetry.Decision.Wait, MilkSlotRetry.Decide(t0.AddMinutes(10), state));
        Assert.Equal(MilkSlotRetry.Decision.Retry, MilkSlotRetry.Decide(t0.AddMinutes(20), state));
        state = state with { RetriesUsed = 1, RetryFailed = true };
        Assert.Equal(MilkSlotRetry.Decision.StopUnrefreshed, MilkSlotRetry.Decide(t0.AddMinutes(30), state));
        Assert.Contains("本轮未刷新", MilkSlotRetry.Message(MilkSlotRetry.Decision.StopUnrefreshed));
        // 同槽自动重试依赖同进程的下一次保存或 T-60。进程重启会丢失状态。
        // 原 cron（40 8,11,16,20）单独不能保证重试。本测试不把线程空等 20 分钟。
    }

    [Fact]
    public void Snapshot_Published_Has_Picks_And_Failure_Does_Not()
    {
        var root = Path.Combine(Path.GetTempPath(), "aifb-milk-official-" + Guid.NewGuid().ToString("N"));
        var day = new DateTime(2026, 11, 17);
        var pub = MilkOfficialSnapshot.WritePublished(root, day, "run-ok", new[]
        {
            new MilkPick
            {
                MatchNo = "周二002", MatchId = 1503020, HomeTeam = "中国", AwayTeam = "巴林",
                PlayType = "JQ", OptionCode = "1", OptionName = "1球", Odds = 4.15m
            }
        });
        var official = File.ReadAllText(Path.Combine(pub, "official.json"));
        Assert.Contains("\"status\": \"published\"", official);
        Assert.Contains("run-ok", official);
        Assert.Contains("2026-11-17", official);
        Assert.Contains("1球", official);
        Assert.Contains("4.15", official);

        var fail = MilkOfficialSnapshot.WriteUnrefreshed(root, day, "run-fail", "核对失败", 9, 0, 0, 9);
        var manifest = File.ReadAllText(Path.Combine(fail, "manifest.json"));
        Assert.Contains("未刷新", manifest);
        Assert.Contains("run-fail", manifest);
        Assert.DoesNotContain("optionCode", manifest);
        Assert.False(File.Exists(Path.Combine(fail, "official.json")));
    }

    [Fact]
    public void T60_Window_Sees_1650_For_1800_And_Not_1740()
    {
        var kick = new DateTime(2026, 11, 17, 18, 0, 0);
        Assert.True(NearKickoffWindow.InWindow(new DateTime(2026, 11, 17, 16, 50, 0), kick));
        Assert.False(NearKickoffWindow.InWindow(new DateTime(2026, 11, 17, 17, 40, 0), kick));
        Assert.True(NearKickoffWindow.Counts(
            new DateTime(2026, 11, 17, 16, 50, 0), kick, lastSuccessPublishedAt: null, stillOnSale: true));
        Assert.False(NearKickoffWindow.ShouldEnterSave(MilkSlotRetry.Decision.Run, stale: 0));
        Assert.True(NearKickoffWindow.ShouldEnterSave(MilkSlotRetry.Decision.Retry, stale: 0));
        Assert.False(NearKickoffWindow.ShouldEnterSave(MilkSlotRetry.Decision.Wait, stale: 3));
        Assert.DoesNotContain("dbo.Recommendation", BettingRepository.NearKickoffStaleSql);
        Assert.Contains("dbo.BettingCard", BettingRepository.NearKickoffStaleSql);
        Assert.Contains("Status = 'success'", BettingRepository.NearKickoffStaleSql);
    }
}
