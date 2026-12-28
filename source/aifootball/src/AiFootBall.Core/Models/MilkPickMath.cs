namespace AiFootBall.Core.Models;

/// <summary>
/// 大奶选项的判定与显示。纯函数，结算（Data 层）、引擎（Sources 层）与单测共用同一份，不能放 Sources。
/// </summary>
public static class MilkPickMath
{
    /// <summary>大奶选项是否打出。</summary>
    /// <param name="playType">BF / BQ / JQ / SPF / NSPF。</param>
    /// <param name="optionCode">比分 "3:1" 或 "胜其它"、半全场 "3-0"（半-全，3胜1平0负）、
    /// 总进球 "7"（7=7+）、胜平负 "3"/"1"/"0"、让球胜平负 "3"/"1"/"0"。</param>
    /// <param name="home">全场主队进球。</param>
    /// <param name="away">全场客队进球。</param>
    /// <param name="halfHome">半场主队进球（BQ 判定必需）。</param>
    /// <param name="halfAway">半场客队进球。</param>
    /// <param name="handicap">竞彩让球数（NSPF 判定必需）。正=主受让、负=主让球，与 <c>FbMatch.Handicap</c> 同口径。</param>
    public static bool IsHit(string playType, string optionCode, int home, int away,
                             int? halfHome, int? halfAway, decimal? handicap = null)
    {
        switch (playType)
        {
            case JcPlayTypes.Bf:
                return optionCode.EndsWith("其它", StringComparison.Ordinal)
                    ? IsOtherScore(optionCode, home, away)
                    : optionCode == $"{home}:{away}";
            case JcPlayTypes.Jq:
            {
                if (!int.TryParse(optionCode, out var n)) return false;
                return n >= 7 ? home + away >= 7 : home + away == n;
            }
            case JcPlayTypes.Bq:
            {
                if (halfHome is not int hh || halfAway is not int ha) return false;
                if (optionCode.Length != 3) return false;
                var half = hh > ha ? '3' : hh == ha ? '1' : '0';
                var full = home > away ? '3' : home == away ? '1' : '0';
                return $"{half}-{full}" == optionCode;
            }
            // 胜平负（不让球）与让球胜平负：三档代码同为 "3" 主/让胜、"1" 平/让平、"0" 客/让负。
            //
            // ★ 2026-11-10 补：这两个玩法此前落到 default 直接返回 false，
            //   也就是「不管打成什么，都算没中」。危害形态是**静默**的——
            //   无 1 注命中也会被记成未中，命中率被系统性压低，而且台账里看不出任何异常。
            //   实测证据：11-07 罗马 vs 萨索洛 让平 @4.40（3:0）被判未中，结论巧合正确
            //   （让 -1 后净胜 2 球确实是让胜），但那是 default 兜出来的，不是算出来的。
            case JcPlayTypes.Spf:
                return optionCode == ScoreSide(home, away);
            case JcPlayTypes.Nspf:
            {
                // 缺让球数不在这里硬判：返回 false 等于「没中」，会把这注谎报成未中。
                // 调用方（SettleAsync）必须先挡——拿不到让球就跳过，留到下一轮再判。
                if (handicap is not decimal hcp) return false;
                return optionCode == HandicapCode(home, away, hcp);
            }
            default:
                return false;
        }
    }

    /// <summary>胜平负三档代码：3 主胜 / 1 平 / 0 客胜。</summary>
    private static string ScoreSide(int home, int away)
        => home > away ? "3" : home == away ? "1" : "0";

    private static bool IsOtherScore(string optionCode, int home, int away)
    {
        if (optionCode.StartsWith("胜", StringComparison.Ordinal)) return home > away && IsOutsideListed(home, away);
        if (optionCode.StartsWith("负", StringComparison.Ordinal)) return home < away && IsOutsideListed(home, away);
        if (optionCode.StartsWith("平", StringComparison.Ordinal)) return home == away && IsOutsideListed(home, away);
        return false;
    }

    /// <summary>竞彩比分玩法官方 28 个具体比分档（不含三个「其它」）。
    /// 主胜 1:0~5:2 共 12 个、平 0:0~3:3 共 4 个、客胜 0:1~2:5 共 12 个。
    /// 之前用「任一方 &gt;5 或合计 ≥8」近似，把 4:3、5:4、4:4 这类官方没列的比分漏判成不中。
    /// </summary>
    private static readonly HashSet<string> ListedScores = new(StringComparer.Ordinal)
    {
        // 主胜
        "1:0", "2:0", "2:1", "3:0", "3:1", "3:2", "4:0", "4:1", "4:2", "5:0", "5:1", "5:2",
        // 平
        "0:0", "1:1", "2:2", "3:3",
        // 客胜
        "0:1", "0:2", "1:2", "0:3", "1:3", "2:3", "0:4", "1:4", "2:4", "0:5", "1:5", "2:5"
    };

