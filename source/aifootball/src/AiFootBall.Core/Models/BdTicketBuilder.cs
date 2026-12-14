namespace AiFootBall.Core.Models;

/// <summary>
/// 北单票面生成：输入串关正路，输出草稿票（Board=bd）。不等于出票/落库。
/// 不复用 MilkPickEngine.BuildTicket（那张固定 Board=Jc）。
/// </summary>
public static class BdTicketBuilder
{
    /// <summary>
    /// 从串关正路名单生成草稿。自动丢弃 Kind=reverse；正路不足 1 场返回 null。
    /// </summary>
    public static TicketDraft? BuildFromSteady(IEnumerable<BdSpfPick> steadyOrMixed, DateTime planDate)
    {
        var legs = (steadyOrMixed ?? Array.Empty<BdSpfPick>())
            .Where(p => !string.Equals(p.Kind, "reverse", StringComparison.OrdinalIgnoreCase))
            .Where(p => p.HandicapSide is char)
            .Where(BdSpfPickHasPrice)
            .Take(BdTicketRules.MaxSerialLegs)
            .ToList();
        if (legs.Count == 0) return null;

        var pass = BdTicketRules.PassTypeForLegCount(legs.Count);
        var betCount = BdTicketRules.BetCount(pass, legs.Count);
        var multiple = BdTicketRules.DefaultMultiple;
        var amount = BdTicketRules.Stake(pass, legs.Count, multiple);
        if (betCount <= 0 || amount <= 0) return null;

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
