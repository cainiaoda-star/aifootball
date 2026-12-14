namespace AiFootBall.Core.Models;

/// <summary>
/// 北单历史让球结果频率（直接来自 FbBdHistory 完场样本，不是回测阈值旁注）。
/// </summary>
public sealed class BdHistoryPriorBucket
{
    public decimal Handicap { get; init; }
    public int Win { get; init; }
    public int Draw { get; init; }
    public int Loss { get; init; }
    public int N => Win + Draw + Loss;
    public (decimal Win, decimal Draw, decimal Loss)? Probs
    {
        get
        {
            if (N <= 0) return null;
            return (Win / (decimal)N, Draw / (decimal)N, Loss / (decimal)N);
        }
    }
}

/// <summary>按让球数查找历史先验。</summary>
public sealed class BdHistoryPriorTable
{
    private readonly Dictionary<decimal, BdHistoryPriorBucket> _byHcp;

    public BdHistoryPriorTable(IEnumerable<BdHistoryPriorBucket> buckets)
    {
        _byHcp = buckets
            .Where(b => b.N > 0)
            .GroupBy(b => decimal.Round(b.Handicap, 2))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.N).First());
        SampleCount = _byHcp.Values.Sum(b => b.N);
    }

    public int SampleCount { get; }
    public int BucketCount => _byHcp.Count;

    public bool TryGet(decimal handicap, out BdHistoryPriorBucket bucket)
        => _byHcp.TryGetValue(decimal.Round(handicap, 2), out bucket!);
}

public static class BdHistoryPriorMath
{
    /// <summary>
    /// 把历史频率并入欧赔反推概率。weight∈[0,1]；历史样本不足时返回 oddsOnly。
    /// </summary>
    public static (decimal Win, decimal Draw, decimal Loss) Blend(
        (decimal Win, decimal Draw, decimal Loss) oddsOnly,
        BdHistoryPriorBucket hist,
        decimal weight,
        int minSamples)
    {
        if (hist.N < minSamples || hist.Probs is not { } hp)
            return oddsOnly;
        var w = Math.Clamp(weight, 0m, 1m);
        var win = (1 - w) * oddsOnly.Win + w * hp.Win;
        var draw = (1 - w) * oddsOnly.Draw + w * hp.Draw;
        var loss = (1 - w) * oddsOnly.Loss + w * hp.Loss;
        var sum = win + draw + loss;
        if (sum <= 0) return oddsOnly;
        return (win / sum, draw / sum, loss / sum);
    }

    /// <summary>由完场比分+让球数累计桶（去重键由调用方保证）。</summary>
    public static List<BdHistoryPriorBucket> Aggregate(
        IEnumerable<(decimal Handicap, int HomeScore, int AwayScore)> rows)
    {
        var map = new Dictionary<decimal, (int W, int D, int L)>();
        foreach (var (hcp, home, away) in rows)
        {
            var key = decimal.Round(hcp, 2);
            var code = BdSpfSettlement.Result(home, away, hcp);
            map.TryGetValue(key, out var c);
            map[key] = code switch
            {
                '3' => (c.W + 1, c.D, c.L),
                '1' => (c.W, c.D + 1, c.L),
                _ => (c.W, c.D, c.L + 1)
            };
        }
        return map.Select(kv => new BdHistoryPriorBucket
        {
            Handicap = kv.Key,
            Win = kv.Value.W,
            Draw = kv.Value.D,
            Loss = kv.Value.L
        }).OrderBy(b => b.Handicap).ToList();
    }
}
