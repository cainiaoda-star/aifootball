using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.SaveChain;

/// <summary>
/// 作业链验收。调用真实 RecommendAllAndSaveAsync，保存仍是 SaveMilkAsync。
/// 只替换采集、竞彩名单和时钟。不设置保存替身，不启动 API。
/// </summary>
public static class SaveChainJobs
{
    /// <summary>
    /// 作业场景的期号。开球取数据库时间至少 3 小时之后的当天或次日 20:00，
    /// 业务时钟只用这一天的钟点。这样 20 点后、午夜和次日重跑时，
    /// MatchTime 仍晚于仓储用的 SYSDATETIME()。
    /// </summary>
    public readonly record struct JobIssue(string Prefix, DateTime Kick, DateTime Sales, string MatchNo);

    public static DateTime KickVisibleAt(DateTime realNow)
    {
        var earliest = realNow.AddHours(3);
        var kick = earliest.Date.AddHours(20);
        if (kick < earliest)
            kick = earliest.Date.AddDays(1).AddHours(20);
        return kick;
    }

    public static DateTime BusinessAt(DateTime realNow, int hour, int minute)
        => KickVisibleAt(realNow).Date.AddHours(hour).AddMinutes(minute);

    public static JobIssue IssueFor(DateTime business, DateTime realNow)
    {
        var kick = KickVisibleAt(realNow);
        if (business.Date != kick.Date)
            throw new InvalidOperationException("业务日必须和仍能被仓储看见的开球日是同一天。");
        var prefix = business.DayOfWeek switch
        {
            DayOfWeek.Monday => "周一",
            DayOfWeek.Tuesday => "周二",
            DayOfWeek.Wednesday => "周三",
            DayOfWeek.Thursday => "周四",
            DayOfWeek.Friday => "周五",
            DayOfWeek.Saturday => "周六",
            _ => "周日",
        };
        var sales = SteadyPickRules.SalesDate(prefix + "001", kick, business.Date);
        if (sales.Date != business.Date)
            throw new InvalidOperationException("受注日和业务日不一致。");
        return new JobIssue(prefix, kick, sales, prefix + "001");
    }

    private static SaveChainRunner.Slate SlateFor(DateTime business, DateTime realNow)
    {
        var issue = IssueFor(business, realNow);
        return new SaveChainRunner.Slate(issue.Prefix, issue.Kick, issue.Sales);
    }

    private static async Task<(ClockBox Clock, DateTime Real)> BusinessClockAsync(
        SqlConnection conn, int hour, int minute)
    {
        var real = await conn.ExecuteScalarAsync<DateTime>("SELECT SYSDATETIME()");
        var business = BusinessAt(real, hour, minute);
        var issue = IssueFor(business, real);
        Console.WriteLine(
            $"STEP sales={issue.Sales:yyyy-MM-dd} kick={issue.Kick:yyyy-MM-dd HH:mm} real={real:yyyy-MM-dd HH:mm:ss} business={business:yyyy-MM-dd HH:mm}");
        return (new ClockBox(business), real);
    }

    public static readonly string[] Names =
    {
        "before-open", "recapture-ok", "recapture-empty",
        "retry-due", "retry-stop", "retry-restart", "retry-seed", "retry-resume",
        "claim-race", "claim-publish", "lease-recover", "confirm-interrupt", "superseded", "cross-slot"
    };

