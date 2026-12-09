using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.SaveChain;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 持久化重试的规则和 SQL 形状。不连接数据库，不访问源站。
/// 并发领取、跨进程和真实保存留给 SQL2025Test 的 job 命令。
/// </summary>
public class MilkRetryPersistenceTests
{
    private static readonly DateTime At = new(2026, 11, 18, 16, 40, 0);

    [Fact]
    public void Only_MilkFailed_Is_Retryable()
    {
        Assert.True(MilkRetryRules.IsRetryable("milk-failed"));
        foreach (var outcome in new[]
        {
            "gate-skip", "gate-reject", "milk-skipped", "not-configured", "published", "unrefreshed", ""
        })
            Assert.False(MilkRetryRules.IsRetryable(outcome));
    }

    [Fact]
    public void Lease_Recovery_Does_Not_Become_Another_Retry()
    {
        Assert.Equal(MilkRetryRules.LeaseRecovery.AlreadySucceeded, MilkRetryRules.DecideRecovery(true, 0));
        Assert.Equal(MilkRetryRules.LeaseRecovery.ReclaimSameAttempt, MilkRetryRules.DecideRecovery(false, 0));
        Assert.Equal(MilkRetryRules.LeaseRecovery.Stop, MilkRetryRules.DecideRecovery(false, 1));
        Assert.Equal(TimeSpan.FromMinutes(30), MilkRetryRules.Lease);
        Assert.Equal(TimeSpan.FromMinutes(20), MilkSlotRetry.Wait);
    }

