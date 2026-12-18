using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

public sealed class LottoD3PipelineResult
{
    public long RunId { get; init; }
    public long DraftId { get; init; }
    public int CandidateCount { get; init; }
    public int PublishedPickCount { get; init; }
    public string Summary { get; init; } = "";
    public object? Calendar { get; init; }
    public object? Arch { get; init; }
    public object? Mode { get; init; }
}

/// <summary>五行组号：日历 → 历史判定 → 候选过滤落库 → 推荐 → 出票草稿。</summary>
public sealed class LottoD3WuxingPipelineService
{
    private readonly LotteryRepository _lottery;
    private readonly LottoD3Repository _d3;
    private readonly LottoRecommendationRepository _rec;

    public LottoD3WuxingPipelineService(LotteryRepository lottery, LottoD3Repository d3,
        LottoRecommendationRepository rec)
    {
        _lottery = lottery;
        _d3 = d3;
        _rec = rec;
    }

    public LottoD3PipelinePlanner.Plan PreviewPlan(DateOnly drawDate,
        IReadOnlyList<string> recentArch,
        IReadOnlyList<string?> recentModes,
        LottoD3FilterProfileDto? profile) =>
        LottoD3PipelinePlanner.Build(drawDate, recentArch, recentModes, profile);

    public async Task<LottoD3PipelineResult> RunAndPublishAsync(
        string lotteryCode,
        string targetIssue,
        string? basedOnIssue,
        DateOnly? recDate,
        CancellationToken ct = default)
    {
        var code = LottoCodes.Normalize(lotteryCode);
        if (code is not (LottoCodes.Fc3d or LottoCodes.Pl3))
            throw new InvalidOperationException("仅支持 fc3d / pl3");

        if (!LottoIssue.TryNormalizeUserIssue(targetIssue, out var issue, out var err))
            throw new InvalidOperationException(err);

        if (!await _d3.SchemaReadyAsync(ct))
            throw new InvalidOperationException("LottoD3 表未就绪，请先执行 25_lotto_d3_schema/seed 或启动 API 迁移。");

        var lt = await _lottery.GetLotteryTypeAsync(code, ct)
                 ?? throw new InvalidOperationException($"彩种 {code} 不存在");

        var hist = await _d3.GetRecentDrawExtAsync(lt.LotteryId, 12, ct);
        var recentArch = hist.Select(h => h.WuxingArchCode).ToList();
        var recentModes = hist.Select(h => h.AdjustModeCode).ToList();

        var day = recDate ?? DateOnly.FromDateTime(DateTime.Now);
        var filterProfile = await _d3.GetActiveFilterProfileAsync(ct: ct);
        var plan = LottoD3PipelinePlanner.Build(day, recentArch, recentModes, filterProfile);

        await _d3.UpsertIssueCalendarAsync(lt.LotteryId, issue, plan.Calendar, ct);

        var baseIssue = basedOnIssue?.Trim();
        if (string.IsNullOrWhiteSpace(baseIssue) && hist.Count > 0)
            baseIssue = hist[0].Issue;

        var run = new LottoD3AnalysisRunRecord
        {
            LotteryCode = code,
            LotteryId = lt.LotteryId,
            TargetIssue = issue,
            BasedOnIssue = baseIssue,
            RecDate = day.ToDateTime(TimeOnly.MinValue),
            Status = LottoD3RunStatus.Draft,
            Note = $"核={plan.Core.CoreWuxing} 模式={plan.Mode.ModeCode} {plan.FormulaRef} · {plan.Core.Reason}"
        };

        var runId = await _d3.InsertAnalysisRunAsync(run, ct);
        await _d3.SavePipelineAsync(runId, plan, filterProfile, ct);

        if (plan.Candidates.Count == 0)
            throw new InvalidOperationException("过滤后无候选，请放宽 FilterProfile");
        var primary = plan.Candidates.First(x => x.Primary);

        var planDay = DateOnly.FromDateTime(run.RecDate);
        var planSet = new LottoPlanSet
        {
            LotteryCode = code,
            LotteryName = LottoCodes.DisplayName(code),
            TargetIssue = issue,
            BasedOnIssue = baseIssue,
            RecDate = planDay,
            Summary = run.Note ?? "",
            Picks =
            [
                new LottoPick
                {
                    RankNo = 1,
                    IsPrimary = true,
                    PlayType = "直选",
                    Reds = [primary.H, primary.T, primary.U],
                    Score = primary.Score,
                    SignalDesc =
                        $"五行 {plan.WxH}{plan.WxT}{plan.WxU} {plan.FormulaRef} [{LottoD3MethodCodes.WuxingPdfV1}] {plan.Arch.ArchCode}/{plan.Mode.ModeCode}"
                }
            ]
        };
        await _rec.ReplacePlanAsync(planSet, ct);
        await _d3.UpdateRunStatusAsync(runId, LottoD3RunStatus.Published, ct);

        var draft = await _d3.CreateTicketDraftFromPrimaryAsync(runId, code, issue, primary.H, primary.T, primary.U, ct);

        return new LottoD3PipelineResult
        {
            RunId = runId,
            DraftId = draft.DraftId,
            CandidateCount = plan.Candidates.Count,
            PublishedPickCount = planSet.Picks.Count,
            Summary = $"已发布主推 {primary.H:D2}{primary.T:D2}{primary.U:D2}，草稿 #{draft.DraftId}",
            Calendar = new
            {
                plan.Calendar.DrawDate,
                plan.Calendar.Gan,
                plan.Calendar.Zhi,
                plan.Calendar.DayWuxing1,
                plan.Calendar.DayWuxing2,
                plan.Calendar.DayWuxing3
            },
            Arch = plan.Arch,
            Mode = plan.Mode
        };
    }
}