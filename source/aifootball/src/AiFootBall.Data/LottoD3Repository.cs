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

public sealed class LottoD3RunRequest
{
    public string Code { get; set; } = "";
    public string? TargetIssue { get; set; }
    public string? BasedOnIssue { get; set; }
    /// <summary>yyyy-MM-dd</summary>
    public string? RecDate { get; set; }
}