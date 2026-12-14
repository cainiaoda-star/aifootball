namespace AiFootBall.Core.Models;

/// <summary>
/// 北单票面生成：输入串关正路，输出草稿票（Board=bd）。不等于出票/落库。
/// 不复用 MilkPickEngine.BuildTicket（那张固定 Board=Jc）。
/// 用户已确认过关 15串1/14串1/13串1；不足 13 场返回 null（推断落实，见 BdTicketRules）。
/// </summary>
public static class BdTicketBuilder
{
    /// <summary>
    /// 从串关正路名单生成草稿。自动丢弃 Kind=reverse。
    /// 多于 15：沿用现有输入顺序 Take 前 15（正路侧排序已在 BdSpfPickService；此处不另造排序）。
    /// 15/14/13：按 BdTicketRules.PassTypeForLegCount 出对应组合档。
    /// 少于 13：返回 null（不出更短串关/单关）。
    /// </summary>
    /// <summary>
    /// 与 <see cref="BuildFromSteady"/> 同一过滤：去 reverse、须有让球方向、Odds&gt;1，再 Take 上限。
    /// 用于 draft/save 在 draft==null 时解释「不足 13 场」——不得用未过滤的 Steady.Count 误导。
    /// </summary>
    public static int CountUsableLegs(IEnumerable<BdSpfPick>? steadyOrMixed)
        => SelectUsableLegs(steadyOrMixed).Count;

    public static List<BdSpfPick> SelectUsableLegs(IEnumerable<BdSpfPick>? steadyOrMixed)
        => (steadyOrMixed ?? Array.Empty<BdSpfPick>())
            .Where(p => !string.Equals(p.Kind, "reverse", StringComparison.OrdinalIgnoreCase))
            .Where(p => p.HandicapSide is char)
            .Where(BdSpfPickHasPrice)
            .Take(BdTicketRules.MaxTicketLegs)
            .ToList();

    public static TicketDraft? BuildFromSteady(IEnumerable<BdSpfPick> steadyOrMixed, DateTime planDate)
    {
        var legs = SelectUsableLegs(steadyOrMixed);
        if (legs.Count < BdTicketRules.MinTicketLegs) return null;

        var pass = BdTicketRules.PassTypeForLegCount(legs.Count);
        var betCount = BdTicketRules.BetCount(pass, legs.Count);
        var multiple = BdTicketRules.DefaultMultiple;
        var amount = BdTicketRules.Stake(pass, legs.Count, multiple);
        if (string.IsNullOrEmpty(pass) || betCount <= 0 || amount <= 0) return null;

        return new TicketDraft
        {
            PlanDate = planDate.Date,
            Board = BdTicketRules.Board,
            PassType = pass,
            LegCount = legs.Count,
            BetCount = betCount,
            Multiple = multiple,
            BetAmount = amount,
            HitProbability = null,
            BackProbability = null,
            ExpectedReturn = null,
            Legs = legs.Select((p, i) => new TicketLegDraft
            {
                Seq = i + 1,
                MatchId = p.MatchId,
                MatchNo = p.MatchNo,
                HomeTeam = p.HomeTeam,
                AwayTeam = p.AwayTeam,
                PickOption = p.HandicapSideName ?? SideName(p.HandicapSide!.Value),
                PickSide = p.HandicapSide,
                Handicap = p.Handicap,
                PlayType = "RQSPF",
                PickCode = p.HandicapSide!.Value.ToString(),
                Odds = p.HandicapOdds,
                LegProbability = p.HandicapProbability,
                ModelProbability = p.HandicapModelProb ?? p.HandicapProbability,
                MarketProbability = p.HandicapMarketProb
            }).ToList()
        };
    }

    private static bool BdSpfPickHasPrice(BdSpfPick p) => p.HandicapOdds is > 1m;

    private static string SideName(char side) => side switch
    {
        '3' => "让胜",
        '1' => "让平",
        '0' => "让负",
        _ => side.ToString()
    };
}
