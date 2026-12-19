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
        string? adjustModeCode = null, string microAdjCode = "NONE", CancellationToken ct = default)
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
    Road0 = @Road0, Road1 = @Road1, Road2 = @Road2,
    DrawWuxingZh = @DrawWuxingZh, DrawForm = @DrawForm, DayCoreWuxing = @DayCoreWx, CoreRelPath = @CoreRelPath,
    GanZhiRel = @GanZhiRel, RankPath = @RankPath,
    AdjustModeCode = @AdjustMode, MicroAdjCode = @MicroAdj
WHEN NOT MATCHED THEN INSERT
    (LotteryId, Issue, FormCode, WuxingArchCode, WxH, WxT, WxU,
     SumValue, SumTail, Span, OddCount, BigCount, Road0, Road1, Road2,
     DrawWuxingZh, DrawForm, DayCoreWuxing, CoreRelPath, GanZhiRel, RankPath, AdjustModeCode, MicroAdjCode)
VALUES
    (@LotteryId, @Issue, @FormCode, @WuxingArchCode, @WxH, @WxT, @WxU,
     @SumValue, @SumTail, @Span, @OddCount, @BigCount, @Road0, @Road1, @Road2,
     @DrawWuxingZh, @DrawForm, @DayCoreWx, @CoreRelPath, @GanZhiRel, @RankPath, @AdjustMode, @MicroAdj);";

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
            snap.Road2,
            snap.DrawWuxingZh,
            snap.DrawForm,
            DayCoreWx = snap.DayCoreWuxing?.ToString(),
            snap.CoreRelPath,
            snap.GanZhiRel,
            snap.RankPath,
            AdjustMode = adjustModeCode,
            MicroAdj = microAdjCode
        }, cancellationToken: ct));
    }

    public async Task<bool> DrawExtReverseColumnsReadyAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var n = await conn.ExecuteScalarAsync<int>(new CommandDefinition(@"
SELECT CASE
    WHEN COL_LENGTH('dbo.LottoD3DrawExt', 'DrawWuxingZh') IS NULL THEN 0
    WHEN COL_LENGTH('dbo.LottoD3DrawExt', 'DrawForm') IS NULL THEN 0
    WHEN COL_LENGTH('dbo.LottoD3DrawExt', 'GanZhiRel') IS NULL THEN 0
    ELSE 1 END",
            cancellationToken: ct));
        return n == 1;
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

    public async Task UpsertIssueCalendarAsync(
        int lotteryId, string issue, LottoD3SolarCalendar.DayCalendar cal, CancellationToken ct = default)
    {
        const string sql = @"
MERGE dbo.LottoD3IssueCalendar AS t
USING (SELECT @LotteryId AS LotteryId, @Issue AS Issue) AS s
    ON t.LotteryId = s.LotteryId AND t.Issue = s.Issue
WHEN MATCHED THEN UPDATE SET
    DrawDate = @DrawDate, SolarDay = @SolarDay, DayWuxing = @DayWuxing,
    Gan = @Gan, Zhi = @Zhi, GanWuxing = @GanWuxing, ZhiWuxing = @ZhiWuxing,
    DayWuxing1 = @D1, DayWuxing2 = @D2, DayWuxing3 = @D3
WHEN NOT MATCHED THEN INSERT
    (LotteryId, Issue, DrawDate, SolarDay, DayWuxing, Gan, Zhi, GanWuxing, ZhiWuxing, DayWuxing1, DayWuxing2, DayWuxing3)
VALUES
    (@LotteryId, @Issue, @DrawDate, @SolarDay, @DayWuxing, @Gan, @Zhi, @GanWuxing, @ZhiWuxing, @D1, @D2, @D3);";

        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            LotteryId = lotteryId,
            Issue = issue,
            DrawDate = cal.DrawDate.ToDateTime(TimeOnly.MinValue),
            cal.SolarDay,
            DayWuxing = cal.DayTailWuxing.ToString(),
            Gan = cal.Gan.ToString(),
            Zhi = cal.Zhi.ToString(),
            GanWuxing = cal.GanWuxing.ToString(),
            ZhiWuxing = cal.ZhiWuxing.ToString(),
            D1 = cal.DayWuxing1.ToString(),
            D2 = cal.DayWuxing2.ToString(),
            D3 = cal.DayWuxing3.ToString()
        }, cancellationToken: ct));
    }

    public async Task<List<LottoD3DrawExtHistoryRow>> GetRecentDrawExtAsync(int lotteryId, int take = 12,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<LottoD3DrawExtHistoryRow>(new CommandDefinition(@"
SELECT TOP (@take) e.Issue, e.WuxingArchCode, e.AdjustModeCode
FROM dbo.LottoD3DrawExt e
JOIN dbo.LotteryDraw d ON d.LotteryId = e.LotteryId AND d.Issue = e.Issue
WHERE e.LotteryId = @lotteryId
ORDER BY d.DrawDate DESC, e.Issue DESC",
            new { lotteryId, take }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<LottoD3FilterProfileDto?> GetActiveFilterProfileAsync(string? name = null,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<LottoD3FilterProfileDto>(new CommandDefinition(@"
SELECT TOP 1 ProfileId, Name, KillDigitsCsv, SumTailAllowCsv, SumMin, SumMax, SpanMin, SpanMax,
       OddCountAllow, BigCountAllow, RoadPattern
FROM dbo.LottoD3FilterProfile
WHERE IsActive = 1 AND (@name IS NULL OR Name = @name)
ORDER BY ProfileId",
            new { name = string.IsNullOrWhiteSpace(name) ? "默认稳健" : name }, cancellationToken: ct));
    }

    public async Task SavePipelineAsync(
        long runId,
        LottoD3PipelinePlanner.Plan plan,
        LottoD3FilterProfileDto? filterProfile,
        CancellationToken ct = default)
    {
        var core = plan.Core;
        var arch = plan.Arch;
        var mode = plan.Mode;
        var chain = plan.Chain;
        var wxH = plan.WxH;
        var wxT = plan.WxT;
        var wxU = plan.WxU;
        var formulaRef = plan.FormulaRef;
        var candidates = plan.Candidates;

        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3ArchDecision (RunId, ArchCode, RecentSingleCount, RecentPairCount, Reason)
VALUES (@runId, @arch, @single, @pair, @reason);",
                new { runId, arch = arch.ArchCode, single = arch.RecentSingleCount, pair = arch.RecentPairCount, arch.Reason },
                tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3CoreWuxing
    (RunId, CoreWuxing, InfluenceWuxing, ChainSlot0, ChainSlot1, ChainSlot2, ChainSlot3, ChainSlot4, Reason)
VALUES
    (@runId, @core, @inf, @c0, @c1, @c2, @c3, @c4, @reason);",
                new
                {
                    runId,
                    core = core.CoreWuxing.ToString(),
                    inf = core.InfluenceWuxing.ToString(),
                    c0 = chain[0].ToString(),
                    c1 = chain[1].ToString(),
                    c2 = chain[2].ToString(),
                    c3 = chain[3].ToString(),
                    c4 = chain[4].ToString(),
                    reason = core.Reason
                }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3AdjustDecision (RunId, ModeCode, RecentModeTrail, Reason)
VALUES (@runId, @mode, @trail, @reason);",
                new { runId, mode = mode.ModeCode, trail = mode.RecentModeTrail, reason = mode.Reason },
                tx, cancellationToken: ct));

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

            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3DigitPool (RunId, PoolKind, DigitsCsv, ExpectedBetCount)
VALUES (@runId, 'SIX_COMPOUND', @csv, @cnt);",
                new { runId, csv = plan.SixPool.DigitsCsv, cnt = plan.SixPool.ExpectedBetCount },
                tx, cancellationToken: ct));

            foreach (var c in candidates)
            {
                var candidateId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(@"
INSERT INTO dbo.LottoD3Candidate
    (RunId, PlayType, DigitH, DigitT, DigitU, NumberKey, GroupKey, Score, IsPrimaryDirect, SignalDesc)
OUTPUT INSERTED.CandidateId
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

                if (filterProfile is not null)
                {
                    var fr = LottoD3FilterEngine.Evaluate(c.H, c.T, c.U, filterProfile);
                    await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3FilterResult (CandidateId, ProfileId, Passed, FailReason, MetricsJson)
VALUES (@candidateId, @profileId, @passed, @fail, @metrics);",
                        new
                        {
                            candidateId,
                            profileId = filterProfile.ProfileId,
                            passed = fr.Passed,
                            fail = fr.FailReason,
                            metrics = fr.MetricsJson
                        }, tx, cancellationToken: ct));
                }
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

    public async Task<(List<LottoD3CandidateRecord> Items, int Total)> ListCandidatesPagedAsync(
        long runId, int page, int pageSize, CancellationToken ct = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 50 : pageSize;
        var skip = (page - 1) * pageSize;
        await using var conn = await _factory.OpenAsync(ct);
        var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM dbo.LottoD3Candidate WHERE RunId=@runId", new { runId }, cancellationToken: ct));
        var items = (await conn.QueryAsync<LottoD3CandidateRecord>(new CommandDefinition(@"
SELECT CandidateId, RunId, PlayType, DigitH, DigitT, DigitU, NumberKey, Score, IsPrimaryDirect, SignalDesc
FROM dbo.LottoD3Candidate WHERE RunId=@runId
ORDER BY Score DESC, CandidateId
OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY",
            new { runId, skip, take = pageSize }, cancellationToken: ct))).ToList();
        return (items, total);
    }

    public async Task<List<LottoD3DigitPoolRow>> ListDigitPoolsAsync(long runId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return (await conn.QueryAsync<LottoD3DigitPoolRow>(new CommandDefinition(@"
SELECT PoolId, RunId, PoolKind, DigitsCsv, DanDigitsCsv, TuoDigitsCsv, ExpectedBetCount
FROM dbo.LottoD3DigitPool WHERE RunId=@runId ORDER BY PoolId",
            new { runId }, cancellationToken: ct))).ToList();
    }

    public async Task<List<LottoD3DrawBacktestRow>> ListDrawsForBacktestAsync(int lotteryId, int take,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return (await conn.QueryAsync<LottoD3DrawBacktestRow>(new CommandDefinition(@"
SELECT TOP (@take) d.Issue, d.DrawDate, e.WuxingArchCode, e.AdjustModeCode,
       e.WxH, e.WxT, e.WxU, n1.Number AS D1, n2.Number AS D2, n3.Number AS D3
FROM dbo.LotteryDraw d
JOIN dbo.LottoD3DrawExt e ON e.LotteryId=d.LotteryId AND e.Issue=d.Issue
JOIN dbo.LotteryDrawNumber n1 ON n1.LotteryId=d.LotteryId AND n1.Issue=d.Issue AND n1.Seq=1 AND n1.BallType='R'
JOIN dbo.LotteryDrawNumber n2 ON n2.LotteryId=d.LotteryId AND n2.Issue=d.Issue AND n2.Seq=2 AND n2.BallType='R'
JOIN dbo.LotteryDrawNumber n3 ON n3.LotteryId=d.LotteryId AND n3.Issue=d.Issue AND n3.Seq=3 AND n3.BallType='R'
WHERE d.LotteryId=@lotteryId
ORDER BY d.DrawDate DESC, d.Issue DESC",
            new { lotteryId, take }, cancellationToken: ct))).ToList();
    }

    public async Task<LottoD3RunPredictionRow?> GetRunPredictionAsync(string code, string targetIssue,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<LottoD3RunPredictionRow>(new CommandDefinition(@"
SELECT TOP 1 r.RunId, a.ArchCode, adj.ModeCode,
       w.WxH, w.WxT, w.WxU,
       c.DigitH AS PrimaryH, c.DigitT AS PrimaryT, c.DigitU AS PrimaryU
FROM dbo.LottoD3AnalysisRun r
JOIN dbo.LottoD3ArchDecision a ON a.RunId=r.RunId
JOIN dbo.LottoD3AdjustDecision adj ON adj.RunId=r.RunId
JOIN dbo.LottoD3WuxingConfig w ON w.RunId=r.RunId AND w.RankNo=1
LEFT JOIN dbo.LottoD3Candidate c ON c.RunId=r.RunId AND c.IsPrimaryDirect=1
WHERE r.LotteryCode=@code AND r.TargetIssue=@issue AND r.Status IN ('PUBLISHED','SETTLED')
ORDER BY r.RunVersion DESC",
            new { code, issue = targetIssue }, cancellationToken: ct));
    }

    public async Task UpsertFormulaBacktestAsync(LottoD3BacktestMath.Row row, int lotteryId, long? runId,
        CancellationToken ct = default)
    {
        const string sql = @"
MERGE dbo.LottoD3FormulaBacktest AS t
USING (SELECT @LotteryId AS LotteryId, @Issue AS Issue) AS s
    ON t.LotteryId = s.LotteryId AND t.Issue = s.Issue
WHEN MATCHED THEN UPDATE SET
    RunId=@runId, PredictArch=@pArch, ActualArch=@aArch, PredictMode=@pMode, ActualMode=@aMode,
    WxConfigHit=@wxHit, DirectHit=@direct, GroupHit=@group, DetailJson=@detail
WHEN NOT MATCHED THEN INSERT
    (LotteryId, Issue, RunId, PredictArch, ActualArch, PredictMode, ActualMode, WxConfigHit, DirectHit, GroupHit, DetailJson)
VALUES
    (@LotteryId, @Issue, @runId, @pArch, @aArch, @pMode, @aMode, @wxHit, @direct, @group, @detail);";
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            lotteryId,
            issue = row.Issue,
            runId,
            pArch = row.PredictArch,
            aArch = row.ActualArch,
            pMode = row.PredictMode,
            aMode = row.ActualMode,
            wxHit = row.WxConfigHit,
            direct = row.DirectHit,
            group = row.GroupHit,
            detail = row.DetailJson
        }, cancellationToken: ct));
    }

    public async Task<List<LottoD3BacktestSummaryRow>> ListBacktestAsync(int lotteryId, int take,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return (await conn.QueryAsync<LottoD3BacktestSummaryRow>(new CommandDefinition(@"
SELECT TOP (@take) Issue, PredictArch, ActualArch, PredictMode, ActualMode,
       WxConfigHit, DirectHit, GroupHit, DetailJson
FROM dbo.LottoD3FormulaBacktest WHERE LotteryId=@lotteryId
ORDER BY Issue DESC",
            new { lotteryId, take }, cancellationToken: ct))).ToList();
    }

    public async Task<bool> UpdateDraftStatusAsync(long draftId, string status, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var n = await conn.ExecuteAsync(new CommandDefinition(@"
UPDATE dbo.LottoD3TicketDraft SET Status=@status, UpdatedAt=SYSDATETIME() WHERE DraftId=@draftId",
            new { draftId, status }, cancellationToken: ct));
        return n > 0;
    }

    public async Task<LottoD3TicketDraftRecord?> GetTicketDraftAsync(long draftId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<LottoD3TicketDraftRecord>(new CommandDefinition(@"
SELECT DraftId, RunId, LotteryCode, TargetIssue, Status, TotalBetCount, TotalAmount
FROM dbo.LottoD3TicketDraft WHERE DraftId=@draftId",
            new { draftId }, cancellationToken: ct));
    }

    public async Task<List<LottoD3DraftBetRow>> ListDraftBetsAsync(long draftId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return (await conn.QueryAsync<LottoD3DraftBetRow>(new CommandDefinition(@"
SELECT BetId, DraftId, Seq, PlayType, NumberCsv, Multiple, BetCount, Amount
FROM dbo.LottoD3TicketDraftBet WHERE DraftId=@draftId ORDER BY Seq, BetId",
            new { draftId }, cancellationToken: ct))).ToList();
    }

    /// <summary>清除无效 UserTicketId（0 或指向已删票），便于重新展开写票。</summary>
    public async Task<int> RepairExpandUserTicketLinksAsync(long draftId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return await conn.ExecuteAsync(new CommandDefinition(@"
UPDATE e SET UserTicketId = NULL
FROM dbo.LottoD3TicketDraftExpand e
LEFT JOIN dbo.LottoUserTicket t ON t.TicketId = e.UserTicketId
WHERE e.DraftId = @draftId
  AND (e.UserTicketId = 0 OR (e.UserTicketId IS NOT NULL AND t.TicketId IS NULL))",
            new { draftId }, cancellationToken: ct));
    }

    /// <summary>从草稿注单（单式直选）补齐缺失的 DraftExpand 行。</summary>
    public async Task<int> EnsureDraftExpandsFromBetsAsync(long draftId, CancellationToken ct = default)
    {
        var draft = await GetTicketDraftAsync(draftId, ct)
                    ?? throw new InvalidOperationException($"草稿 #{draftId} 不存在");

        var bets = await ListDraftBetsAsync(draftId, ct);
        if (bets.Count == 0) return 0;

        var existing = await ListDraftExpandsAsync(draftId, ct);
        var keys = new HashSet<string>(existing.Select(e =>
            ExpandKey(e.DigitH, e.DigitT, e.DigitU, e.Multiple)));

        var added = 0;
        await using var conn = await _factory.OpenAsync(ct);
        foreach (var bet in bets)
        {
            if (!LottoD3DirectNumber.TryParseCsv(bet.NumberCsv, out var h, out var t, out var u))
                continue;

            var multiple = bet.Multiple < 1 ? 1 : bet.Multiple;
            var key = ExpandKey(h, t, u, multiple);
            if (keys.Contains(key)) continue;

            var unitAmount = bet.BetCount > 0 ? bet.Amount / bet.BetCount : bet.Amount;
            await conn.ExecuteAsync(new CommandDefinition(@"
INSERT INTO dbo.LottoD3TicketDraftExpand
    (DraftId, BetId, LotteryCode, TargetIssue, PlayType, DigitH, DigitT, DigitU, Multiple, Amount)
VALUES
    (@draftId, @betId, @code, @issue, @playType, @h, @t, @u, @multiple, @amount)",
                new
                {
                    draftId,
                    betId = bet.BetId,
                    code = draft.LotteryCode,
                    issue = draft.TargetIssue,
                    playType = bet.PlayType,
                    h,
                    t,
                    u,
                    multiple,
                    amount = unitAmount
                }, cancellationToken: ct));
            keys.Add(key);
            added++;
        }

        return added;
    }

    private static string ExpandKey(int h, int t, int u, int multiple) => $"{h}:{t}:{u}:x{multiple}";

    public async Task<List<LottoD3ExpandRow>> ListExpandsByIssueAsync(string code, string issue,
        CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return (await conn.QueryAsync<LottoD3ExpandRow>(new CommandDefinition(@"
SELECT ExpandId, DraftId, LotteryCode, TargetIssue, PlayType, DigitH, DigitT, DigitU, Multiple, Amount, UserTicketId
FROM dbo.LottoD3TicketDraftExpand
WHERE LotteryCode=@code AND TargetIssue=@issue
ORDER BY ExpandId",
            new { code, issue }, cancellationToken: ct))).ToList();
    }

    public async Task<List<LottoD3ExpandRow>> ListDraftExpandsAsync(long draftId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        return (await conn.QueryAsync<LottoD3ExpandRow>(new CommandDefinition(@"
SELECT ExpandId, DraftId, LotteryCode, TargetIssue, PlayType, DigitH, DigitT, DigitU, Multiple, Amount, UserTicketId
FROM dbo.LottoD3TicketDraftExpand WHERE DraftId=@draftId ORDER BY ExpandId",
            new { draftId }, cancellationToken: ct))).ToList();
    }

    public async Task LinkExpandUserTicketAsync(long expandId, long userTicketId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.LottoD3TicketDraftExpand SET UserTicketId=@tid WHERE ExpandId=@eid",
            new { tid = userTicketId, eid = expandId }, cancellationToken: ct));
    }

    public async Task UpsertSettlementAsync(int lotteryId, string issue, string refType, long refId,
        string playType, string hitStatus, CancellationToken ct = default)
    {
        const string sql = @"
MERGE dbo.LottoD3Settlement AS t
USING (SELECT @refType AS RefType, @refId AS RefId, @lotteryId AS LotteryId, @issue AS Issue) AS s
    ON t.RefType=s.RefType AND t.RefId=s.RefId AND t.LotteryId=s.LotteryId AND t.Issue=s.Issue
WHEN MATCHED THEN UPDATE SET PlayType=@play, HitStatus=@hit, SettledAt=SYSDATETIME()
WHEN NOT MATCHED THEN INSERT (LotteryId, Issue, RefType, RefId, PlayType, HitStatus)
VALUES (@lotteryId, @issue, @refType, @refId, @play, @hit);";
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            lotteryId, issue, refType, refId, play = playType, hit = hitStatus
        }, cancellationToken: ct));
    }

    public async Task<LottoD3RunDetailDto?> GetRunDetailAsync(long runId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var run = await conn.QuerySingleOrDefaultAsync<LottoD3AnalysisRunRecord>(new CommandDefinition(@"
SELECT RunId, LotteryCode, LotteryId, TargetIssue, BasedOnIssue, RunVersion, Status, MethodCode, RecDate, Note
FROM dbo.LottoD3AnalysisRun WHERE RunId = @runId",
            new { runId }, cancellationToken: ct));
        if (run is null) return null;

        var arch = await conn.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT ArchCode, RecentSingleCount, RecentPairCount, Reason FROM dbo.LottoD3ArchDecision WHERE RunId=@runId",
            new { runId }, cancellationToken: ct));
        var core = await conn.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT CoreWuxing, InfluenceWuxing, ChainSlot0, ChainSlot1, ChainSlot2, ChainSlot3, ChainSlot4, Reason FROM dbo.LottoD3CoreWuxing WHERE RunId=@runId",
            new { runId }, cancellationToken: ct));
        var adj = await conn.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT ModeCode, RecentModeTrail, Reason FROM dbo.LottoD3AdjustDecision WHERE RunId=@runId",
            new { runId }, cancellationToken: ct));
        var cal = await conn.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition(@"
SELECT DrawDate, DayWuxing1, DayWuxing2, DayWuxing3, Gan, Zhi, GanWuxing, ZhiWuxing
FROM dbo.LottoD3IssueCalendar WHERE LotteryId=@lid AND Issue=@issue",
            new { lid = run.LotteryId, issue = run.TargetIssue }, cancellationToken: ct));

        var candidates = (await conn.QueryAsync<LottoD3CandidateRecord>(new CommandDefinition(@"
SELECT TOP 20 CandidateId, RunId, PlayType, DigitH, DigitT, DigitU, NumberKey, Score, IsPrimaryDirect, SignalDesc
FROM dbo.LottoD3Candidate WHERE RunId=@runId ORDER BY Score DESC",
            new { runId }, cancellationToken: ct))).ToList();

        var filterStats = await conn.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition(@"
SELECT COUNT(*) AS Total,
       SUM(CASE WHEN Passed=1 THEN 1 ELSE 0 END) AS Passed
FROM dbo.LottoD3FilterResult f
JOIN dbo.LottoD3Candidate c ON c.CandidateId=f.CandidateId
WHERE c.RunId=@runId",
            new { runId }, cancellationToken: ct));

        var draft = await conn.QuerySingleOrDefaultAsync<LottoD3TicketDraftRecord>(new CommandDefinition(@"
SELECT TOP 1 DraftId, RunId, LotteryCode, TargetIssue, Status, TotalBetCount, TotalAmount
FROM dbo.LottoD3TicketDraft WHERE RunId=@runId ORDER BY DraftId DESC",
            new { runId }, cancellationToken: ct));

        return new LottoD3RunDetailDto
        {
            Run = run,
            Calendar = cal,
            Arch = arch,
            Core = core,
            Adjust = adj,
            Candidates = candidates,
            FilterPassed = filterStats?.Passed is null ? null : (int?)filterStats.Passed,
            FilterTotal = filterStats?.Total is null ? null : (int?)filterStats.Total,
            Draft = draft
        };
    }
}