    public static async Task<int> RunAsync(
        string connection, string database, string server, string scenario, string snapshot)
    {
        var code = await SaveChainRunner.GuardAsync(connection, database, server);
        if (code != 0) return code;
        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        var live = await conn.QuerySingleAsync<(string Server, string Database)>(SaveChainRunner.LiveIdentitySql);
        if (!string.Equals(live.Server, server, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(live.Database, database, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("作业链库身份与参数不一致。");
            return 2;
        }
        await SaveChainRunner.EnsureHistoryAsync(conn);
        var reuse = await RefuseReuseAsync(conn, scenario);
        if (reuse != 0) return reuse;
        Console.WriteLine("STEP job " + scenario + " database=" + live.Database);
        return scenario switch
        {
            "before-open" => await BeforeOpen(conn, connection, snapshot),
            "recapture-ok" => await Recapture(conn, connection, snapshot, write: true),
            "recapture-empty" => await Recapture(conn, connection, snapshot, write: false),
            "retry-due" or "retry-stop" => await RetryDue(conn, connection, snapshot),
            "retry-restart" => await RetryRestart(conn, connection, snapshot),
            "retry-seed" => await RetrySeed(conn, connection, snapshot),
            "retry-resume" => await RetryResume(conn, connection, snapshot),
            "claim-race" => await ClaimRace(conn, connection, snapshot),
            "claim-publish" => await ClaimPublish(conn, connection, snapshot),
            "lease-recover" => await LeaseRecover(conn, connection, snapshot),
            "confirm-interrupt" => await ConfirmInterrupt(conn, connection, snapshot),
            "superseded" => await Superseded(conn, connection, snapshot),
            "cross-slot" => await CrossSlot(conn, connection, snapshot),
            _ => 2
        };
    }

    private static async Task<int> BeforeOpen(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 8, 40);
        var slate = SlateFor(clock.Value, real);
        await SaveChainRunner.AlignSourceAsync(conn, slate, SaveChainPhases.A, clock.Value.Date.AddDays(-1).AddHours(20).AddMinutes(40));
        var cap = await CapAsync(conn);
        var runs = await RunsAsync(conn);
        var (service, world) = Open(connection, snapshot, clock, cap);
        var save = await service.RecommendAllAndSaveAsync(default);
        var skipped = await conn.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM dbo.FbMilkRun
            WHERE Status = N'skipped' AND PublishedAt IS NULL
              AND FailReason LIKE N'%本轮未刷新：开售前无竞彩批次%'
            """);
        var success = await CountStatusAsync(conn, "success");
        var picks = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkPick");
        Console.WriteLine($"STEP result outcome={save.Outcome} message={save.Message}");
        Console.WriteLine($"STEP clock={clock.Value:yyyy-MM-dd HH:mm:ss} fetches={world.Fetches} cap={cap:yyyy-MM-dd HH:mm:ss}");
        Console.WriteLine($"STEP audit runs={await RunsAsync(conn)} skipped={skipped} success={success} picks={picks} tasks={await TaskCount(conn)}");
        if (world.Fetches != 0 || save.Published || save.Outcome != "gate-skip"
            || await TaskCount(conn) != 0 || success != 0 || picks != 0
            || skipped != 1 || await RunsAsync(conn) != runs + 1)
        {
            Console.Error.WriteLine("开售前核对失败：应只有一条 skipped 审计轮，不能有采集、success、官方票或重试任务。");
            return 4;
        }
        if (!save.Message.Contains("本轮未刷新：开售前无竞彩批次", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("开售前告警不是「本轮未刷新：开售前无竞彩批次」。");
            return 4;
        }
        Console.WriteLine("STEP before-open ok");
        return 0;
    }

    private static async Task<int> Recapture(SqlConnection conn, string connection, string snapshot, bool write)
    {
        var (clock, real) = await BusinessClockAsync(conn, 9, 20);
        var slate = SlateFor(clock.Value, real);
        await SaveChainRunner.AlignSourceAsync(conn, slate, SaveChainPhases.A, clock.Value.Date.AddDays(-1).AddHours(20).AddMinutes(40));
        var yesterday = await CapAsync(conn);
        var runs = await RunsAsync(conn);
        var (service, world) = Open(connection, snapshot, clock, yesterday);
        service.JcBoardSource = _ => Task.FromResult(Board(slate));
        world.NextFetch = write
            ? BoardFetchResult.Ok(new[] { Card(slate) }, "jc=1")
            : BoardFetchResult.Ok(Array.Empty<BettingCardRecord>(), "jc=0");
        var visible = 0;
        world.OnUpsert = async ct =>
        {
            await SaveChainRunner.AlignSourceAsync(conn, slate, SaveChainPhases.A, clock.Value);
            visible = await RequireVisibleAsync(connection, slate);
            var cap = await CapAsync(conn);
            world.Cap = cap;
            world.Complete = true;
            world.Rec = Daily(cap ?? clock.Value, 1);
            Console.WriteLine("STEP recapture wrote cap=" + cap?.ToString("yyyy-MM-dd HH:mm:ss"));
        };
        var save = await service.RecommendAllAndSaveAsync(default);
        Console.WriteLine($"STEP result outcome={save.Outcome} run={save.RunId} message={save.Message}");
        Console.WriteLine($"STEP clock={clock.Value:yyyy-MM-dd HH:mm:ss} fetches={world.Fetches} cap={world.Cap:yyyy-MM-dd HH:mm:ss}");
        await PrintTasks(conn);
        if (write && visible != 0) return visible;
        if (world.Fetches != 1)
        {
            Console.Error.WriteLine("补采次数不是 1。");
            return 4;
        }
        if (!write)
        {
            if (save.Published || await TaskCount(conn) != 0 || world.Cap?.Date == clock.Value.Date)
            {
                Console.Error.WriteLine("0 场补采仍发布、登记重试，或把旧批次当成当天。");
                return 4;
            }
            if (!save.Message.Contains("本轮未刷新：开售后仍无当日竞彩批次", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("0 场补采告警不准确。");
                return 4;
            }
            Console.WriteLine("STEP recapture-empty ok");
            return 0;
        }
        if (!save.Published || string.IsNullOrWhiteSpace(save.RunId))
        {
            Console.Error.WriteLine("开售后补采没有由真实作业保存成功。");
            return 4;
        }
        if (await RunsAsync(conn) <= runs)
        {
            Console.Error.WriteLine("补采成功没有新的轮次行。");
            return 4;
        }
        Console.WriteLine("STEP recapture-ok ok run=" + save.RunId);
        return 0;
    }

    private static async Task<int> RetryDue(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        var row = await OneTask(conn);
        if (row is null || row.Status != MilkRetryRules.Pending || row.AttemptCount != 0)
        {
            Console.Error.WriteLine("首次失败没有留下 pending 任务。");
            return 4;
        }
        if (row.NotBefore != row.FailedAt.AddMinutes(20))
        {
            Console.Error.WriteLine("下次允许时间不是失败时间加 20 分钟。");
            return 4;
        }
        var runs = await RunsAsync(conn);
        clock.Value = row.FailedAt.AddMinutes(10);
        var early = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP early clock={clock.Value:yyyy-MM-dd HH:mm:ss} message={early.Message}");
        await PrintTasks(conn);
        if (early.Published || await RunsAsync(conn) != runs || (await OneTask(conn))?.Status != MilkRetryRules.Pending)
        {
            Console.Error.WriteLine("未满 20 分钟就执行了重试。");
            return 4;
        }
        clock.Value = row.NotBefore;
        var due = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP due clock={clock.Value:yyyy-MM-dd HH:mm:ss} outcome={due.Outcome} fault={due.Message}");
        await PrintTasks(conn);
        var after = await OneTask(conn);
        if (due.Outcome != "milk-failed"
            || (due.Message ?? "").Contains("batch-mismatch", StringComparison.Ordinal)
            || await RunsAsync(conn) != runs + 1
            || after?.Status != MilkRetryRules.Stopped
            || after.AttemptCount != 1)
        {
            Console.Error.WriteLine("到期检查必须再次保存失败并停止，不能停在批次闸。");
            return 4;
        }
        clock.Value = row.NotBefore.AddMinutes(5);
        var third = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine("STEP third message=" + third.Message);
        if (await RunsAsync(conn) != runs + 1 || (await OneTask(conn))?.Status != MilkRetryRules.Stopped)
        {
            Console.Error.WriteLine("重试失败后又产生了一次执行。");
            return 4;
        }
        Console.WriteLine("STEP retry-due ok");
        return 0;
    }

    private static async Task<int> RetrySeed(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var code = await FailOnce(conn, connection, snapshot, clock, real);
        if (code != 0) return code;
        await Disarm(conn);
        var row = await OneTask(conn);
        Console.WriteLine($"STEP seed task={row?.TaskId} notBefore={row?.NotBefore:yyyy-MM-dd HH:mm:ss} status={row?.Status}");
        return row?.Status == MilkRetryRules.Pending ? 0 : 4;
    }

    private static async Task<int> RetryResume(SqlConnection conn, string connection, string snapshot)
    {
        var row = await OneTask(conn);
        if (row is null)
        {
            Console.Error.WriteLine("没有可恢复的重试任务。");
            return 4;
        }
        await Disarm(conn);
        var clock = new ClockBox(row.NotBefore);
        var runs = await RunsAsync(conn);
        var save = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP resume clock={clock.Value:yyyy-MM-dd HH:mm:ss} outcome={save.Outcome} run={save.RunId} message={save.Message}");
        await PrintTasks(conn);
        if (await RunsAsync(conn) <= runs)
        {
            Console.Error.WriteLine("新进程没有执行到期重试。");
            return 4;
        }
        return save.Published ? 0 : 4;
    }

    private static async Task<int> RetryRestart(SqlConnection conn, string connection, string snapshot)
    {
        var seeded = await RetrySeed(conn, connection, snapshot);
        if (seeded != 0) return seeded;
        Console.WriteLine("STEP restart new-service");
        return await RetryResume(conn, connection, snapshot);
    }

    private static async Task<int> ClaimRace(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        var row = await OneTask(conn);
        clock.Value = row!.NotBefore;
        var runs = await RunsAsync(conn);
        var left = Open(connection, snapshot, clock, await CapAsync(conn)).Service;
        var right = Open(connection, snapshot, clock, await CapAsync(conn)).Service;
        var results = await Task.WhenAll(left.RunDueRetryAsync(default), right.RunDueRetryAsync(default));
        Console.WriteLine(
            "STEP claim clock=" + clock.Value.ToString("yyyy-MM-dd HH:mm:ss")
            + " left=" + results[0].Outcome + "/" + results[0].Message
            + " right=" + results[1].Outcome + "/" + results[1].Message);
        await PrintTasks(conn);
        var executed = results.Count(x => x.Outcome == "milk-failed");
        var gated = results.Count(x => (x.Message ?? "").Contains("batch-mismatch", StringComparison.Ordinal));
        if (executed != 1 || gated != 0 || await RunsAsync(conn) != runs + 1 || (await OneTask(conn))?.AttemptCount != 1)
        {
            Console.Error.WriteLine("两个检查者没有收成恰好一次保存失败。批次闸拒绝不算这次尝试。");
            return 4;
        }
        Console.WriteLine("STEP claim-race ok");
        return 0;
    }

    private static async Task<int> ClaimPublish(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        await Disarm(conn);
        var row = await OneTask(conn);
        clock.Value = row!.NotBefore;
        var successBefore = await CountStatusAsync(conn, "success");
        var runs = await RunsAsync(conn);
        var left = Open(connection, snapshot, clock, await CapAsync(conn)).Service;
        var right = Open(connection, snapshot, clock, await CapAsync(conn)).Service;
        var results = await Task.WhenAll(left.RunDueRetryAsync(default), right.RunDueRetryAsync(default));
        var published = results.Where(x => x.Published && !string.IsNullOrWhiteSpace(x.RunId)).ToArray();
        Console.WriteLine(
            "STEP claim-publish clock=" + clock.Value.ToString("yyyy-MM-dd HH:mm:ss")
            + " left=" + results[0].Outcome + "/" + results[0].Published + "/" + results[0].RunId
            + " right=" + results[1].Outcome + "/" + results[1].Published + "/" + results[1].RunId);
        await PrintTasks(conn);
        if (published.Length != 1 || results.Count(x => x.Published) != 1)
        {
            Console.Error.WriteLine("两个检查者没有收成恰好一次成功发布。");
            return 4;
        }
        var runId = published[0].RunId!;
        var picks = await PicksForRunAsync(conn, runId);
        var task = await OneTask(conn);
        if (await CountStatusAsync(conn, "success") != successBefore + 1
            || await RunsAsync(conn) != runs + 1
            || picks <= 0
            || task?.Status != MilkRetryRules.Succeeded
            || task.AttemptCount != 1
            || task.ResultRunId != runId)
        {
            Console.Error.WriteLine("并发成功没有留下唯一 success 轮、非空官方票和对应 ResultRunId。");
            return 4;
        }
        var again = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine("STEP claim-publish again outcome=" + again.Outcome + " published=" + again.Published);
        if (again.Published
            || await CountStatusAsync(conn, "success") != successBefore + 1
            || await PicksForRunAsync(conn, runId) != picks
            || (await OneTask(conn))?.ResultRunId != runId)
        {
            Console.Error.WriteLine("并发发布之后又发布了一次。");
            return 4;
        }
        Console.WriteLine("STEP claim-publish ok run=" + runId + " picks=" + picks);
        return 0;
    }

    private static async Task<int> LeaseRecover(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        var row = await OneTask(conn);
        clock.Value = row!.NotBefore;
        var store = new MilkRetryRepository(new SqlConnectionFactory(connection));
        var claimed = await store.ClaimAsync(
            clock.Value, row.SalesDate, row.SlotAt, "crashed", clock.Value.Add(MilkRetryRules.Lease), default);
        if (claimed is null)
        {
            Console.Error.WriteLine("没有领到任务，无法模拟崩溃。");
            return 4;
        }
        var runs = await RunsAsync(conn);
        clock.Value = claimed.LeaseUntil!.Value.AddMinutes(1);
        var recovered = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP recover clock={clock.Value:yyyy-MM-dd HH:mm:ss} outcome={recovered.Outcome} message={recovered.Message}");
        await PrintTasks(conn);
        var after = await OneTask(conn);
        if (await RunsAsync(conn) != runs + 1 || after?.ReclaimCount != 1 || after.AttemptCount != 1
            || after.Status != MilkRetryRules.Stopped)
        {
            Console.Error.WriteLine("租约恢复没有按同一次尝试执行并终止。");
            return 4;
        }
        var frozen = await RunsAsync(conn);
        clock.Value = clock.Value.AddMinutes(31);
        var again = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine("STEP second-expiry message=" + again.Message);
        if (await RunsAsync(conn) != frozen || (await OneTask(conn))?.Status != MilkRetryRules.Stopped)
        {
            Console.Error.WriteLine("第二次租约恢复又执行了。");
            return 4;
        }
        Console.WriteLine("STEP lease-recover ok");
        return 0;
    }

    private static async Task<int> ConfirmInterrupt(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        await Disarm(conn);
        var row = await OneTask(conn);
        clock.Value = row!.NotBefore;
        var opened = Open(connection, snapshot, clock, await CapAsync(conn));
        opened.Service.BeforeRetryConfirm = () => throw new InvalidOperationException("确认前中断");
        var save = await opened.Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP saved outcome={save.Outcome} run={save.RunId} published={save.Published} fault={opened.Service.LastRetryFault}");
        await PrintTasks(conn);
        if (!save.Published || string.IsNullOrWhiteSpace(save.RunId))
        {
            Console.Error.WriteLine("确认前中断的场景里，保存本身没有成功：" + save.Message);
            return 4;
        }
        var leased = await OneTask(conn);
        if (leased?.Status != MilkRetryRules.Leased || opened.Service.LastRetryFault is null)
        {
            Console.Error.WriteLine("确认前中断后任务不在租约中。");
            return 4;
        }
        var successes = await Successes(conn, save.RunId);
        var successRows = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkRun WHERE Status='success'");
        clock.Value = leased.LeaseUntil!.Value.AddMinutes(1);
        var resume = Open(connection, snapshot, clock, await CapAsync(conn));
        var second = await resume.Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP recover-confirm clock={clock.Value:yyyy-MM-dd HH:mm:ss} outcome={second.Outcome} message={second.Message}");
        await PrintTasks(conn);
        var done = await OneTask(conn);
        if (done?.Status != MilkRetryRules.Succeeded || done.ResultRunId != save.RunId
            || await Successes(conn, save.RunId) != successes
            || await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkRun WHERE Status='success'") != successRows)
        {
            Console.Error.WriteLine("恢复时重复发布，或没有记下已成功的 RunId。");
            return 4;
        }
        Console.WriteLine("STEP confirm-interrupt ok run=" + done.ResultRunId);
        return 0;
    }

    private static async Task<int> Superseded(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        var row = await OneTask(conn);
        var run = "later-" + Guid.NewGuid().ToString("N");
        var at = row!.FailedAt.AddMinutes(1);
        await conn.ExecuteAsync(
            """
            INSERT INTO dbo.FbMilkRun (RunId, RunDate, StartedAt, Status, PublishedAt)
            VALUES (@run, @day, @at, 'success', @at);
            INSERT INTO dbo.FbMilkRunDate (RunId, SalesDate, PickCount)
            VALUES (@run, @sales, 1);
            """,
            new { run, day = row.SalesDate, at, sales = row.SalesDate });
        clock.Value = row.NotBefore;
        var runs = await RunsAsync(conn);
        var save = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP superseded message={save.Message} clock={clock.Value:yyyy-MM-dd HH:mm:ss}");
        await PrintTasks(conn);
        var done = await OneTask(conn);
        if (save.Published || await RunsAsync(conn) != runs || done?.Status != MilkRetryRules.Superseded
            || done.ResultRunId != run)
        {
            Console.Error.WriteLine("后续成功轮没有结束旧任务。");
            return 4;
        }
        Console.WriteLine("STEP superseded ok run=" + done.ResultRunId);
        return 0;
    }

    private static async Task<int> CrossSlot(SqlConnection conn, string connection, string snapshot)
    {
        var (clock, real) = await BusinessClockAsync(conn, 16, 40);
        var first = await FailOnce(conn, connection, snapshot, clock, real);
        if (first != 0) return first;
        var runs = await RunsAsync(conn);
        clock.Value = BusinessAt(real, 20, 40);
        var save = await Open(connection, snapshot, clock, await CapAsync(conn)).Service.RunDueRetryAsync(default);
        Console.WriteLine($"STEP cross-slot clock={clock.Value:yyyy-MM-dd HH:mm:ss} slot={MilkBatchGate.SlotOf(clock.Value):yyyy-MM-dd HH:mm} message={save.Message}");
        await PrintTasks(conn);
        var done = await OneTask(conn);
        if (save.Published || await RunsAsync(conn) != runs || done?.Status != MilkRetryRules.Expired)
        {
            Console.Error.WriteLine("跨槽后仍执行了旧任务。");
            return 4;
        }
        Console.WriteLine("STEP cross-slot ok");
        return 0;
    }

    private static async Task<int> FailOnce(
        SqlConnection conn, string connection, string snapshot, ClockBox clock, DateTime realNow)
    {
        await SaveChainRunner.ExecuteScriptAsync(connection, Path.Combine(SaveChainRunner.SchemaDir(), "90_fault.sql"));
        var slate = SlateFor(clock.Value, realNow);
        await SaveChainRunner.AlignSourceAsync(conn, slate, SaveChainPhases.A, clock.Value);
        var visible = await RequireVisibleAsync(connection, slate);
        if (visible != 0) return visible;
        await conn.ExecuteAsync(
            """
            UPDATE dbo.SaveChainFault SET Armed=0 WHERE Target=N'FbMilkPick';
            IF @@ROWCOUNT=0 INSERT INTO dbo.SaveChainFault (Target, Armed) VALUES (N'FbMilkPick', 0);
            UPDATE dbo.SaveChainFault SET Armed=1 WHERE Target=N'FbMilkPick';
            """);
        var cap = await CapAsync(conn);
        Console.WriteLine(
            "STEP capture clock=" + clock.Value.ToString("HH:mm:ss")
            + " cap=" + cap?.ToString("HH:mm:ss")
            + " slot=" + MilkBatchGate.SlotOf(clock.Value).ToString("HH:mm")
            + "。cap 是业务时钟减 3 秒，slot 是当天槽，两者不是同一个字段。");
        var (service, _) = Open(connection, snapshot, clock, cap);
        service.JcBoardSource = _ => Task.FromResult(Board(slate));
        var save = await service.RecommendAllAndSaveAsync(default);
        Console.WriteLine($"STEP fail outcome={save.Outcome} run={save.RunId} message={save.Message} clock={clock.Value:yyyy-MM-dd HH:mm:ss}");
        await PrintTasks(conn);
        if (save.Outcome != "milk-failed")
        {
            Console.Error.WriteLine("故障注入没有形成可重试的 milk-failed。");
            return 4;
        }
        return 0;
    }

    private static async Task<int> RequireVisibleAsync(string connection, SaveChainRunner.Slate slate)
    {
        var repo = new BettingRepository(new SqlConnectionFactory(connection));
        var (cap, issues) = await repo.GetJcCaptureStateAsync();
        var hit = issues.FirstOrDefault(i => i.Issue == slate.Prefix && i.BatchMatches > 0);
        Console.WriteLine(
            $"STEP visible cap={cap:yyyy-MM-dd HH:mm:ss} issue={slate.Prefix} batch={hit?.BatchMatches ?? 0} kick={slate.Kick:yyyy-MM-dd HH:mm}");
        if (hit is null)
        {
            Console.Error.WriteLine("真实仓储没有看到本期未开赛场次。故障注入之前停止，不把 milk-skipped 当成重试覆盖。");
            return 4;
        }
        return 0;
    }

    private static async Task Disarm(SqlConnection conn)
    {
        await conn.ExecuteAsync("UPDATE dbo.SaveChainFault SET Armed=0 WHERE Target=N'FbMilkPick'");
        Console.WriteLine("STEP disarmed");
    }

    private static (RecommendationService Service, GateWorld World) Open(
        string connection, string snapshot, ClockBox clock, DateTime? cap)
    {
        var blocker = new BlockingHandler();
        var factory = new SqlConnectionFactory(connection);
        var repo = new BettingRepository(factory);
        // 已落库的竞彩批次必须带上同一次同步记录。cap 是 BettingCard.CapturedAt，
        // 同步完成时间与它相同。漏掉同步记录时，闸门把「有当天批次、没有同步行」报成 batch-mismatch。
        var world = new GateWorld
        {
            Cap = cap,
            Complete = true,
            Rec = cap is DateTime at ? Daily(at, 1) : null
        };
        var service = new RecommendationService(
            new BettingCardSource(new HttpClient(blocker)),
            repo,
            new JcOddsRepository(factory),
            hit: new HitProbabilityService(repo, new MilkModelFitStore(factory)),
            tickets: new TicketRepository(factory),
            milkPicks: new MilkPickRepository(factory),
            fitStore: new MilkModelFitStore(factory),
            retry: new MilkRetryRepository(factory))
        {
            SnapshotRoot = snapshot,
            Clock = () => clock.Value,
            JcBoardSource = ct => BoardFromDatabaseAsync(connection, ct),
            GateProbe = new MilkGateProbe
            {
                ReadCapture = _ => Task.FromResult((world.Cap, world.Complete, (string?)null)),
                FetchJc = _ =>
                {
                    world.Fetches++;
                    return Task.FromResult(world.NextFetch);
                },
                UpsertJc = async (_, ct) =>
                {
                    if (world.OnUpsert is not null) await world.OnUpsert(ct);
                },
                ReadSync = _ => Task.FromResult((world.Rec, (DateTime?)null, (string?)null))
            }
        };
        return (service, world);
    }

    private static CardsSyncRec Daily(DateTime finished, int rows) => new()
    {
        TaskName = MilkBatchGate.DailyTask,
        FinishedAt = finished,
        RowsAffected = rows,
        Message = "jc=" + rows
    };

    private static async Task<int> RefuseReuseAsync(SqlConnection conn, string scenario)
    {
        var runs = await conn.ExecuteScalarAsync<int?>(
            """
            SELECT CASE WHEN OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NULL THEN NULL
                        ELSE (SELECT COUNT(*) FROM dbo.FbMilkRun) END
            """);
        var tasks = await conn.ExecuteScalarAsync<int?>(
            """
            SELECT CASE WHEN OBJECT_ID(N'dbo.FbMilkRetryTask', N'U') IS NULL THEN NULL
                        ELSE (SELECT COUNT(*) FROM dbo.FbMilkRetryTask) END
            """);
        if (runs is null || tasks is null)
        {
            Console.Error.WriteLine("轮次表或重试表不存在。先对这个空库 prepare。");
            return 3;
        }
        if (scenario == "retry-resume")
        {
            Console.WriteLine("STEP resume keeps tasks=" + tasks + " runs=" + runs);
            return 0;
        }
        if (runs != 0 || tasks != 0)
        {
            Console.Error.WriteLine("拒绝复用已有轮次或重试任务的库。独立场景各用新的空合成库；retry-resume 才接着 retry-seed 的同一库。");
            return 4;
        }
        return 0;
    }

    private static async Task<List<MatchRecommendation>> BoardFromDatabaseAsync(string connection, CancellationToken ct)
    {
        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<BoardRow>(
            new CommandDefinition(
                """
                SELECT TOP 1 MatchNo, HomeTeam, AwayTeam, MatchTime, LeagueName
                FROM dbo.BettingCard
                WHERE Board='jc' AND MatchId=@id
                ORDER BY CapturedAt DESC
                """,
                new { id = SaveChainRunner.NormalMatch },
                cancellationToken: ct));
        if (string.IsNullOrWhiteSpace(row?.MatchNo))
            return new List<MatchRecommendation>();
        return new List<MatchRecommendation>
        {
            new()
            {
                Board = Boards.Jc,
                MatchId = SaveChainRunner.NormalMatch,
                MatchNo = row.MatchNo,
                HomeTeam = row.HomeTeam ?? "",
                AwayTeam = row.AwayTeam ?? "",
                MatchTime = row.MatchTime,
                LeagueName = row.LeagueName
            }
        };
    }

    private sealed class BoardRow
    {
        public string? MatchNo { get; set; }
        public string? HomeTeam { get; set; }
        public string? AwayTeam { get; set; }
        public DateTime? MatchTime { get; set; }
        public string? LeagueName { get; set; }
    }

    private static List<MatchRecommendation> Board(SaveChainRunner.Slate slate) => new()
    {
        new MatchRecommendation
        {
            Board = Boards.Jc,
            MatchId = SaveChainRunner.NormalMatch,
            MatchNo = slate.Number(SaveChainRunner.NormalMatch),
            HomeTeam = "合成主",
            AwayTeam = "合成客",
            MatchTime = slate.Kick,
            LeagueName = "英超"
        }
    };

    private static BettingCardRecord Card(SaveChainRunner.Slate slate) => new()
    {
        Board = Boards.Jc,
        MatchId = SaveChainRunner.NormalMatch,
        MatchNo = slate.Number(SaveChainRunner.NormalMatch),
        HomeTeam = "合成主",
        AwayTeam = "合成客",
        MatchTime = slate.Kick,
        LeagueName = "英超",
        CapturedAt = DateTime.MinValue
    };

    private static Task<DateTime?> CapAsync(SqlConnection conn)
        => conn.ExecuteScalarAsync<DateTime?>(
            "SELECT MAX(CapturedAt) FROM dbo.BettingCard WHERE Board='jc' AND MatchId=@id",
            new { id = SaveChainRunner.NormalMatch });

    private static Task<int> RunsAsync(SqlConnection conn)
        => conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkRun");

    private static Task<int> CountStatusAsync(SqlConnection conn, string status)
        => conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.FbMilkRun WHERE Status=@status", new { status });

    private static Task<int> PicksForRunAsync(SqlConnection conn, string runId)
        => conn.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM dbo.FbMilkPick p
            INNER JOIN dbo.FbMilkRun r ON r.RunId = p.RunId
            WHERE r.RunId = @run AND r.Status = N'success'
            """,
            new { run = runId });

    private static Task<int> TaskCount(SqlConnection conn)
        => conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkRetryTask");

    private static Task<int> Successes(SqlConnection conn, string runId)
        => conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.FbMilkRun WHERE RunId=@run AND Status='success'",
            new { run = runId });

