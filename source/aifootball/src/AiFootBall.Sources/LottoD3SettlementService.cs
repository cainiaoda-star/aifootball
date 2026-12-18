using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

public sealed class LottoD3SettlementBatchResult
{
    public int ExpandSettled { get; init; }
    public int RecommendationSettled { get; init; }
}

public sealed class LottoD3SettlementService
{
    private readonly LotteryRepository _lottery;
    private readonly LottoD3Repository _d3;
    private readonly LottoRecommendationRepository _rec;

    public LottoD3SettlementService(LotteryRepository lottery, LottoD3Repository d3, LottoRecommendationRepository rec)
    {
        _lottery = lottery;
        _d3 = d3;
        _rec = rec;
    }

    public async Task<LottoD3SettlementBatchResult> SettleIssueAsync(string code, string issue,
        CancellationToken ct = default)
    {
        code = LottoCodes.Normalize(code);
        if (!await _d3.SchemaReadyAsync(ct))
            throw new InvalidOperationException("LottoD3 表未就绪");

        var lt = await _lottery.GetLotteryTypeAsync(code, ct)
                 ?? throw new InvalidOperationException("彩种不存在");
        var draws = await _lottery.GetDrawsAsync(code, take: 30, ct: ct);
        var draw = draws.FirstOrDefault(d => d.Issue == issue)
                   ?? throw new InvalidOperationException($"未找到开奖期 {issue}");

        if (draw.Reds.Count < 3) throw new InvalidOperationException("开奖号不完整");

        var expandCount = 0;
        foreach (var e in await _d3.ListExpandsByIssueAsync(code, issue, ct))
        {
            var grade = LottoHitMath.Mark(e.PlayType, [e.DigitH, e.DigitT, e.DigitU], [], draw.Reds, [], code);
            await _d3.UpsertSettlementAsync(lt.LotteryId, issue, "DRAFT_EXPAND", e.ExpandId, e.PlayType,
                grade.Status.ToString(), ct);
            expandCount++;
        }

        var recCount = 0;
        foreach (var r in await _rec.GetByCodeAsync(code, issue, ct))
        {
            var reds = ParseReds(r.RedNumbers);
            if (reds.Count < 3) continue;
            var grade = LottoHitMath.Mark(r.PlayType, reds, [], draw.Reds, [], code);
            await _d3.UpsertSettlementAsync(lt.LotteryId, issue, "RECOMMENDATION", r.RecId, r.PlayType,
                grade.Status.ToString(), ct);
            recCount++;
        }

        var run = await _d3.GetRunAsync(code, issue, ct: ct);
        if (run is not null)
            await _d3.UpdateRunStatusAsync(run.RunId, LottoD3RunStatus.Settled, ct);

        return new LottoD3SettlementBatchResult { ExpandSettled = expandCount, RecommendationSettled = recCount };
    }

    private static List<int> ParseReds(string csv) =>
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s.Trim())).ToList();
}