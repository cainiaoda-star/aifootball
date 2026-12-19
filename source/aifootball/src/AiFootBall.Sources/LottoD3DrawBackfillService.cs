using AiFootBall.Core.Models;
using AiFootBall.Core.Models.LottoD3;
using AiFootBall.Data;

namespace AiFootBall.Sources;

/// <summary>开奖入库后回填 LottoD3DrawExt（fc3d / pl3）并反推调节模式。</summary>
public sealed class LottoD3DrawBackfillService
{
    private readonly LottoD3Repository _d3;
    private readonly LotteryRepository _lottery;

    public LottoD3DrawBackfillService(LottoD3Repository d3, LotteryRepository lottery)
    {
        _d3 = d3;
        _lottery = lottery;
    }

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
            if (!TryGetDirectTriple(d, out var h, out var t, out var u)) continue;
            var snap = BuildSnapshot(d.DrawDate, h, t, u);
            var recentModes = hist.Where(h => h.Issue != d.Issue).Select(h => h.AdjustModeCode).ToList();
            var inferred = LottoD3ModeInference.Infer(d.DrawDate, snap.WxH, snap.WxT, snap.WxU, recentModes);
            await _d3.UpsertDrawExtAsync(lt.LotteryId, d.Issue, snap, inferred.ModeCode, inferred.MicroAdjCode, ct);
            n++;
        }
        return n;
    }

    /// <summary>历史开奖全量或限量重算 DrawExt（含五行反推字段，需已执行 db/26 迁移）。</summary>
    public async Task<int> RebackfillHistoricalAsync(string code, int take = 0, CancellationToken ct = default)
    {
        code = LottoCodes.Normalize(code);
        if (!Supports(code)) return 0;
        var lt = await _lottery.GetLotteryTypeAsync(code, ct)
                 ?? throw new InvalidOperationException("彩种不存在");
        if (!await _d3.SchemaReadyAsync(ct)) return 0;
        if (!await _d3.DrawExtReverseColumnsReadyAsync(ct))
            throw new InvalidOperationException(
                "LottoD3DrawExt 反推列未就绪，请先执行 db/26_lotto_d3_draw_ext_reverse.sql、db/27_lotto_d3_draw_ext_form_ganzhi.sql（可选 db/28_lotto_d3_draw_ext_rank_path.sql）");

        var draws = await _lottery.GetDrawsAsync(code, take, ct: ct);
        var hist = await _d3.GetRecentDrawExtAsync(lt.LotteryId, Math.Min(draws.Count + 4, 500), ct);
        var n = 0;
        foreach (var d in draws.OrderBy(x => x.DrawDate).ThenBy(x => x.Issue))
        {
            if (!TryGetDirectTriple(d, out var h, out var t, out var u)) continue;
            var snap = BuildSnapshot(d.DrawDate, h, t, u);
            var recentModes = hist.Where(h => string.CompareOrdinal(h.Issue, d.Issue) < 0)
                .OrderByDescending(h => h.Issue)
                .Take(12)
                .Select(h => h.AdjustModeCode)
                .ToList();
            var inferred = LottoD3ModeInference.Infer(d.DrawDate, snap.WxH, snap.WxT, snap.WxU, recentModes);
            await _d3.UpsertDrawExtAsync(lt.LotteryId, d.Issue, snap, inferred.ModeCode, inferred.MicroAdjCode, ct);
            n++;
        }
        return n;
    }

    private static LottoD3DrawMetrics.DrawExtSnapshot BuildSnapshot(DateOnly drawDate, int h, int t, int u) =>
        LottoD3DrawMetrics.FromDigitsWithDayCore(h, t, u, drawDate);

    /// <summary>福彩3D/排三直选三位：取 Reds 或 LotteryDrawNumber 前 3 个红球序。</summary>
    internal static bool TryGetDirectTriple(LotteryDrawRecord d, out int h, out int t, out int u)
    {
        h = t = u = 0;
        if (d.Reds.Count >= 3)
        {
            h = d.Reds[0];
            t = d.Reds[1];
            u = d.Reds[2];
            return true;
        }
        return false;
    }
}