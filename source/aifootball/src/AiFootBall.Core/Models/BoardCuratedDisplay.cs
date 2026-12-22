namespace AiFootBall.Core.Models;

public static class BoardCuratedDisplay
{
    public const int MaxCuratedPicks = 4;
    public const decimal OddsDriftRelativeThreshold = 0.10m;
    public const decimal BdModelMarketHardBlockPp = 15m;
    public const decimal BdModelMarketPreferMaxPp = 5m;

    private static readonly string[] CuratedLeagueTokens =
    {
        "\u65e5\u804c", "J\u8054\u8d5b", "J1", "J2", "\u65e5\u8054",
        "\u97e9\u804c", "K\u8054\u8d5b", "K1", "K2",
        "\u8377\u4e59", "\u610f\u4e59", "\u82f1\u7532", "\u8461\u7532", "\u745e\u58eb\u7532"
    };

    private static readonly HashSet<decimal> AllowedBdHandicaps = new() { 0m, -1m, 1m };

    public static bool IsCuratedLeagueBlocked(string? leagueName)
    {
        if (string.IsNullOrWhiteSpace(leagueName)) return false;
        if (NoParlayLeagues.IsExcluded(leagueName)) return true;
        var lg = leagueName.Trim();
        foreach (var token in CuratedLeagueTokens)
        {
            if (lg.Equals(token, StringComparison.OrdinalIgnoreCase)) return true;
            if (lg.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static decimal OddsDriftBasis(MilkCuratedInput item)
        => item.FirstSnapshotOdds is > 0m ? item.FirstSnapshotOdds.Value : item.BoardOdds;

    public static bool IsOddsDriftFirstVsLatest(MilkCuratedInput item)
    {
        if (item.LatestSnapshotOdds is not decimal latest || latest <= 0) return false;
        var basis = OddsDriftBasis(item);
        if (basis <= 0) return false;
        var rel = Math.Abs(latest - basis) / basis;
        return rel >= OddsDriftRelativeThreshold;
    }

    public static string FormatOddsDriftReason(MilkCuratedInput item)
    {
        var basis = OddsDriftBasis(item);
        var latest = item.LatestSnapshotOdds ?? 0m;
        return $"odds-drift:first={item.FirstSnapshotOdds?.ToString("0.##") ?? "null"},board={item.BoardOdds:0.##},latest={latest:0.##},basis={basis:0.##}";
    }

    public static decimal? ModelMarketGapPp(decimal? modelPct, decimal? marketPct)
    {
        if (modelPct is not decimal m || marketPct is not decimal mk) return null;
        return m - mk;
    }

    public static bool IsBdHandicapAllowed(decimal? handicap)
    {
        if (handicap is not decimal h) return false;
        if (Math.Abs(h) >= 2m) return false;
        var rounded = Math.Round(h, 0, MidpointRounding.AwayFromZero);
        return AllowedBdHandicaps.Contains(rounded);
    }

    public static string BdHandicapSideLabel(decimal? handicap, char? handicapSide, string? handicapSideName)
    {
        if (handicap is decimal hh && Math.Round(hh, 0, MidpointRounding.AwayFromZero) == 0m && handicapSide == '1')
            return "\u5e73\u5c40";
        if (!string.IsNullOrWhiteSpace(handicapSideName)) return handicapSideName;
        return handicapSide switch
        {
            '3' => "\u8ba9\u80dc",
            '1' => "\u8ba9\u5e73",
            '0' => "\u8ba9\u8d1f",
            _ => ""
        };
    }

    public static CuratedFilterResult<MilkPick> FilterMilkPicks(IReadOnlyList<MilkPick> source, IReadOnlyList<MilkCuratedInput>? inputs = null)
    {
        inputs ??= source.Select(p => FromMilkPick(p)).ToList();
        var filtered = FilterMilk(inputs);
        var shown = MapMilkPicks(filtered.Shown, inputs, source);
        var excluded = filtered.Excluded.Select(e => MapExcluded(e, inputs, source)).ToList();
        return new CuratedFilterResult<MilkPick>(shown, excluded);
    }

    private static List<MilkPick> MapMilkPicks(IReadOnlyList<MilkCuratedInput> keys, IReadOnlyList<MilkCuratedInput> inputs, IReadOnlyList<MilkPick> source)
    {
        var shown = new List<MilkPick>(keys.Count);
        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            for (var j = 0; j < inputs.Count; j++)
            {
                if (inputs[j] != key) continue;
                shown.Add(source[j]);
                break;
            }
        }
        return shown;
    }

    private static CuratedExcluded<MilkPick> MapExcluded(CuratedExcluded<MilkCuratedInput> e, IReadOnlyList<MilkCuratedInput> inputs, IReadOnlyList<MilkPick> source)
    {
        var idx = -1;
        for (var j = 0; j < inputs.Count; j++)
        {
            if (inputs[j] != e.Item) continue;
            idx = j;
            break;
        }
        var pick = idx >= 0 ? source[idx] : source[0];
        return new CuratedExcluded<MilkPick>(pick, e.ReasonCode, e.Reason);
    }

    public static CuratedFilterResult<MilkCuratedInput> FilterMilk(IReadOnlyList<MilkCuratedInput> source)
    {
        var shown = new List<MilkCuratedInput>();
        var excluded = new List<CuratedExcluded<MilkCuratedInput>>();
        var candidates = new List<(MilkCuratedInput Item, decimal Score)>();

        foreach (var item in source)
        {
            if (item.Voided) { excluded.Add(Exclude(item, "voided", "voided")); continue; }
            if (!item.JcSpfBooked)
            { excluded.Add(Exclude(item, "no-spf", "no-spf")); continue; }
            if (!string.Equals(item.PlayType, JcPlayTypes.Jq, StringComparison.OrdinalIgnoreCase))
            { excluded.Add(Exclude(item, "play-type", "jq-only")); continue; }
            if (item.ModelOverconfident)
            { excluded.Add(Exclude(item, "overconfident", "model-overconfident")); continue; }
            if (IsCuratedLeagueBlocked(item.LeagueName))
            { excluded.Add(Exclude(item, "league", "league-blocked")); continue; }
            if (IsOddsDriftFirstVsLatest(item))
            { excluded.Add(Exclude(item, "odds-drift", FormatOddsDriftReason(item))); continue; }

            candidates.Add((item, item.ModelProbability));
        }

        foreach (var c in candidates.OrderByDescending(x => x.Score))
        {
            if (shown.Count >= MaxCuratedPicks) { excluded.Add(Exclude(c.Item, "cap", "cap")); continue; }
            shown.Add(c.Item);
        }

        return new CuratedFilterResult<MilkCuratedInput>(shown, excluded);
    }

    /// <summary>
    /// 北单精选模型−市场分层：0 = 双概率齐全且差值 ≤+5pp；1 = (+5pp, +15pp) 或缺双概率无法算差值。
    /// 缺概率场次与 &gt;+5pp 同属第二档，排在全部 ≤+5pp 之后；同档内按让球概率降序，再按输入序稳定。
    /// </summary>
    public static int BdModelMarketPreferTier(decimal? modelMarketGapPp)
    {
        if (modelMarketGapPp is null) return 1;
        if (modelMarketGapPp <= BdModelMarketPreferMaxPp) return 0;
        return 1;
    }

    public static CuratedFilterResult<BdSpfPick> FilterBdSteady(IReadOnlyList<BdSpfPick> steady)
    {
        var shown = new List<BdSpfPick>();
        var excluded = new List<CuratedExcluded<BdSpfPick>>();
        var candidates = new List<(BdSpfPick Item, int Tier, decimal Prob, int InputIndex)>();

        for (var i = 0; i < steady.Count; i++)
        {
            var pick = steady[i];
            if (!IsBdHandicapAllowed(pick.Handicap))
            { excluded.Add(Exclude(pick, "handicap", "handicap")); continue; }
            if (IsCuratedLeagueBlocked(pick.LeagueName))
            { excluded.Add(Exclude(pick, "league", "league-blocked")); continue; }

            var gap = ModelMarketGapPp(pick.HandicapModelProb, pick.HandicapMarketProb);
            if (gap is >= BdModelMarketHardBlockPp)
            { excluded.Add(Exclude(pick, "model-market", "model-market")); continue; }

            var tier = BdModelMarketPreferTier(gap);
            var prob = pick.HandicapProbability ?? 0m;
            candidates.Add((pick, tier, prob, i));
        }

        foreach (var c in candidates.OrderBy(x => x.Tier).ThenByDescending(x => x.Prob).ThenBy(x => x.InputIndex))
        {
            if (shown.Count >= MaxCuratedPicks) { excluded.Add(Exclude(c.Item, "cap", "cap")); continue; }
            shown.Add(c.Item);
        }

        return new CuratedFilterResult<BdSpfPick>(shown, excluded);
    }

    public static MilkCuratedInput FromMilkPick(MilkPick p, decimal? openingOdds = null, decimal? latestOdds = null) => new(
        p.PlayType,
        p.LeagueName,
        p.ModelOverconfident,
        p.Odds,
        openingOdds,
        latestOdds,
        p.ModelProbability,
        p.JcSpfBooked,
        Voided: false);

    private static CuratedExcluded<T> Exclude<T>(T item, string code, string reason) => new(item, code, reason);
}

public readonly record struct MilkCuratedInput(
    string PlayType,
    string? LeagueName,
    bool ModelOverconfident,
    decimal BoardOdds,
    decimal? FirstSnapshotOdds,
    decimal? LatestSnapshotOdds,
    decimal ModelProbability,
    bool JcSpfBooked = true,
    bool Voided = false);

public sealed class CuratedFilterResult<T>
{
    public CuratedFilterResult(IReadOnlyList<T> shown, IReadOnlyList<CuratedExcluded<T>> excluded)
    {
        Shown = shown;
        Excluded = excluded;
    }

    public IReadOnlyList<T> Shown { get; }
    public IReadOnlyList<CuratedExcluded<T>> Excluded { get; }
}

public sealed class CuratedExcluded<T>
{
    public CuratedExcluded(T item, string reasonCode, string reason)
    {
        Item = item;
        ReasonCode = reasonCode;
        Reason = reason;
    }

    public T Item { get; }
    public string ReasonCode { get; }
    public string Reason { get; }
}