public sealed class LottoD3DrawExtHistoryRow
{
    public string Issue { get; set; } = "";
    public string WuxingArchCode { get; set; } = "";
    public string? AdjustModeCode { get; set; }
}

public sealed class LottoD3RunDetailDto
{
    public LottoD3AnalysisRunRecord Run { get; set; } = new();
    public object? Calendar { get; set; }
    public object? Arch { get; set; }
    public object? Core { get; set; }
    public object? Adjust { get; set; }
    public List<LottoD3CandidateRecord> Candidates { get; set; } = new();
    public int? FilterPassed { get; set; }
    public int? FilterTotal { get; set; }
    public LottoD3TicketDraftRecord? Draft { get; set; }
}

public sealed class LottoD3DigitPoolRow
{
    public long PoolId { get; set; }
    public long RunId { get; set; }
    public string PoolKind { get; set; } = "";
    public string DigitsCsv { get; set; } = "";
    public string? DanDigitsCsv { get; set; }
    public string? TuoDigitsCsv { get; set; }
    public int? ExpectedBetCount { get; set; }
}

public sealed class LottoD3DrawBacktestRow
{
    public string Issue { get; set; } = "";
    public DateTime DrawDate { get; set; }
    public string WuxingArchCode { get; set; } = "";
    public string? AdjustModeCode { get; set; }
    public string WxH { get; set; } = "";
    public string WxT { get; set; } = "";
    public string WxU { get; set; } = "";
    public byte D1 { get; set; }
    public byte D2 { get; set; }
    public byte D3 { get; set; }
}

