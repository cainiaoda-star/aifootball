using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

public sealed class LottoD3BacktestBatchResult
{
    public int Processed { get; init; }
    public int WithPublishedRun { get; init; }
    public int DirectHits { get; init; }
    public int WxHits { get; init; }
}

public sealed class LottoD3BacktestService
{
    private readonly LotteryRepository _lottery;
    private readonly LottoD3Repository _d3;

    public LottoD3BacktestService(LotteryRepository lottery, LottoD3Repository d3)
    {
        _lottery = lottery;
        _d3 = d3;
    }

    public async Task<LottoD3BacktestBatchResult> RunBatchAsync(string code, int take = 30,
        CancellationToken ct = default)
    {
        code = LottoCodes.Normalize(code);
        var lt = await _lottery.GetLotteryTypeAsync(code, ct)
                 ?? throw new InvalidOperationException("彩种不存在");
        if (!await _d3.SchemaReadyAsync(ct))
            throw new InvalidOperationException("LottoD3 表未就绪");

        var draws = await _d3.ListDrawsForBacktestAsync(lt.LotteryId, take, ct);
        var withRun = 0;
        var direct = 0;
        var wx = 0;
        foreach (var d in draws)
        {
            var pred = await _d3.GetRunPredictionAsync(code, d.Issue, ct);
            if (pred is null) continue;
            withRun++;
            var row = LottoD3BacktestMath.Compare(
                d.Issue,
                pred.ArchCode,
                pred.ModeCode,
                pred.WxH[0], pred.WxT[0], pred.WxU[0],
                d.WuxingArchCode,
                d.AdjustModeCode,
                d.WxH[0], d.WxT[0], d.WxU[0],
                d.D1, d.D2, d.D3,
                pred.PrimaryH ?? 0, pred.PrimaryT ?? 0, pred.PrimaryU ?? 0);
            await _d3.UpsertFormulaBacktestAsync(row, lt.LotteryId, pred.RunId, ct);
            if (row.DirectHit) direct++;
            if (row.WxConfigHit) wx++;
        }

        return new LottoD3BacktestBatchResult
        {
            Processed = draws.Count,
            WithPublishedRun = withRun,
            DirectHits = direct,
            WxHits = wx
        };
    }
}