namespace AiFootBall.Core.Models;

public static class BdPayout
{
    public const decimal ReturnRate = 0.65m;
    private const decimal StakePerBet = 2m;

    public static decimal PrizePerBet(decimal spProduct, int multiple, bool singleLegParlay = true)
    {
        var mult = Math.Max(1, multiple);
        var prize = Tax(StakePerBet * spProduct * ReturnRate * mult);
        if (singleLegParlay && prize < StakePerBet * mult)
            return StakePerBet * mult;
        return prize;
    }

    public static decimal CalculatePrize(
        IReadOnlyList<(bool hit, decimal? odds)> legs,
        string? passType,
        int multiple)
    {
        if (legs.Count == 0) return 0;
        var mult = Math.Max(1, multiple);
        var sizes = PurchaseSettleMath.ParsePassSizes(passType, legs.Count);
        if (sizes.Count == 0)
        {
            if (legs.All(l => l.hit) && legs.Count == 1 && legs[0].odds is > 0)
                return PrizePerBet(legs[0].odds!.Value, mult, singleLegParlay: true);
            return 0;
        }

        decimal total = 0;
        var n = legs.Count;
        var idxs = Enumerable.Range(0, n).ToArray();
        foreach (var size in sizes)
        {
            if (size <= 0 || size > n) continue;
            foreach (var combo in Combinations(idxs, size))
            {
                decimal prod = 1;
                var ok = true;
                foreach (var i in combo)
                {
                    if (!legs[i].hit || legs[i].odds is null or <= 0) { ok = false; break; }
                    prod *= legs[i].odds!.Value;
                }
                if (!ok) continue;
                total += PrizePerBet(prod, mult, singleLegParlay: size == 1);
            }
        }
        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal Tax(decimal prize) =>
        prize > 10000m
            ? Math.Round(prize * 0.8m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(prize, 2, MidpointRounding.AwayFromZero);

    private static IEnumerable<int[]> Combinations(int[] items, int k)
    {
        var n = items.Length;
        if (k <= 0 || k > n) yield break;
        var buf = new int[k];
        foreach (var c in Comb(0, 0))
            yield return c;

        IEnumerable<int[]> Comb(int start, int depth)
        {
            if (depth == k)
            {
                yield return (int[])buf.Clone();
                yield break;
            }
            for (var i = start; i <= n - (k - depth); i++)
            {
                buf[depth] = items[i];
                foreach (var c in Comb(i + 1, depth + 1))
                    yield return c;
            }
        }
    }
}