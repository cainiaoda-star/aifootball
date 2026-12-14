namespace AiFootBall.Core.Models;

/// <summary>
/// 北单出票规则配置（2026-12-14）。
/// 过关方式、倍数、先验、无期号窗口：用户已确认口径见各常量注释。
/// </summary>
public static class BdTicketRules
{
    /// <summary>玩法固定：北单让球胜平负（让胜/让平/让负）。出处：BdSpfPickService、ApplyBdHandicap、页面文案。</summary>
    public const string PlayName = "让球胜平负";

    public const string Board = Boards.Bd;

    /// <summary>单注金额（元）。沿用现有系统口径：JcCoverTicket.UnitStake / SfcTicketMath.UnitStake / PurchaseSettleMath。</summary>
    public const decimal UnitStake = 2m;

    /// <summary>
    /// 串关正路池上限（BdSpfPickService.MaxSerialPicks）。
    /// 出票腿数见 <see cref="FixedPassLegs"/>，不再按池上限生成 N串1。
    /// </summary>
    public const int MaxSerialLegs = BdSpfPickServiceLimits.MaxSerialPicks;

    /// <summary>同一联赛上限。沿用 BdSpfPickService.MaxPerLeague。</summary>
    public const int MaxPerLeague = BdSpfPickServiceLimits.MaxPerLeague;

    /// <summary>反向参考不进串关票。沿用 BdSpfPickService / 页面「不参与串关」。</summary>
    public const bool ReverseExcludedFromTicket = true;

    /// <summary>默认倍数。用户已确认：1。</summary>
    public const int DefaultMultiple = 1;

    /// <summary>
    /// 出票固定腿数。用户已确认：只出 6串1，需要恰好 6 场。
    /// 可用场次多于 6：Builder 沿用现有输入顺序取前 6（正路已在 BdSpfPickService 按概率取前再按场次号排序；不是用户另定的排序）。
    /// 不足 6 场：不出票（落实「只出 6串1」，不是用户另外说过的原话）。
    /// </summary>
    public const int FixedPassLegs = 6;

    /// <summary>固定过关类型。</summary>
    public const string FixedPassType = "6串1";

    /// <summary>
    /// 过关模式。用户已确认：只出 6串1。不再按腿数生成其他 N串1 / 单关。
    /// </summary>
    public const string PassMode = "6串1-only";

    /// <summary>派奖价字段：FbBdHistory.ResultSp（北单按开奖 SP 派奖）。</summary>
    public const string PrizeOddsSource = "FbBdHistory.ResultSp";

    /// <summary>历史频率并入模型概率的权重（0~1）。用户已确认：0.25。</summary>
    public const decimal HistoryPriorWeight = 0.25m;

    /// <summary>某让球档至少多少完场样本才启用历史先验。用户已确认：500。</summary>
    public const int HistoryPriorMinSamples = 500;

    /// <summary>仅当腿数恰好为 <see cref="FixedPassLegs"/> 时返回「6串1」；否则空串（不足/过多均不应作为出票过关方式）。</summary>
    public static string PassTypeForLegCount(int legCount)
        => legCount == FixedPassLegs ? FixedPassType : "";

    /// <summary>6串1 且腿数=6 → 注数 1；其他组合 → 0。</summary>
    public static int BetCount(string passType, int legCount)
    {
        if (legCount != FixedPassLegs) return 0;
        if (passType == FixedPassType) return 1;
        return 0;
    }

    public static decimal Stake(string passType, int legCount, int multiple = DefaultMultiple)
        => BetCount(passType, legCount) * UnitStake * Math.Max(1, multiple);
}

/// <summary>
/// 避免 Core→Sources 循环引用：把 BdSpfPickService 已冻结的两个上限镜像到 Core。
/// 数值必须与 Sources.BdSpfPickService 保持一致（单测会锁）。
/// </summary>
public static class BdSpfPickServiceLimits
{
    public const int MaxSerialPicks = 10;
    public const int MaxPerLeague = 3;
}
