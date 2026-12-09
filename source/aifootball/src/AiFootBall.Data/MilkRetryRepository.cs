using AiFootBall.Core.Models;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>
/// dbo.FbMilkRetryTask。领取、续租和恢复都把调用方时钟当作 @now。
/// 语句里不使用 SYSDATETIME() 或 GETDATE() 决定能不能执行。
/// </summary>
public sealed class MilkRetryRepository : IMilkRetryStore
{
    public const string ClaimSelectSql =
        """
        SELECT TOP (1) TaskId
        FROM dbo.FbMilkRetryTask WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE Status = N'pending' AND AttemptCount = 0 AND NotBefore <= @now
          AND SalesDate = @sales AND SlotAt = @slot
        ORDER BY TaskId
        """;

    public const string ClaimUpdateSql =
        """
        UPDATE dbo.FbMilkRetryTask
        SET Status = N'leased', Owner = @owner, LeaseUntil = @until, AttemptCount = 1
        OUTPUT inserted.TaskId, inserted.SalesDate, inserted.SlotAt, inserted.SourceRunId,
               inserted.FailedAt, inserted.NotBefore, inserted.AttemptCount, inserted.ReclaimCount,
               inserted.Status, inserted.Owner, inserted.LeaseUntil, inserted.ResultRunId,
               inserted.ResultNote, inserted.FinishedAt
        WHERE TaskId = @id AND Status = N'pending' AND AttemptCount = 0
        """;

    public const string LaterSuccessSql =
        """
        SELECT TOP (1) r.RunId
        FROM dbo.FbMilkRun r
        INNER JOIN dbo.FbMilkRunDate d ON d.RunId = r.RunId
        WHERE d.SalesDate = @sales AND r.Status = N'success' AND r.StartedAt > @failedAt
        ORDER BY r.StartedAt DESC, r.RunId DESC
        """;

    private readonly SqlConnectionFactory _factory;

    public MilkRetryRepository(SqlConnectionFactory factory) => _factory = factory;

