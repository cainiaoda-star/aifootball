namespace AiFootBall.Core.Models;

/// <summary>
/// 半全场 4 档反转/先赢后丢分（胜平 3-1 / 负平 0-1 / 胜负 3-0 / 负胜 0-3）经验风险表。
/// 依据本地库 2025-01-01 ~ 2027-01-02 实测（全库 n=219,729 完场；EU/OU 条件表 n=5,225~5,255）。
/// 用途：
///   1) 给正路/稳胆/北单打「易先赢后丢」防雷黄灯标签（不擅自硬删出票）；
///   2) 为半全场条件概率复盘提供可核验的基准值（仅 p×赔率 &gt; 1 才算有优势）。
/// </summary>
public static class ReversalRiskProfile
{
    public const decimal OverallAny4Pct = 13.67m;
    public const decimal HighReversalLeagueThresholdPct = 16.0m;

    private static readonly Dictionary<string, decimal> LeagueAny4Pct = new(StringComparer.Ordinal)
    {
        ["澳超"] = 19.46m,
        ["英超"] = 17.26m,
        ["英冠"] = 16.83m,
        ["西甲"] = 16.67m,
        ["荷甲"] = 16.56m,
        ["德甲"] = 16.09m,
        ["葡超"] = 15.22m,
        ["意甲"] = 15.09m,
        ["法甲"] = 14.64m,
        ["日职"] = 13.09m
    };

    // 2025-01-01 ~ 2027-01-02 赛前 EU 主胜即时盘（n=5,225）
    private static readonly (decimal MaxEuHome, decimal P31, decimal P01, decimal P30, decimal P03)[] EuTable =
    {
        (1.50m, 2.81m, 4.16m, 0.67m, 3.48m), // 强主 <1.50 (n=890)
        (2.00m, 5.24m, 3.74m, 1.80m, 3.22m), // 主优 1.50-1.99 (n=1336)
        (2.80m, 5.14m, 4.95m, 1.67m, 3.41m), // 均势 2.00-2.79 (n=1556)
        (decimal.MaxValue, 3.47m, 4.57m, 3.33m, 1.04m) // 客优 >=2.80 (n=1443)
    };

    // 2025-01-01 ~ 2027-01-02 赛前 OU 终盘（n=5,255）
    private static readonly (decimal MaxOu, decimal P31, decimal P01, decimal P30, decimal P03)[] OuTable =
    {
        (2.25m, 4.21m, 4.46m, 0.74m, 1.49m), // <2.25 (n=404)
        (2.75m, 4.98m, 5.26m, 1.77m, 2.49m), // 2.25-2.74 (n=2491)
        (3.25m, 4.36m, 3.41m, 3.33m, 3.49m), // 2.75-3.24 (n=1261)
        (decimal.MaxValue, 3.09m, 3.46m, 1.36m, 3.00m) // >=3.25 (n=1099)
    };

    public static decimal GetLeagueAny4Pct(string? leagueName)
    {
        if (string.IsNullOrWhiteSpace(leagueName)) return OverallAny4Pct;
        foreach (var kv in LeagueAny4Pct)
            if (leagueName.Contains(kv.Key, StringComparison.Ordinal))
                return kv.Value;
        return OverallAny4Pct;
    }

    public static bool IsHighReversalLeague(string? leagueName)
        => GetLeagueAny4Pct(leagueName) >= HighReversalLeagueThresholdPct;

    public static decimal? ConditionalReversalPct(string optionCode, decimal? euHomeOdds, decimal? ouLine)
    {
        decimal? euPct = null;
        if (euHomeOdds is decimal eu && eu > 1m)
        {
            foreach (var row in EuTable)
                if (eu < row.MaxEuHome) { euPct = PickCode(optionCode, row.P31, row.P01, row.P30, row.P03); break; }
        }

        decimal? ouPct = null;
        if (ouLine is decimal ou && ou > 0m)
        {
            foreach (var row in OuTable)
                if (ou < row.MaxOu) { ouPct = PickCode(optionCode, row.P31, row.P01, row.P30, row.P03); break; }
        }

        if (euPct is decimal a && ouPct is decimal b) return Math.Round((a + b) / 2m, 2);
        if (euPct is decimal onlyEu) return onlyEu;
        if (ouPct is decimal onlyOu) return onlyOu;
        return PickCode(optionCode, 4.59m, 4.48m, 2.09m, 2.52m);
    }

    public static bool HasPositiveEvEdge(string optionCode, decimal odds, decimal? euHomeOdds, decimal? ouLine)
    {
        if (odds <= 1m) return false;
        var pct = ConditionalReversalPct(optionCode, euHomeOdds, ouLine);
        return pct is decimal p && (p / 100m) * odds > 1.00m;
    }

    /// <summary>给正路/稳胆/北单生成可读的「易先赢后丢」防雷黄灯标签；低风险返回 null。</summary>
    public static string? EvaluateRiskTag(string? leagueName, decimal? euHomeOdds, decimal? ouLine)
    {
        var pct = GetLeagueAny4Pct(leagueName);
        var highLeague = pct >= HighReversalLeagueThresholdPct;
        var balanced = euHomeOdds is decimal eu && eu >= 2.00m && eu < 2.80m;
        var midOu = ouLine is decimal ou && ou >= 2.25m && ou < 2.75m;

        if (!highLeague && !(balanced && midOu)) return null;

        var parts = new List<string>();
        if (highLeague) parts.Add($"高反转联赛({leagueName}:{pct:0.0}%)");
        if (balanced) parts.Add("均势局");
        if (midOu) parts.Add("中盘口(2.25-2.74)");
        return string.Join("+", parts) + "·易先赢后丢";
    }

    private static decimal? PickCode(string code, decimal p31, decimal p01, decimal p30, decimal p03) => code switch
    {
        "3-1" => p31,
        "0-1" => p01,
        "3-0" => p30,
        "0-3" => p03,
        _ => null
    };
}
