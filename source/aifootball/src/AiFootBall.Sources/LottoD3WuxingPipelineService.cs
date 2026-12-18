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
}

/// <summary>五行组号最小闭环：跑次 → 候选 → 推荐 → 出票草稿。</summary>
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
            throw new InvalidOperationException("LottoD3 表未就绪，请先执行 25_lotto_d3_schema.sql / 启动迁移。");

        var lt = await _lottery.GetLotteryTypeAsync(code, ct)
                 ?? throw new InvalidOperationException($"彩种 {code} 不存在");

        var draws = await _lottery.GetDrawsAsync(code, take: 30, ct: ct);
        var baseIssue = basedOnIssue?.Trim();
        if (string.IsNullOrWhiteSpace(baseIssue) && draws.Count > 0)
            baseIssue = draws[0].Issue;

        var day = recDate ?? DateOnly.FromDateTime(DateTime.Now);
        var dayWx = LottoD3WuxingMath.DayTailWuxing(day.Day);
        // P1 万年历：暂以日尾五行为核心，影响元取相生下一位
        var core = dayWx;
        var chain = LottoD3WuxingMath.BuildShengChain(core);
        var influence = chain[1];
        var mode = LottoD3AdjustModes.DirectCtrl;
        var (wxH, wxT, wxU, formulaRef) = LottoD3WuxingMath.PickFormulaTriple(core, influence, mode, chain);
        var arch = LottoD3ArchCodes.Single;

        var expanded = LottoD3WuxingMath.ExpandDirect(wxH, wxT, wxU, maxCount: 256);
        var scored = expanded
            .Where(x => LottoD3CandidateFilter.Passes(x.H, x.T, x.U))
            .Select((x, i) => (x.H, x.T, x.U, Score: (decimal)(100 - i), Primary: false))
            .ToList();
        if (scored.Count == 0)
            scored = expanded.Take(1).Select(x => (x.H, x.T, x.U, Score: 50m, Primary: false)).ToList();
        scored[0] = scored[0] with { Primary = true, Score = scored[0].Score + 10 };

        var run = new LottoD3AnalysisRunRecord
        {
            LotteryCode = code,
            LotteryId = lt.LotteryId,
            TargetIssue = issue,
            BasedOnIssue = baseIssue,
            RecDate = day.ToDateTime(TimeOnly.MinValue),
            Status = LottoD3RunStatus.Draft,
            Note = $"核心={core} 模式={mode} 公式={formulaRef}"
        };

        var runId = await _d3.InsertAnalysisRunAsync(run, ct);
        await _d3.SavePipelineSkeletonAsync(runId, arch, core, influence, chain, mode, wxH, wxT, wxU, formulaRef,
            scored, ct);

        var primary = scored.First(x => x.Primary);
        var plan = new LottoPlanSet
        {
            LotteryCode = code,
            LotteryName = LottoCodes.DisplayName(code),
            TargetIssue = issue,
            BasedOnIssue = baseIssue,
            RecDate = day,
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
                    SignalDesc = $"五行 {wxH}{wxT}{wxU} {formulaRef} [{LottoD3MethodCodes.WuxingPdfV1}]"
                }
            ]
        };
        await _rec.ReplacePlanAsync(plan, ct);
        await _d3.UpdateRunStatusAsync(runId, LottoD3RunStatus.Published, ct);

        var draft = await _d3.CreateTicketDraftFromPrimaryAsync(runId, code, issue, primary.H, primary.T, primary.U, ct);

        return new LottoD3PipelineResult
        {
            RunId = runId,
            DraftId = draft.DraftId,
            CandidateCount = scored.Count,
            PublishedPickCount = plan.Picks.Count,
            Summary = $"已发布主推 {primary.H:D2}{primary.T:D2}{primary.U:D2}，草稿 #{draft.DraftId}"
        };
    }
}