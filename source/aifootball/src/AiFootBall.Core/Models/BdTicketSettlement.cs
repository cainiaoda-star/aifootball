namespace AiFootBall.Core.Models;

/// <summary>
/// 北单按票结算：让球判定用 BdSpfSettlement；派奖价用开奖 SP（ResultSp）。
/// 缺比分或缺开奖 SP（在需要算奖时）→ 保持未结算，不当未中。
/// </summary>
public static class BdTicketSettlement
{
    public const string StatusPending = "PENDING";
    public const string StatusWon = "WON";
    public const string StatusLost = "LOST";

    public sealed class LegOutcome
    {
        public int? HomeScore { get; init; }
        public int? AwayScore { get; init; }
        /// <summary>开奖 SP（FbBdHistory.ResultSp）。未开出的选项可为空。</summary>
        public decimal? ResultSp { get; init; }
    }

    public sealed class Result
    {
        public string Status { get; init; } = StatusPending;
        public int? HitLegCount { get; init; }
        public decimal? PrizeAmount { get; init; }
        public string Reason { get; init; } = "";
        /// <summary>按 Seq 顺序的腿命中；PENDING 时可能含 null（未判定）。</summary>
        public IReadOnlyList<bool?> LineHits { get; init; } = Array.Empty<bool?>();
    }

    /// <summary>
    /// 结算一张北单票。outcomes 按腿 Seq（1-based）或按 MatchId 匹配；优先 Seq。
    /// </summary>
    public static Result Settle(TicketDraft ticket, IReadOnlyList<LegOutcome> outcomesBySeq)
    {
        if (!string.Equals(ticket.Board, Boards.Bd, StringComparison.OrdinalIgnoreCase))
            return new Result { Status = StatusPending, Reason = "not-bd-board" };
        if (ticket.Legs.Count == 0)
            return new Result { Status = StatusPending, Reason = "no-legs" };
        if (outcomesBySeq.Count < ticket.Legs.Count)
            return new Result { Status = StatusPending, Reason = "missing-outcomes" };

        var scene = new List<(bool hit, decimal? odds)>();
        var hits = new List<bool?>();
        var hitCount = 0;
        for (var i = 0; i < ticket.Legs.Count; i++)
        {
            var leg = ticket.Legs[i];
            var o = outcomesBySeq[i];
            if (o.HomeScore is null || o.AwayScore is null)
                return new Result { Status = StatusPending, Reason = "missing-score", LineHits = hits };
            if (leg.Handicap is not decimal hcp || leg.PickSide is not char side)
                return new Result { Status = StatusPending, Reason = "missing-handicap-or-side", LineHits = hits };

            var hit = BdSpfSettlement.Judge(side, o.HomeScore.Value, o.AwayScore.Value, hcp);
            hits.Add(hit);
            if (hit) hitCount++;
            // 命中腿必须有开奖 SP 才能算奖金；缺 SP → 整票未结算
            if (hit && o.ResultSp is not > 1m)
                return new Result { Status = StatusPending, Reason = "missing-result-sp", LineHits = hits };
            scene.Add((hit, hit ? o.ResultSp : null));
        }

        // 有未中 → 可结 LOST（无需 SP）
        if (hitCount < ticket.Legs.Count &&
            ticket.PassType.EndsWith("串1", StringComparison.Ordinal) &&
            BdTicketRules.BetCount(ticket.PassType, ticket.Legs.Count) == 1)
        {
            // N串1：任一腿未中整票未中
            if (scene.Any(s => !s.hit))
                return new Result
                {
                    Status = StatusLost,
                    HitLegCount = hitCount,
                    PrizeAmount = 0m,
                    Reason = "miss",
                    LineHits = hits
                };
        }

        var prize = PurchaseSettleMath.CalculatePrize(scene, ticket.PassType, ticket.Multiple);
        var status = prize > 0 ? StatusWon : StatusLost;
        return new Result
        {
            Status = status,
            HitLegCount = hitCount,
            PrizeAmount = prize,
            Reason = status == StatusWon ? "won" : "lost",
            LineHits = hits
        };
    }

    public static Result Settle(TicketRecord ticket, IReadOnlyList<LegOutcome> outcomesBySeq)
    {
        var draft = new TicketDraft
        {
            PlanDate = ticket.PlanDate,
            Board = ticket.Board,
            PassType = ticket.PassType,
            LegCount = ticket.LegCount,
            BetCount = ticket.BetCount,
            Multiple = ticket.Multiple,
            BetAmount = ticket.BetAmount,
            Legs = ticket.Legs.Select(l => new TicketLegDraft
            {
                Seq = l.Seq,
                MatchId = l.MatchId,
                MatchNo = l.MatchNo,
                HomeTeam = l.HomeTeam,
                AwayTeam = l.AwayTeam,
                PickOption = l.PickOption,
                PickSide = l.PickSide,
                Handicap = l.Handicap,
                PlayType = l.PlayType,
                PickCode = l.PickCode,
                Odds = l.Odds,
                LegProbability = l.LegProbability,
                ModelProbability = l.ModelProbability,
                MarketProbability = l.MarketProbability
            }).ToList()
        };
        return Settle(draft, outcomesBySeq);
    }
}
