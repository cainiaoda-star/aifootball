using AiFootBall.Core.Models.LottoD3;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>福彩3D / 排列三 五行组号域仓储（P0 骨架 + 最小闭环）。</summary>
public sealed class LottoD3Repository
{
    private readonly SqlConnectionFactory _factory;

    public LottoD3Repository(SqlConnectionFactory factory) => _factory = factory;

    public async Task<bool> SchemaReadyAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var n = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID(N'dbo.LottoD3DrawExt', N'U') IS NULL THEN 0 ELSE 1 END",
            cancellationToken: ct));
        return n == 1;
    }

    public async Task UpsertDrawExtAsync(int lotteryId, string issue, LottoD3DrawMetrics.DrawExtSnapshot snap,
        CancellationToken ct = default)
    {
        const string sql = @"
MERGE dbo.LottoD3DrawExt AS t
USING (SELECT @LotteryId AS LotteryId, @Issue AS Issue) AS s
    ON t.LotteryId = s.LotteryId AND t.Issue = s.Issue
WHEN MATCHED THEN UPDATE SET
    FormCode = @FormCode, WuxingArchCode = @WuxingArchCode,
    WxH = @WxH, WxT = @WxT, WxU = @WxU,
    SumValue = @SumValue, SumTail = @SumTail, Span = @Span,
    OddCount = @OddCount, BigCount = @BigCount,
    Road0 = @Road0, Road1 = @Road1, Road2 = @Road2
WHEN NOT MATCHED THEN INSERT
    (LotteryId, Issue, FormCode, WuxingArchCode, WxH, WxT, WxU,
     SumValue, SumTail, Span, OddCount, BigCount, Road0, Road1, Road2, MicroAdjCode)
VALUES
    (@LotteryId, @Issue, @FormCode, @WuxingArchCode, @WxH, @WxT, @WxU,
     @SumValue, @SumTail, @Span, @OddCount, @BigCount, @Road0, @Road1, @Road2, 'NONE');";

        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            LotteryId = lotteryId,
            Issue = issue,
            snap.FormCode,
            snap.WuxingArchCode,
            WxH = snap.WxH.ToString(),
            WxT = snap.WxT.ToString(),
            WxU = snap.WxU.ToString(),
            snap.SumValue,
            snap.SumTail,
            snap.Span,
            snap.OddCount,
            snap.BigCount,
            snap.Road0,
            snap.Road1,
            snap.Road2
        }, cancellationToken: ct));
    }

    public async Task<long> InsertAnalysisRunAsync(LottoD3AnalysisRunRecord run, CancellationToken ct = default)
    {
        const string sql = @"
INSERT INTO dbo.LottoD3AnalysisRun
    (LotteryCode, LotteryId, TargetIssue, BasedOnIssue, RunVersion, Status, MethodCode, RecDate, Note)
OUTPUT INSERTED.RunId
VALUES
    (@LotteryCode, @LotteryId, @TargetIssue, @BasedOnIssue, @RunVersion, @Status, @MethodCode, @RecDate, @Note);";

        await using var conn = await _factory.OpenAsync(ct);
        return await conn.ExecuteScalarAsync<long>(new CommandDefinition(sql, new
        {
            run.LotteryCode,
            run.LotteryId,
            run.TargetIssue,
            run.BasedOnIssue,
            run.RunVersion,
            run.Status,
            run.MethodCode,
            RecDate = run.RecDate.Date,
            run.Note
        }, cancellationToken: ct));
    }

    public async Task SavePipelineSkeletonAsync(
        long runId,
        string archCode,
        char core,
        char influence,
        char[] chain,
        string modeCode,
        char wxH, char wxT, char wxU,
        string formulaRef,
        IReadOnlyList<(int H, int T, int U, decimal Score, bool Primary)> candidates,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3ArchDecision (RunId, ArchCode, Reason)
VALUES (@runId, @arch, N'P0 默认架构');",
                new { runId, arch = archCode }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3CoreWuxing
    (RunId, CoreWuxing, InfluenceWuxing, ChainSlot0, ChainSlot1, ChainSlot2, ChainSlot3, ChainSlot4, Reason)
VALUES
    (@runId, @core, @inf,
     @c0, @c1, @c2, @c3, @c4, N'相生链自核心展开');",
                new
                {
                    runId,
                    core = core.ToString(),
                    inf = influence.ToString(),
                    c0 = chain[0].ToString(),
                    c1 = chain[1].ToString(),
                    c2 = chain[2].ToString(),
                    c3 = chain[3].ToString(),
                    c4 = chain[4].ToString()
                }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3AdjustDecision (RunId, ModeCode, Reason)
VALUES (@runId, @mode, N'P0 默认调节模式');",
                new { runId, mode = modeCode }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3WuxingConfig (RunId, RankNo, WxH, WxT, WxU, FormulaRef, IsSelected)
VALUES (@runId, 1, @h, @t, @u, @formula, 1);",
                new
                {
                    runId,
                    h = wxH.ToString(),
                    t = wxT.ToString(),
                    u = wxU.ToString(),
                    formula = formulaRef
                }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3PermutePattern (RunId, RankNo, SlotOrder, Basis)
VALUES (@runId, 1, '1,2,3', 'MICRO_ROTATE');",
                new { runId }, tx, cancellationToken: ct));

            foreach (var c in candidates)
            {
                await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3Candidate
    (RunId, PlayType, DigitH, DigitT, DigitU, NumberKey, GroupKey, Score, IsPrimaryDirect, SignalDesc)
VALUES
    (@runId, N'直选', @h, @t, @u, @key, @gkey, @score, @primary, @desc);",
                    new
                    {
                        runId,
                        h = c.H,
                        t = c.T,
                        u = c.U,
                        key = LottoD3WuxingMath.NumberKey(c.H, c.T, c.U),
                        gkey = LottoD3WuxingMath.GroupKey(c.H, c.T, c.U),
                        score = c.Score,
                        primary = c.Primary,
                        desc = $"五行 {wxH}{wxT}{wxU} {formulaRef}"
                    }, tx, cancellationToken: ct));
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task UpdateRunStatusAsync(long runId, string status, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.LottoD3AnalysisRun SET Status = @status WHERE RunId = @runId",
            new { runId, status }, cancellationToken: ct));
    }

    public async Task<LottoD3TicketDraftRecord> CreateTicketDraftFromPrimaryAsync(
        long runId, string lotteryCode, string targetIssue, int h, int t, int u,
        CancellationToken ct = default)
    {
        const string sql = @"
INSERT INTO dbo.LottoD3TicketDraft (RunId, LotteryCode, TargetIssue, Title, Status, TotalBetCount, TotalAmount)
OUTPUT INSERTED.DraftId, INSERTED.RunId, INSERTED.LotteryCode, INSERTED.TargetIssue, INSERTED.Status,
       INSERTED.TotalBetCount, INSERTED.TotalAmount
VALUES (@runId, @code, @issue, N'五行主推草稿', @status, 1, 2);";

        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            var draft = await conn.QuerySingleAsync<LottoD3TicketDraftRecord>(new CommandDefinition(sql, new
            {
                runId,
                code = lotteryCode,
                issue = targetIssue,
                status = LottoD3DraftStatus.Editing
            }, tx, cancellationToken: ct));

            var numberCsv = $"{h:D2},{t:D2},{u:D2}";
            var betId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(@"
INSERT INTO dbo.LottoD3TicketDraftBet (DraftId, Seq, PlayType, NumberCsv, Multiple, BetCount, Amount)
OUTPUT INSERTED.BetId
VALUES (@draftId, 1, N'直选', @csv, 1, 1, 2);",
                new { draftId = draft.DraftId, csv = numberCsv }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3TicketDraftExpand
    (DraftId, BetId, LotteryCode, TargetIssue, PlayType, DigitH, DigitT, DigitU, Multiple, Amount)
VALUES
    (@draftId, @betId, @code, @issue, N'直选', @h, @t, @u, 1, 2);",
                new
                {
                    draftId = draft.DraftId,
                    betId,
                    code = lotteryCode,
                    issue = targetIssue,
                    h,
                    t,
                    u
                }, tx, cancellationToken: ct));

            await tx.CommitAsync(ct);
            return draft;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<LottoD3AnalysisRunRecord?> GetRunAsync(string code, string targetIssue, int version = 1,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<LottoD3AnalysisRunRecord>(new CommandDefinition(@"
SELECT RunId, LotteryCode, LotteryId, TargetIssue, BasedOnIssue, RunVersion, Status, MethodCode, RecDate, Note
FROM dbo.LottoD3AnalysisRun
WHERE LotteryCode = @code AND TargetIssue = @issue AND RunVersion = @ver",
            new { code, issue = targetIssue, ver = version }, cancellationToken: ct));
    }
}

public sealed class LottoD3RunRequest
{
    public string Code { get; set; } = "";
    public string? TargetIssue { get; set; }
    public string? BasedOnIssue { get; set; }
    /// <summary>yyyy-MM-dd</summary>
    public string? RecDate { get; set; }
}