    /// <summary>该比分是否官方已列具体档。购票结算（PurchaseSettleMath）与本判定共用一份口径。</summary>
    public static bool IsListedScore(int home, int away) => ListedScores.Contains($"{home}:{away}");

    /// <summary>官方比分档只覆盖上面 28 个；之外的（4:3、5:4、6:x、合计 8+ 等）都算「其它」。</summary>
    private static bool IsOutsideListed(int home, int away) => !IsListedScore(home, away);

    /// <summary>选项显示名：比分 3:1 / 半全场 胜负 / 总进球 4球 / 胜平负 主胜（与竞彩官方叫法一致）。</summary>
    public static string DisplayName(string playType, string code) => playType switch
    {
        JcPlayTypes.Bf => $"比分 {code}",
        JcPlayTypes.Bq => $"半全场 {HalfFullName(code)}",
        JcPlayTypes.Jq => code == "7" ? "总进球 7+球" : $"总进球 {code}球",
        JcPlayTypes.Nspf => $"让球胜平负 {HcpName(code)}",
        // SPF 的三档代码和 NSPF 同形（3/1/0），但语义是「不让球」。
        // 缺这一支时页面会把选项列直接印成 "3"——玩家不可能知道那是主胜。
        JcPlayTypes.Spf => $"胜平负 {PlainName(code)}",
        _ => code
    };

    /// <summary>列表里用短名：玩法已经在分组标题上，选项列不用再重复一遍「半全场」。</summary>
    public static string ShortName(string playType, string code) => playType switch
    {
        JcPlayTypes.Bf => code,
        JcPlayTypes.Bq => HalfFullName(code),
        JcPlayTypes.Jq => code == "7" ? "7+球" : $"{code}球",
        JcPlayTypes.Nspf => HcpName(code),
        JcPlayTypes.Spf => PlainName(code),
        _ => code
    };

    /// <summary>
    /// 总进球 ±1 邻档防一手建议（纯展示提示，不改原单选推荐）。
    /// SQL2025TEST 去重 54 注 JQ 实证：单选精确 17/54 (31.5%)；仅差 +1 球 11 次 vs 仅差 -1 球 6 次；
    /// [k, k+1] 双选覆盖 28/54 (51.9%)。传邻档概率时优先选概率更高一侧，否则 0..5 默认 +1、6 默认 5。
    /// 双选提高命中率但成本翻倍，长期 ROI 仍受玩法返奖率 79.7% 上限约束。
    /// </summary>
    public static (string BackupCode, string Hint)? SuggestJqAdjacent(
        string? playType, string? optionCode, decimal? probMinus1 = null, decimal? probPlus1 = null)
    {
        if (!string.Equals(playType, JcPlayTypes.Jq, StringComparison.OrdinalIgnoreCase)) return null;
        if (!int.TryParse(optionCode, out var k) || k < 0 || k >= 7) return null;

        string backup;
        if (k == 0) backup = "1";
        else if (k == 6) backup = (probPlus1 is decimal p7 && probMinus1 is decimal p5 && p7 > p5) ? "7" : "5";
        else if (probMinus1 is decimal pm && probPlus1 is decimal pp && pm != pp)
            backup = pm > pp ? (k - 1).ToString() : (k + 1).ToString();
        else
            backup = (k + 1).ToString();

        var backupLabel = backup == "7" ? "7+球" : $"{backup}球";
        var mainLabel = $"{k}球";
        var pair = string.CompareOrdinal(backup, optionCode) < 0 ? $"{backupLabel}/{mainLabel}" : $"{mainLabel}/{backupLabel}";
        return (backup, $"把握不大可防 {backupLabel}（双选 {pair} 提高命中率；成本翻倍，不改变 79.7% 返奖率上限）");
    }

    /// <summary>胜平负三档名（不让球：3=主胜、1=平、0=客胜）。</summary>
    public static string PlainName(string code) => code switch
    {
        "3" => "主胜",
        "1" => "平",
        "0" => "客胜",
        _ => code
    };

    /// <summary>
    /// 让球结果代码。主队进球 + k 与客队进球比较：大于是让胜 3，相等是让平 1，小于是让负 0。
    /// 1:0 且 k=-1 时两边都是 0，让平命中。
    /// </summary>
    public static string HandicapCode(int home, int away, decimal handicap)
    {
        var diff = home + handicap - away;
        return diff > 0 ? "3" : diff == 0 ? "1" : "0";
    }

    /// <summary>让球胜平负三档名（竞彩口径：3=让胜、1=让平、0=让负）。</summary>
    public static string HcpName(string code) => code switch
    {
        "3" => "让胜",
        "1" => "让平",
        "0" => "让负",
        _ => code
    };

    public static string HalfFullName(string code) => code.Length == 3
        ? SideName(code[0]) + SideName(code[2])
        : code;

    private static string SideName(char c) => c switch
    {
        '3' => "胜",
        '1' => "平",
        '0' => "负",
        _ => c.ToString()
    };
}