    public async Task<MilkRetryTask?> GetAsync(DateTime salesDate, DateTime slot, CancellationToken ct)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<MilkRetryTask>(new CommandDefinition(
            """
            SELECT TaskId, SalesDate, SlotAt, SourceRunId, FailedAt, NotBefore, AttemptCount, ReclaimCount,
                   Status, Owner, LeaseUntil, ResultRunId, ResultNote, FinishedAt
            FROM dbo.FbMilkRetryTask
            WHERE SalesDate = @sales AND SlotAt = @slot
            """,
            new { sales = salesDate.Date, slot },
            cancellationToken: ct));
    }

    public async Task RecordFailureAsync(MilkRetryFailure failure, CancellationToken ct)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var existing = await conn.QuerySingleOrDefaultAsync<MilkRetryTask>(new CommandDefinition(
            """
            SELECT TaskId, SalesDate, SlotAt, SourceRunId, FailedAt, NotBefore, AttemptCount, ReclaimCount,
                   Status, Owner, LeaseUntil, ResultRunId, ResultNote, FinishedAt
            FROM dbo.FbMilkRetryTask WITH (UPDLOCK, HOLDLOCK)
            WHERE SalesDate = @sales AND SlotAt = @slot
            """,
            new { sales = failure.SalesDate.Date, slot = failure.SlotAt },
            transaction: tx,
            cancellationToken: ct));
        if (existing is null)
        {
            try
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO dbo.FbMilkRetryTask
                        (SalesDate, SlotAt, SourceRunId, FailedAt, NotBefore, AttemptCount, ReclaimCount, Status)
                    VALUES
                        (@sales, @slot, @run, @failed, @notBefore, 0, 0, N'pending')
                    """,
                    new
                    {
                        sales = failure.SalesDate.Date,
                        slot = failure.SlotAt,
                        run = failure.SourceRunId,
                        failed = failure.FailedAt,
                        notBefore = failure.FailedAt.Add(MilkSlotRetry.Wait)
                    },
                    transaction: tx,
                    cancellationToken: ct));
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                // 唯一键已由另一实例插入。保留先写下来的失败时间。
            }
        }
        else if (existing.Status is MilkRetryRules.Succeeded or MilkRetryRules.Expired or MilkRetryRules.Superseded)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.FbMilkRetryTask
                SET Status = N'stopped', FinishedAt = @failed,
                    ResultNote = N'本槽重试额度已用完，新的核对失败不再执行'
                WHERE TaskId = @id AND Status = @status
                """,
                new { id = existing.TaskId, failed = failure.FailedAt, status = existing.Status },
                transaction: tx,
                cancellationToken: ct));
        }
        await tx.CommitAsync(ct);
    }

    public async Task CloseFinishedAsync(DateTime now, DateTime slot, CancellationToken ct)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE t
            SET Status = N'superseded', FinishedAt = @now, ResultRunId = s.RunId,
                ResultNote = N'失败轮已被后续成功轮取代，结束旧任务'
            FROM dbo.FbMilkRetryTask t
            CROSS APPLY (
                SELECT TOP (1) r.RunId
                FROM dbo.FbMilkRun r
                INNER JOIN dbo.FbMilkRunDate d ON d.RunId = r.RunId
                WHERE d.SalesDate = t.SalesDate AND r.Status = N'success' AND r.StartedAt > t.FailedAt
                ORDER BY r.StartedAt DESC, r.RunId DESC
            ) s
            WHERE t.Status = N'pending';

            UPDATE dbo.FbMilkRetryTask
            SET Status = N'expired', FinishedAt = @now, ResultNote = N'已跨出原出榜槽，不强发旧榜'
            WHERE Status = N'pending' AND SlotAt < @slot;

            UPDATE dbo.FbMilkRetryTask
            SET Status = N'stopped', FinishedAt = @now, ResultNote = N'跨槽且租约已过，不再执行'
            WHERE Status = N'leased' AND SlotAt < @slot AND LeaseUntil < @now;
            """,
            new { now, slot },
            cancellationToken: ct));
    }

    public async Task<MilkRetryTask?> ClaimAsync(
        DateTime now, DateTime salesDate, DateTime slot, string owner, DateTime leaseUntil, CancellationToken ct)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var id = await conn.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
            ClaimSelectSql,
            new { now, sales = salesDate.Date, slot },
            transaction: tx,
            cancellationToken: ct));
        if (id is null)
        {
            await tx.CommitAsync(ct);
            return null;
        }
        var claimed = await conn.QuerySingleOrDefaultAsync<MilkRetryTask>(new CommandDefinition(
            ClaimUpdateSql,
            new { id, owner, until = leaseUntil },
            transaction: tx,
            cancellationToken: ct));
        await tx.CommitAsync(ct);
        return claimed;
    }

    public async Task<MilkRetryTask?> RecoverExpiredLeaseAsync(
        DateTime now, DateTime salesDate, DateTime slot, string owner, DateTime leaseUntil, CancellationToken ct)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<MilkRetryTask>(new CommandDefinition(
            """
            SELECT TOP (1) TaskId, SalesDate, SlotAt, SourceRunId, FailedAt, NotBefore, AttemptCount, ReclaimCount,
                   Status, Owner, LeaseUntil, ResultRunId, ResultNote, FinishedAt
            FROM dbo.FbMilkRetryTask WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE Status = N'leased' AND AttemptCount = 1 AND LeaseUntil < @now
              AND SalesDate = @sales AND SlotAt = @slot
            ORDER BY TaskId
            """,
            new { now, sales = salesDate.Date, slot },
            transaction: tx,
            cancellationToken: ct));
        if (row is null)
        {
            await tx.CommitAsync(ct);
            return null;
        }
        var success = await conn.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            LaterSuccessSql,
            new { sales = row.SalesDate, failedAt = row.FailedAt },
            transaction: tx,
            cancellationToken: ct));
        var recovery = MilkRetryRules.DecideRecovery(success is not null, row.ReclaimCount);
        if (recovery == MilkRetryRules.LeaseRecovery.AlreadySucceeded)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.FbMilkRetryTask
                SET Status = N'succeeded', ResultRunId = @run, FinishedAt = @now,
                    ResultNote = N'租约过期时已有后续成功轮，不重复发布'
                WHERE TaskId = @id AND Status = N'leased'
                """,
                new { id = row.TaskId, run = success, now },
                transaction: tx,
                cancellationToken: ct));
            await tx.CommitAsync(ct);
            return null;
        }
        if (recovery == MilkRetryRules.LeaseRecovery.Stop)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.FbMilkRetryTask
                SET Status = N'stopped', FinishedAt = @now, ResultNote = N'租约再次过期，不再执行'
                WHERE TaskId = @id AND Status = N'leased' AND ReclaimCount >= 1
                """,
                new { id = row.TaskId, now },
                transaction: tx,
                cancellationToken: ct));
            await tx.CommitAsync(ct);
            return null;
        }
        var reclaimed = await conn.QuerySingleOrDefaultAsync<MilkRetryTask>(new CommandDefinition(
            """
            UPDATE dbo.FbMilkRetryTask
            SET ReclaimCount = ReclaimCount + 1, Owner = @owner, LeaseUntil = @until
            OUTPUT inserted.TaskId, inserted.SalesDate, inserted.SlotAt, inserted.SourceRunId,
                   inserted.FailedAt, inserted.NotBefore, inserted.AttemptCount, inserted.ReclaimCount,
                   inserted.Status, inserted.Owner, inserted.LeaseUntil, inserted.ResultRunId,
                   inserted.ResultNote, inserted.FinishedAt
            WHERE TaskId = @id AND Status = N'leased' AND ReclaimCount = 0 AND LeaseUntil < @now
            """,
            new { id = row.TaskId, owner, until = leaseUntil, now },
            transaction: tx,
            cancellationToken: ct));
        await tx.CommitAsync(ct);
        return reclaimed;
    }

    public async Task<bool> TouchLeaseAsync(
        DateTime salesDate, DateTime slot, string owner, DateTime now, DateTime leaseUntil, CancellationToken ct)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var affected = await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.FbMilkRetryTask
            SET LeaseUntil = @until
            WHERE SalesDate = @sales AND SlotAt = @slot AND Status = N'leased'
              AND Owner = @owner AND LeaseUntil >= @now
            """,
            new { sales = salesDate.Date, slot, owner, now, until = leaseUntil },
            cancellationToken: ct));
        return affected == 1;
    }

    public async Task ConfirmAsync(
        long taskId, string owner, DateTime now, bool published, string? runId, string note, CancellationToken ct)
    {
        var status = published ? MilkRetryRules.Succeeded : MilkRetryRules.Stopped;
        await using var conn = await _factory.OpenAsync(ct);
        var affected = await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.FbMilkRetryTask
            SET Status = @status, ResultRunId = @run, ResultNote = @note, FinishedAt = @now
            WHERE TaskId = @id AND Status = N'leased' AND Owner = @owner AND LeaseUntil >= @now
            """,
            new { id = taskId, owner, now, status, run = runId, note },
            cancellationToken: ct));
        if (affected != 1)
            throw new InvalidOperationException("重试任务确认没有写到本领取者仍有效的租约");
    }
}
