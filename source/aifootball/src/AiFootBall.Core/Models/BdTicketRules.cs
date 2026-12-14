namespace AiFootBall.Core.Models;

/// <summary>
/// 北单出票规则配置（2026-12-14）。
/// 已有代码/页面规则沿用；用户未批准的参数显式标为待确认，禁止当成已批准。
/// </summary>
public static class BdTicketRules
{
    /// <summary>玩法固定：北单让球胜平负（让胜/让平/让负）。出处：BdSpfPickService、ApplyBdHandicap、页面文案。</summary>
    public const string PlayName = "让球胜平负";

    public const string Board = Boards.Bd;

    /// <summary>单注金额（元）。沿用现有系统口径：JcCoverTicket.UnitStake / SfcTicketMath.UnitStake / PurchaseSettleMath。</summary>
    public const decimal UnitStake = 2m;

    /// <summary>串关正路上限。沿用 BdSpfPickService.MaxSerialPicks。</summary>
    public const int MaxSerialLegs = BdSpfPickServiceLimits.MaxSerialPicks;

    /// <summary>同一联赛上限。沿用 BdSpfPickService.MaxPerLeague。</summary>
    public const int MaxPerLeague = BdSpfPickServiceLimits.MaxPerLeague;

    /// <summary>反向参考不进串关票。沿用 BdSpfPickService / 页面「不参与串关」。</summary>
    public const bool ReverseExcludedFromTicket = true;

    /// <summary>
    /// 默认倍数。用户未另行批准 → 代码默认 1，报告标「待用户确认」。
    /// </summary>
    public const int DefaultMultiple = 1;

    /// <summary>
    /// 默认过关草稿：腿数 N →「N串1」、注数 1。
    /// 页面标题出现过 10串1/9串1/8串1，仅作展示线索，不是用户已批准的出票规则。
    /// </summary>
    public const string PassMode = "n串1-single-combo-draft";

    /// <summary>派奖价字段：FbBdHistory.ResultSp（北单按开奖 SP 派奖）。</summary>
    public const string PrizeOddsSource = "FbBdHistory.ResultSp";

    /// <summary>
    /// 历史频率并入模型概率的权重（0~1）。工程默认 0.25；是否调权待用户确认。
    /// </summary>
    public const decimal HistoryPriorWeight = 0.25m;

    /// <summary>某让球档至少多少完场样本才启用历史先验。</summary>
    public const int HistoryPriorMinSamples = 500;

    public static string PassTypeForLegCount(int legCount)
    {
        if (legCount <= 0) return "";
        if (legCount == 1) return "单关";
        return $"{legCount}串1";
    }

    /// <summary>N串1（单组合）注数 = 1；单关 N 场 = N 注。与 PurchaseSettleMath 的 M串1 一致。</summary>
    public static int BetCount(string passType, int legCount)
    {
        if (legCount <= 0) return 0;
        if (passType == "单关") return legCount;
        // 「N串1」且腿数=N → 1 注
        if (passType.EndsWith("串1", StringComparison.Ordinal) &&
            int.TryParse(passType[..^2], out var n) && n == legCount)
            return 1;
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
