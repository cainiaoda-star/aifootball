namespace AiFootBall.Core.Models;

/// <summary>
/// 北单票台账抽象。生产可用 TicketRepository（Board=bd）；单测用内存替身，不对生产库建表。
/// </summary>
public interface IBdTicketStore
{
    Task<long> UpsertAsync(TicketDraft draft, CancellationToken ct = default);
    Task<TicketRecord?> GetAsync(long ticketId, CancellationToken ct = default);
    Task<TicketRecord?> GetByKeyAsync(DateTime planDate, string passType, CancellationToken ct = default);
    Task ApplySettlementAsync(long ticketId, BdTicketSettlement.Result result, CancellationToken ct = default);
}

/// <summary>内存替身：验证保存、读取、按票结算、重复保存。</summary>
public sealed class InMemoryBdTicketStore : IBdTicketStore
{
    private readonly object _gate = new();
    private long _nextId = 1;
    private readonly Dictionary<long, TicketRecord> _byId = new();
    private readonly Dictionary<(DateTime Day, string Pass), long> _key = new();

    public Task<long> UpsertAsync(TicketDraft draft, CancellationToken ct = default)
    {
        if (!string.Equals(draft.Board, Boards.Bd, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("InMemoryBdTicketStore only accepts Board=bd");
        lock (_gate)
        {
            var key = (draft.PlanDate.Date, draft.PassType);
            if (_key.TryGetValue(key, out var existingId))
            {
                var existing = _byId[existingId];
                if (existing.Status is "WON" or "LOST")
                    return Task.FromResult(existingId);
                existing.LegCount = draft.LegCount;
                existing.BetCount = draft.BetCount;
                existing.Multiple = draft.Multiple;
                existing.BetAmount = draft.BetAmount;
                existing.Status = "PENDING";
                existing.HitLegCount = null;
                existing.PrizeAmount = null;
                existing.SettledAt = null;
                existing.Legs = MapLegs(existingId, draft.Legs);
                return Task.FromResult(existingId);
            }

            var id = _nextId++;
            var rec = new TicketRecord
            {
                TicketId = id,
                PlanDate = draft.PlanDate.Date,
                Board = Boards.Bd,
                PassType = draft.PassType,
                LegCount = draft.LegCount,
                BetCount = draft.BetCount,
                Multiple = draft.Multiple,
                BetAmount = draft.BetAmount,
                Status = "PENDING",
                Legs = MapLegs(id, draft.Legs)
            };
            _byId[id] = rec;
            _key[key] = id;
            return Task.FromResult(id);
        }
    }

    public Task<TicketRecord?> GetAsync(long ticketId, CancellationToken ct = default)
    {
        lock (_gate)
            return Task.FromResult(_byId.TryGetValue(ticketId, out var r) ? Clone(r) : null);
    }

    public Task<TicketRecord?> GetByKeyAsync(DateTime planDate, string passType, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (!_key.TryGetValue((planDate.Date, passType), out var id))
                return Task.FromResult<TicketRecord?>(null);
            return Task.FromResult<TicketRecord?>(Clone(_byId[id]));
        }
    }

    public Task ApplySettlementAsync(long ticketId, BdTicketSettlement.Result result, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(ticketId, out var rec)) return Task.CompletedTask;
            if (result.Status == BdTicketSettlement.StatusPending) return Task.CompletedTask;
            rec.Status = result.Status;
            rec.HitLegCount = result.HitLegCount;
            rec.PrizeAmount = result.PrizeAmount;
            rec.SettledAt = DateTime.Now;
            return Task.CompletedTask;
        }
    }

    private static List<TicketLegRecord> MapLegs(long ticketId, List<TicketLegDraft> legs)
        => legs.Select(l => new TicketLegRecord
        {
            TicketId = ticketId,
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
        }).ToList();

    private static TicketRecord Clone(TicketRecord r) => new()
    {
        TicketId = r.TicketId,
        PlanDate = r.PlanDate,
        Board = r.Board,
        PassType = r.PassType,
        LegCount = r.LegCount,
        BetCount = r.BetCount,
        Multiple = r.Multiple,
        BetAmount = r.BetAmount,
        HitProbability = r.HitProbability,
        BackProbability = r.BackProbability,
        ExpectedReturn = r.ExpectedReturn,
        Status = r.Status,
        HitLegCount = r.HitLegCount,
        PrizeAmount = r.PrizeAmount,
        SettledAt = r.SettledAt,
        Legs = r.Legs.Select(l => new TicketLegRecord
        {
            TicketId = l.TicketId,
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
            MarketProbability = l.MarketProbability,
            LineHit = l.LineHit
        }).ToList()
    };
}
