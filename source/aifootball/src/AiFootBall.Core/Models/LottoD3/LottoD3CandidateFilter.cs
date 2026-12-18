namespace AiFootBall.Core.Models.LottoD3;

/// <summary>默认稳健过滤器（合值/跨度，P0 最小实现）。</summary>
public static class LottoD3CandidateFilter
{
    public sealed record Profile(byte? SumMin, byte? SumMax, byte? SpanMin, byte? SpanMax);

    public static Profile DefaultRobust { get; } = new(6, 21, 2, 8);

    public static bool Passes(int h, int t, int u, Profile? profile = null)
    {
        var p = profile ?? DefaultRobust;
        var sum = h + t + u;
        var span = Math.Max(h, Math.Max(t, u)) - Math.Min(h, Math.Min(t, u));
        if (p.SumMin is not null && sum < p.SumMin) return false;
        if (p.SumMax is not null && sum > p.SumMax) return false;
        if (p.SpanMin is not null && span < p.SpanMin) return false;
        if (p.SpanMax is not null && span > p.SpanMax) return false;
        return true;
    }
}