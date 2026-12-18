using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

/// <summary>开奖入库后回填 LottoD3DrawExt（fc3d / pl3）并反推调节模式。</summary>
public sealed class LottoD3DrawBackfillService
{
    private readonly LottoD3Repository _d3;

    public LottoD3DrawBackfillService(LottoD3Repository d3) => _d3 = d3;

    public static bool Supports(string code) =>
        LottoCodes.IsDigitGame(code) && code is LottoCodes.Fc3d or LottoCodes.Pl3;

    public async Task<int> BackfillAfterUpsertAsync(LotteryTypeInfo lt, IReadOnlyList<LotteryDrawRecord> draws,
        CancellationToken ct = default)
    {
        if (!Supports(lt.Code)) return 0;
        if (!await _d3.SchemaReadyAsync(ct)) return 0;

        var hist = await _d3.GetRecentDrawExtAsync(lt.LotteryId, 12, ct);
        var n = 0;
        foreach (var d in draws)
        {
            if (d.Reds.Count != 3) continue;
            var snap = LottoD3DrawMetrics.FromDigits(d.Reds[0], d.Reds[1], d.Reds[2]);
            var recentModes = hist.Where(h => h.Issue != d.Issue).Select(h => h.AdjustModeCode).ToList();
            var inferred = LottoD3ModeInference.Infer(d.DrawDate, snap.WxH, snap.WxT, snap.WxU, recentModes);
            await _d3.UpsertDrawExtAsync(lt.LotteryId, d.Issue, snap, inferred.ModeCode, inferred.MicroAdjCode, ct);
            n++;
        }
        return n;
    }
}