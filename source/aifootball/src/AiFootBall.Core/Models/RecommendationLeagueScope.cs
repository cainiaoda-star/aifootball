namespace AiFootBall.Core.Models;

/// <summary>
/// 北单 / 竞彩推荐范围（2026-12-24）：21 联赛白名单 + 五大联赛 11 项杯赛。
/// 精确名称匹配；竞彩卡名先经 LeagueNames.Resolve 再经推荐别名表。
/// </summary>
public static class RecommendationLeagueScope
{
    public static readonly HashSet<string> AllowedLeagueNames = new(StringComparer.Ordinal)
    {
        "\u82f1\u8d85", "\u82f1\u51a0", "\u5fb7\u7532", "\u5fb7\u4e59", "\u6cd5\u7532", "\u6cd5\u4e59", "\u610f\u7532", "\u610f\u4e59", "\u897f\u7532", "\u897f\u4e59",
        "\u8377\u7532", "\u8377\u4e59", "\u745e\u5178\u8d85", "\u5df4\u7532", "\u632a\u8d85", "\u8461\u8d85", "\u6bd4\u7532", "\u82cf\u8d85", "\u4e39\u8d85", "\u745e\u58eb\u8d85", "\u5965\u7532"
    };

    public static readonly IReadOnlyDictionary<string, string> LeagueAliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["\u5df4\u897f\u7532"] = "\u5df4\u7532",
        ["\u745e\u8d85"] = "\u745e\u5178\u8d85",
    };

    public static readonly HashSet<string> AllowedBigFiveCupNames = new(StringComparer.Ordinal)
    {
        "\u82f1\u8054\u676f", "\u82f1\u8db3\u603b\u676f", "\u793e\u533a\u76fe",
        "\u5fb7\u56fd\u676f", "\u5fb7\u8d85\u676f",
        "\u6cd5\u56fd\u676f", "\u6cd5\u8d85\u676f",
        "\u897f\u73ed\u7259\u676f", "\u897f\u8d85\u676f",
        "\u610f\u676f", "\u610f\u8d85\u676f"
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

    public static bool IsBlockedForRecommendation(string? leagueName)
    {
        if (string.IsNullOrWhiteSpace(leagueName)) return false;
        return !IsAllowed(leagueName);
    }

    public static bool NameLooksLikeCupOrShield(string name)
        => name.Contains('\u676f', StringComparison.Ordinal) || name.Contains('\u76fe', StringComparison.Ordinal);
}