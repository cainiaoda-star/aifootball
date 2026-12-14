namespace AiFootBall.Core.Models;

/// <summary>
/// 北单出票规则配置（2026-12-14）。
/// 用户已确认：过关为 15串1、14串1、13串1；倍数 1；单注 2；先验 0.25/500；无期号窗口另见 BdTicketSettleScope。
/// 组合注数、不足场次档位、选腿上限 15：见各常量/方法注释中「推断落实」标注（非用户原话）。
/// </summary>
public static class BdTicketRules
{
    /// <summary>玩法固定：北单让球胜平负（让胜/让平/让负）。出处：BdSpfPickService、ApplyBdHandicap、页面文案。</summary>
    public const string PlayName = "让球胜平负";

    public const string Board = Boards.Bd;

    /// <summary>单注金额（元）。用户已确认：2。</summary>
    public const decimal UnitStake = 2m;

    /// <summary>
    /// 串关正路池上限（= BdSpfPickService.MaxSerialPicks）。
    /// 推断落实：为支持 15串1，上限从 10 提到 15（用户未单独口述上限数字）。
    /// </summary>
    public const int MaxSerialLegs = BdSpfPickServiceLimits.MaxSerialPicks;

    /// <summary>同一联赛上限。沿用 BdSpfPickService.MaxPerLeague=3；用户未要求改。后果：凑满 15 场至少需 5 个不同联赛。</summary>
    public const int MaxPerLeague = BdSpfPickServiceLimits.MaxPerLeague;

    /// <summary>反向参考不进串关票。沿用 BdSpfPickService / 页面「不参与串关」。</summary>
    public const bool ReverseExcludedFromTicket = true;

    /// <summary>默认倍数。用户已确认：1。</summary>
    public const int DefaultMultiple = 1;

    /// <summary>
    /// 出票最多腿数。推断落实：与选腿上限一致取 15，Builder Take 前 15。
    /// 多于 15：沿用现有输入顺序取前 15（不是用户另选的排序）。
    /// </summary>
    public const int MaxTicketLegs = 15;

    /// <summary>
    /// 出票最少腿数。推断落实：少于 13 场不出 15/14/13 档，也不改出更短串关/单关。
    /// </summary>
    public const int MinTicketLegs = 13;

    /// <summary>
    /// 过关档位（降序）。用户已确认三种：15串1、14串1、13串1。
    /// 实际出票只含「不超过当前腿数」的档位（推断落实，见 PassTypeForLegCount）。
    /// </summary>
    public static readonly int[] PassSizeTiers = { 15, 14, 13 };

    /// <summary>
    /// 过关模式。用户已确认 15/14/13；组合与不足场次档位为推断落实。
    /// </summary>
    public const string PassMode = "15-14-13-combo";

    /// <summary>派奖价字段：FbBdHistory.ResultSp（北单按开奖 SP 派奖）。</summary>
    public const string PrizeOddsSource = "FbBdHistory.ResultSp";

    /// <summary>历史频率并入模型概率的权重（0~1）。用户已确认：0.25。</summary>
    public const decimal HistoryPriorWeight = 0.25m;

    /// <summary>某让球档至少多少完场样本才启用历史先验。用户已确认：500。</summary>
    public const int HistoryPriorMinSamples = 500;

    /// <summary>
    /// 按腿数生成 PassType。
    /// 15 → "15串1#14串1#13串1"；14 → "14串1#13串1"；13 → "13串1"；否则 ""。
    /// "#" 连接沿用 PurchaseSettleMath 多档写法（不是用户规定的写法）。
    /// </summary>
    public static string PassTypeForLegCount(int legCount)
    {
        if (legCount < MinTicketLegs || legCount > MaxTicketLegs) return "";
        return string.Join("#", PassSizeTiers.Where(k => k <= legCount).Select(k => $"{k}串1"));
    }

    /// <summary>
    /// 注数 = Σ C(legCount, k)（k 为不超过腿数的 15/14/13 档）。
    /// 推断落实：15 场 → C(15,15)+C(15,14)+C(15,13)=121；不是用户逐字规定的公式。
    /// PassType 必须与 PassTypeForLegCount(legCount) 一致，否则 0。
    /// </summary>
    public static int BetCount(string passType, int legCount)
    {
        if (legCount < MinTicketLegs || legCount > MaxTicketLegs) return 0;
        var expected = PassTypeForLegCount(legCount);
        if (string.IsNullOrEmpty(expected) || passType != expected) return 0;
        var sum = 0;
        foreach (var k in PassSizeTiers)
        {
            if (k > legCount) continue;
            sum += Comb(legCount, k);
        }
        return sum;
    }

    public static decimal Stake(string passType, int legCount, int multiple = DefaultMultiple)
        => BetCount(passType, legCount) * UnitStake * Math.Max(1, multiple);

    /// <summary>组合数 C(n,k)。</summary>
    public static int Comb(int n, int k)
    {
        if (k < 0 || n < 0 || k > n) return 0;
        if (k == 0 || k == n) return 1;
        if (k > n - k) k = n - k;
        long r = 1;
        for (var i = 1; i <= k; i++)
            r = r * (n - k + i) / i;
        return (int)r;
    }
}

/// <summary>
/// 避免 Core→Sources 循环引用：把 BdSpfPickService 已冻结的两个上限镜像到 Core。
/// 数值必须与 Sources.BdSpfPickService 保持一致（单测会锁）。
/// </summary>
public static class BdSpfPickServiceLimits
{
    /// <summary>推断落实：为 15串1 提到 15。</summary>
    public const int MaxSerialPicks = 15;
    public const int MaxPerLeague = 3;
}