public sealed class LottoD3RunPredictionRow
{
    public long RunId { get; set; }
    public string ArchCode { get; set; } = "";
    public string ModeCode { get; set; } = "";
    public string WxH { get; set; } = "";
    public string WxT { get; set; } = "";
    public string WxU { get; set; } = "";
    public int? PrimaryH { get; set; }
    public int? PrimaryT { get; set; }
    public int? PrimaryU { get; set; }
}

public sealed class LottoD3BacktestSummaryRow
{
    public string Issue { get; set; } = "";
    public string? PredictArch { get; set; }
    public string? ActualArch { get; set; }
    public string? PredictMode { get; set; }
    public string? ActualMode { get; set; }
    public bool? WxConfigHit { get; set; }
    public bool? DirectHit { get; set; }
    public bool? GroupHit { get; set; }
    public string? DetailJson { get; set; }
}

public sealed class LottoD3DraftBetRow
{
    public long BetId { get; set; }
    public long DraftId { get; set; }
    public int Seq { get; set; }
    public string PlayType { get; set; } = "";
    public string NumberCsv { get; set; } = "";
    public int Multiple { get; set; }
    public int BetCount { get; set; }
    public decimal Amount { get; set; }
}

public sealed class LottoD3ExpandRow
{
    public long ExpandId { get; set; }
    public long DraftId { get; set; }
    public string LotteryCode { get; set; } = "";
    public string TargetIssue { get; set; } = "";
    public string PlayType { get; set; } = "";
    public int DigitH { get; set; }
    public int DigitT { get; set; }
    public int DigitU { get; set; }
    public int Multiple { get; set; }
    public decimal Amount { get; set; }
    public long? UserTicketId { get; set; }
}

public sealed class LottoD3RunRequest
{
    public string Code { get; set; } = "";
    public string? TargetIssue { get; set; }
    public string? BasedOnIssue { get; set; }
    /// <summary>yyyy-MM-dd</summary>
    public string? RecDate { get; set; }
}