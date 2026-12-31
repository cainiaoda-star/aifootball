namespace AiFootBall.Core.Models;

/// <summary>
/// 北单 / 竞彩推荐范围（2026-12-24）：21 联赛白名单 + 五大联赛 11 项杯赛。
/// 精确名称匹配；竞彩卡名先经 <see cref="LeagueNames.Resolve"/> 再经推荐别名表。
/// </summary>
public static class RecommendationLeagueScope
{
    public static readonly HashSet<string> AllowedLeagueNames = new(StringComparer.Ordinal)
    {
        "英超", "英冠", "德甲", "德乙", "法甲", "法乙", "意甲", "意乙", "西甲", "西乙",
        "荷甲", "荷乙", "瑞典超", "巴甲", "挪超", "葡超", "比甲", "苏超", "丹超", "瑞士超", "奥甲",
        // 2026-12-31 用户要求解禁澳超（仅推荐范围；NoParlayLeagues 串关/稳胆黑名单未动）。
        "澳超"
    };

    public static readonly IReadOnlyDictionary<string, string> LeagueAliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["巴西甲"] = "巴甲",
        ["瑞超"] = "瑞典超",
    };

    public static readonly HashSet<string> AllowedBigFiveCupNames = new(StringComparer.Ordinal)
    {
        "英联杯", "英足总杯", "社区盾",
        "德国杯", "德超杯",
        "法国杯", "法超杯",
        "西班牙杯", "西超杯",
        "意杯", "意超杯"
    };

    public static string NormalizeName(string? leagueName)
    {
        if (string.IsNullOrWhiteSpace(leagueName)) return "";
        var n = LeagueNames.Resolve(leagueName.Trim());
        if (LeagueAliases.TryGetValue(n, out var leagueAlias)) return leagueAlias;
        return n;
    }

    public static bool IsAllowed(string? leagueName)
    {
        var n = NormalizeName(leagueName);
        if (n.Length == 0) return false;
        if (AllowedLeagueNames.Contains(n)) return true;
        if (AllowedBigFiveCupNames.Contains(n)) return true;
        return false;
    }

    /// <summary>不在白名单内（含空名）则挡。</summary>
    public static bool IsBlockedForRecommendation(string? leagueName) => !IsAllowed(leagueName);

    public static bool NameLooksLikeCupOrShield(string name)
        => name.Contains('杯', StringComparison.Ordinal) || name.Contains('盾', StringComparison.Ordinal);

    public static IEnumerable<T> WhereInRecommendationScope<T>(IEnumerable<T> items, Func<T, string?> leagueName)
        => items.Where(x => !IsBlockedForRecommendation(leagueName(x)));
}