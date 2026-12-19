namespace AiFootBall.Core.Models.LottoD3;

public static class LottoD3SetHitMath
{
    public static bool SixPoolCoversDraw(IReadOnlySet<int> pool, int d1, int d2, int d3) =>
        pool.Contains(d1) && pool.Contains(d2) && pool.Contains(d3);

    public static HashSet<int> ParsePoolDigits(string digitsCsv)
    {
        var set = new HashSet<int>();
        foreach (var part in digitsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out var d) && d is >= 0 and <= 9)
                set.Add(d);
        }

        return set;
    }

    public static bool TopNDirectHit(
        IReadOnlyList<(int H, int T, int U, decimal Score, bool Primary, bool FilterPassed)> candidates,
        int n,
        int d1,
        int d2,
        int d3)
    {
        var take = Math.Min(n, candidates.Count);
        for (var i = 0; i < take; i++)
        {
            var c = candidates[i];
            if (c.H == d1 && c.T == d2 && c.U == d3) return true;
        }

        return false;
    }

    public static bool TopNGroupHit(
        IReadOnlyList<(int H, int T, int U, decimal Score, bool Primary, bool FilterPassed)> candidates,
        int n,
        int d1,
        int d2,
        int d3)
    {
        var gk = LottoD3WuxingMath.GroupKey(d1, d2, d3);
        var take = Math.Min(n, candidates.Count);
        for (var i = 0; i < take; i++)
        {
            var c = candidates[i];
            if (LottoD3WuxingMath.GroupKey(c.H, c.T, c.U) == gk) return true;
        }

        return false;
    }

    public static bool DrawInExpandedWx(char wxH, char wxT, char wxU, int d1, int d2, int d3)
    {
        var hs = LottoD3WuxingMath.DigitsForWuxing(wxH).ToHashSet();
        var ts = LottoD3WuxingMath.DigitsForWuxing(wxT).ToHashSet();
        var us = LottoD3WuxingMath.DigitsForWuxing(wxU).ToHashSet();
        return hs.Contains(d1) && ts.Contains(d2) && us.Contains(d3);
    }

    public static double RandomPoolCoverRate(int poolSize) =>
        Math.Pow(poolSize / 10.0, 3) * 100.0;

    public static double RandomTopNDirectRate(int n) => Math.Min(n, 1000) / 10.0;
}