    [Fact]
    public void Claim_Sql_Uses_The_Caller_Clock_And_Row_Lock()
    {
        var sql = MilkRetryRepository.ClaimSelectSql + MilkRetryRepository.ClaimUpdateSql + MilkRetryRepository.LaterSuccessSql;
        Assert.Contains("UPDLOCK", sql, StringComparison.Ordinal);
        Assert.Contains("READPAST", sql, StringComparison.Ordinal);
        Assert.Contains("@now", sql, StringComparison.Ordinal);
        Assert.Contains("Status = N'success'", sql, StringComparison.Ordinal);
        Assert.Contains("StartedAt > @failedAt", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("SYSDATETIME()", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GETDATE()", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Migration_Is_Idempotent_And_Stays_In_The_Configured_Database()
    {
        Assert.Contains("18_milk_retry_task.sql", RecommendationSchema.StartupScriptNames);
        var startup = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(), "db", "18_milk_retry_task.sql")));
        var tool = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "schema", "18_milk_retry_task.sql")));
        Assert.Equal(startup, tool);
        foreach (var sql in new[] { startup, tool })
        {
            Assert.Contains("UX_FbMilkRetryTask_Slot", sql, StringComparison.Ordinal);
            Assert.Contains("IF OBJECT_ID", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("USE ", sql, StringComparison.OrdinalIgnoreCase);
            RecommendationSchema.RejectDatabaseSwitch(sql, "18_milk_retry_task.sql");
        }
        var order = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "schema", "order.txt")));
        Assert.Contains("18_milk_retry_task.sql", order, StringComparison.Ordinal);
        Assert.Contains("FbMilkRetryTask", SaveChainContract.Tables);
        Assert.Contains(("FbMilkRetryTask", "UX_FbMilkRetryTask_Slot"), SaveChainContract.Indexes);
    }

    [Fact]
    public void Production_Schedule_Does_Not_Gain_The_Checker()
    {
        var root = Path.GetFullPath(Path.Combine(FitTraceTests.SourceRoot(), "src", "AiFootBall.Api"));
        var jobs = File.ReadAllText(Path.Combine(FitTraceTests.SourceRoot(), "fixtures", "jobs.default-off.json"));
        var schedules = File.ReadAllText(Path.Combine(FitTraceTests.SourceRoot(), "fixtures", "job-schedules.default-off.json"));
        Assert.DoesNotContain("milk-retry-check", jobs, StringComparison.Ordinal);
        Assert.DoesNotContain("milk-retry-check", schedules, StringComparison.Ordinal);
        Assert.Contains("*/5 * * * *", File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "schema", "milk-retry-check.job.example.json"))));
        var service = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.Sources", "RecommendationService.cs")));
        Assert.Contains("不因 Decision.Retry 进入保存", service, StringComparison.Ordinal);
        Assert.Contains("RunDueRetryAsync", service, StringComparison.Ordinal);
        var api = File.ReadAllText(Path.Combine(root, "Program.cs"));
        Assert.Contains("MilkRetryRepository", api, StringComparison.Ordinal);
    }

    [Fact]
    public void Job_Entry_Calls_The_Real_Save_And_Covers_The_Matrix()
    {
        var text = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "SaveChainJobs.cs")));
        Assert.Contains("RecommendAllAndSaveAsync", text, StringComparison.Ordinal);
        Assert.Contains("RunDueRetryAsync", text, StringComparison.Ordinal);
        Assert.Contains("拒绝复用已有轮次或重试任务的库", text, StringComparison.Ordinal);
        Assert.Contains("BoardFromDatabaseAsync", text, StringComparison.Ordinal);
        Assert.Contains("due.Outcome != \"milk-failed\"", text, StringComparison.Ordinal);
        Assert.Contains("Status = N'skipped'", text, StringComparison.Ordinal);
        Assert.Contains("claim-publish", text, StringComparison.Ordinal);
        Assert.Contains("两个检查者没有收成恰好一次保存失败", text, StringComparison.Ordinal);
        Assert.Contains("恰好一次成功发布", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveMilkSubstitute =", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DELETE FROM dbo.FbMilkRetryTask", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ChooseSlate", text, StringComparison.Ordinal);
        foreach (var name in new[]
        {
            "before-open", "recapture-ok", "recapture-empty", "retry-due", "retry-restart",
            "claim-race", "claim-publish", "lease-recover", "confirm-interrupt", "superseded", "cross-slot", "retry-stop"
        })
            Assert.Contains(name, SaveChainJobs.Names);
    }

    [Fact]
    public async Task Database_Fault_Does_Not_Fall_Back_To_Memory()
    {
        MilkSlotRetryStore.Reset();
        var factory = new SqlConnectionFactory(
            "Server=127.0.0.1,1433;Database=Synthetic;User Id=x;Password=x;TrustServerCertificate=True");
        var service = new RecommendationService(
            new BettingCardSource(new HttpClient(new SilentHandler())),
            new BettingRepository(factory),
            new JcOddsRepository(factory),
            hooks: new RecommendSaveHooks(),
            retry: new ThrowingStore())
        {
            Clock = () => At
        };
        var save = await service.RecommendAllAndSaveAsync(default);
        var check = await service.RunDueRetryAsync(default);
        Assert.Contains(MilkRetryRules.UnavailablePrefix, save.Message, StringComparison.Ordinal);
        Assert.Contains(MilkRetryRules.UnavailablePrefix, check.Message, StringComparison.Ordinal);
        Assert.Equal(MilkSlotRetry.Decision.Run, MilkSlotRetryStore.Decide(At));
    }

    [Fact]
    public void Checker_Shares_The_Recommend_Lane_And_Is_Injected()
    {
        var root = Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(), "src"));
        var scheduler = File.ReadAllText(Path.Combine(root, "AiFootBall.Sources", "JobScheduler.cs"));
        Assert.Contains("case \"milk-retry-check\":", scheduler, StringComparison.Ordinal);
        Assert.Contains("RunDueRetryAsync", scheduler, StringComparison.Ordinal);
        Assert.Contains("lane.Release()", scheduler, StringComparison.Ordinal);
        var lane = scheduler.IndexOf("finally", StringComparison.Ordinal);
        var release = scheduler.IndexOf("lane.Release()", StringComparison.Ordinal);
        Assert.True(lane >= 0 && release > lane);
        Assert.Contains("new MilkRetryRepository", File.ReadAllText(Path.Combine(root, "AiFootBall.Api", "Program.cs")), StringComparison.Ordinal);
        Assert.Contains("new MilkRetryRepository", File.ReadAllText(Path.Combine(root, "AiFootBall.Collector", "Program.cs")), StringComparison.Ordinal);
        var service = File.ReadAllText(Path.Combine(root, "AiFootBall.Sources", "RecommendationService.cs"));
        Assert.Contains("if (due <= 0) return NearKickoffRefreshResult.Idle();", service, StringComparison.Ordinal);
        Assert.DoesNotContain("milk-retry-check", File.ReadAllText(Path.Combine(FitTraceTests.SourceRoot(), "fixtures", "jobs.default-off.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void Job_Issue_Stays_Visible_Across_The_Real_Clock()
    {
        foreach (var real in new[]
        {
            new DateTime(2026, 11, 18, 16, 0, 0),
            new DateTime(2026, 11, 18, 20, 46, 0),
            new DateTime(2026, 11, 18, 23, 50, 0),
            new DateTime(2026, 11, 19, 0, 10, 0),
            new DateTime(2026, 11, 19, 15, 0, 0)
        })
        {
            var kick = SaveChainJobs.KickVisibleAt(real);
            Assert.True(kick > real.AddHours(3).AddMinutes(-1));
            foreach (var (hour, minute) in new[] { (8, 40), (9, 20), (16, 40), (17, 0) })
            {
                var business = SaveChainJobs.BusinessAt(real, hour, minute);
                var issue = SaveChainJobs.IssueFor(business, real);
                Assert.Equal(business.Date, issue.Sales.Date);
                Assert.Equal(kick, issue.Kick);
                Assert.True(issue.Kick > real);
                Assert.True(RecommendationSelection.JcSaleHours.Sellable(issue.MatchNo, issue.Kick, business));
            }
            var cross = SaveChainJobs.BusinessAt(real, 20, 40);
            Assert.Equal(kick.Date, cross.Date);
            Assert.True(cross > kick);
        }
    }

    [Fact]
    public void Injected_Clock_Is_The_Business_Clock_On_The_Save_Path()
    {
        var service = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.Sources", "RecommendationService.cs")));
        Assert.Contains("Clock is null ? RecommendationSelection.JcSaleHours.Now() : Now()", service, StringComparison.Ordinal);
        Assert.DoesNotContain("LastRetryFault", File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "db", "18_milk_retry_task.sql"))), StringComparison.Ordinal);
    }

    [Fact]
    public void Acceptance_Script_Keeps_The_Boundaries()
    {
        var text = File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "FitTraceAccept.ps1")));
        Assert.Contains(@"C:\Users\Administrator\FitTraceTest", text, StringComparison.Ordinal);
        Assert.Contains("不得把证据写到 C:\\SQL2025Test", text, StringComparison.Ordinal);
        Assert.Contains("FitTrace_", text, StringComparison.Ordinal);
        Assert.Contains("retry-resume", text, StringComparison.Ordinal);
        Assert.Contains("AiFootBall", text, StringComparison.Ordinal);
        Assert.Contains("Jobs.Enabled", text, StringComparison.Ordinal);
        Assert.Contains("5099", text, StringComparison.Ordinal);
        Assert.Contains("FITTRACE_SQL_PASSWORD", text, StringComparison.Ordinal);
        Assert.Contains("'-C'", text, StringComparison.Ordinal);
        Assert.Contains("rd.SalesDate = @d", text, StringComparison.Ordinal);
        Assert.Contains("Integrated Security=True", text, StringComparison.Ordinal);
        Assert.Contains("claim-publish", File.ReadAllText(Path.GetFullPath(Path.Combine(
            FitTraceTests.SourceRoot(),
            "src", "AiFootBall.SaveChain", "Program.cs"))), StringComparison.Ordinal);
        Assert.Contains("@@SERVERNAME", text, StringComparison.Ordinal);
        Assert.Contains("未建库", text, StringComparison.Ordinal);
        Assert.Contains("claim-publish", text, StringComparison.Ordinal);
        Assert.Contains("FirstFailedRunId", text, StringComparison.Ordinal);
        Assert.Contains("Password=REDACTED", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Start-Process -FilePath 'dotnet' -ArgumentList", text, StringComparison.Ordinal);
        Assert.Contains("拒绝从生产目录运行", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DELETE FROM dbo.FbMilkRetryTask", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP DATABASE", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"Password=(?!YOUR_PASSWORD|REDACTED)", text);
    }

    private sealed class ThrowingStore : IMilkRetryStore
    {
        public Task<MilkRetryTask?> GetAsync(DateTime salesDate, DateTime slot, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");

        public Task RecordFailureAsync(MilkRetryFailure failure, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");

        public Task CloseFinishedAsync(DateTime now, DateTime slot, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");

        public Task<MilkRetryTask?> ClaimAsync(DateTime now, DateTime salesDate, DateTime slot, string owner, DateTime leaseUntil, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");

        public Task<MilkRetryTask?> RecoverExpiredLeaseAsync(DateTime now, DateTime salesDate, DateTime slot, string owner, DateTime leaseUntil, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");

        public Task<bool> TouchLeaseAsync(DateTime salesDate, DateTime slot, string owner, DateTime now, DateTime leaseUntil, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");

        public Task ConfirmAsync(long taskId, string owner, DateTime now, bool published, string? runId, string note, CancellationToken ct)
            => throw new InvalidOperationException("retry-db-down");
    }

    private sealed class SilentHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("不得访问源站");
    }
}