    private static Task<MilkRetryTask?> OneTask(SqlConnection conn)
        => conn.QuerySingleOrDefaultAsync<MilkRetryTask>(
            """
            SELECT TaskId, SalesDate, SlotAt, SourceRunId, FailedAt, NotBefore, AttemptCount, ReclaimCount,
                   Status, Owner, LeaseUntil, ResultRunId, ResultNote, FinishedAt
            FROM dbo.FbMilkRetryTask
            """);

    private static async Task PrintTasks(SqlConnection conn)
    {
        var rows = await conn.QueryAsync<MilkRetryTask>(
            """
            SELECT TaskId, SalesDate, SlotAt, SourceRunId, FailedAt, NotBefore, AttemptCount, ReclaimCount,
                   Status, Owner, LeaseUntil, ResultRunId, ResultNote, FinishedAt
            FROM dbo.FbMilkRetryTask ORDER BY TaskId
            """);
        foreach (var row in rows)
        {
            Console.WriteLine(
                "STEP task"
                + " id=" + row.TaskId
                + " sales=" + row.SalesDate.ToString("yyyy-MM-dd")
                + " slot=" + row.SlotAt.ToString("yyyy-MM-dd HH:mm:ss")
                + " source=" + row.SourceRunId
                + " failed=" + row.FailedAt.ToString("yyyy-MM-dd HH:mm:ss")
                + " notBefore=" + row.NotBefore.ToString("yyyy-MM-dd HH:mm:ss")
                + " attempt=" + row.AttemptCount
                + " reclaim=" + row.ReclaimCount
                + " status=" + row.Status
                + " owner=" + row.Owner
                + " lease=" + row.LeaseUntil?.ToString("yyyy-MM-dd HH:mm:ss")
                + " result=" + row.ResultRunId
                + " note=" + row.ResultNote);
        }
    }

    private sealed class ClockBox
    {
        public ClockBox(DateTime value) => Value = value;
        public DateTime Value { get; set; }
    }

    private sealed class GateWorld
    {
        public DateTime? Cap { get; set; }
        public bool Complete { get; set; }
        public CardsSyncRec? Rec { get; set; }
        public int Fetches { get; set; }
        public BoardFetchResult NextFetch { get; set; } = BoardFetchResult.Failed("unset");
        public Func<CancellationToken, Task>? OnUpsert { get; set; }
    }
}
