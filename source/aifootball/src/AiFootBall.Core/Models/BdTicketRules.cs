namespace AiFootBall.Core.Models;

/// <summary>
/// 北单出票规则配置。
/// 用户原话（2026-12-15）：「场次大于等于15就出15、14、13。小于15有多少出多少」。
/// 解释/推断（非用户逐字）：usable&gt;=15 → 15串1#14串1#13串1；1&lt;=N&lt;=14 → 只出 N串1；N=0 不出；
/// N=1 按「有多少出多少」推断为 1串1（未发现北单禁止单关证据）；14 场不再附带 13串1。
/// 倍数 1、单注 2、先验 0.25/500 仍为用户已确认；无期号窗口另见 BdTicketSettleScope。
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

    /// <summary>同一联赛上限。沿用 BdSpfPickService.MaxPerLeague=3；用户未要求改。</summary>
    public const int MaxPerLeague = BdSpfPickServiceLimits.MaxPerLeague;

    /// <summary>反向参考不进串关票。沿用 BdSpfPickService / 页面「不参与串关」。</summary>
    public const bool ReverseExcludedFromTicket = true;

    /// <summary>默认倍数。用户已确认：1。</summary>
    public const int DefaultMultiple = 1;

    /// <summary>
    /// 出票最多腿数。推断落实：与选腿上限一致取 15，Builder Take 前 15。
    /// 多于 15：沿用现有输入顺序取前 15。
    /// </summary>
    public const int MaxTicketLegs = 15;

    /// <summary>
    /// 出票最少腿数。2026-12-15 新口径：0 场不出；1 场起可出（1串1 为推断，见类注释）。
    /// </summary>
    public const int MinTicketLegs = 1;

    /// <summary>
    /// &gt;=15 场时使用的过关档位（降序）。用户原话：大于等于 15 就出 15、14、13。
    /// </summary>
    public static readonly int[] PassSizeTiers = { 15, 14, 13 };

    /// <summary>
    /// 过关模式标识。&gt;=15 仍为 15/14/13 三档组合；&lt;15 为单档 N串1（2026-12-15）。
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
    /// &gt;=15 → "15串1#14串1#13串1"；1..14 → "{n}串1"；&lt;=0 或 &gt;MaxTicketLegs → ""。
    /// Builder 已对输入 Take 前 15，故规则函数对 &gt;15 返回 ""（与 Builder 一致）。
    /// </summary>
    public static string PassTypeForLegCount(int legCount)
    {
        if (legCount <= 0 || legCount > MaxTicketLegs) return "";
        if (legCount >= 15)
            return string.Join("#", PassSizeTiers.Select(k => $"{k}串1"));
        return $"{legCount}串1";
    }

    /// <summary>
    /// 注数。&gt;=15：Σ C(15,k) for k in {15,14,13} = 121；1..14：单档 N串1 → 1；否则 0。
    /// PassType 必须与 PassTypeForLegCount(legCount) 一致，否则 0。
    /// </summary>
    public static int BetCount(string passType, int legCount)
    {
        if (legCount <= 0 || legCount > MaxTicketLegs) return 0;
        var expected = PassTypeForLegCount(legCount);
        if (string.IsNullOrEmpty(expected) || passType != expected) return 0;
        if (legCount >= 15)
        {
            var sum = 0;
            foreach (var k in PassSizeTiers)
                sum += Comb(legCount, k);
            return sum;
        }
        return 1;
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
