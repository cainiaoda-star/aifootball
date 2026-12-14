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

/// <summary>内存替身：验证保存、读取、按票结算、重复保存；VOID 行为对齐 TicketRepository。</summary>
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
            var day = draft.PlanDate.Date;
            var key = (day, draft.PassType);
            long ticketId;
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
                ticketId = existingId;
            }
            else
            {
                ticketId = _nextId++;
                var rec = new TicketRecord
                {
                    TicketId = ticketId,
                    PlanDate = day,
                    Board = Boards.Bd,
                    PassType = draft.PassType,
                    LegCount = draft.LegCount,
                    BetCount = draft.BetCount,
                    Multiple = draft.Multiple,
                    BetAmount = draft.BetAmount,
                    Status = "PENDING",
                    Legs = MapLegs(ticketId, draft.Legs)
                };
                _byId[ticketId] = rec;
                _key[key] = ticketId;
            }

            // 与 TicketRepository 一致：同日其它 PENDING 且 PassType 不同的票标 VOID。
            foreach (var other in _byId.Values)
            {
                if (other.TicketId == ticketId) continue;
                if (other.PlanDate.Date != day) continue;
                if (string.Equals(other.PassType, draft.PassType, StringComparison.Ordinal)) continue;
                if (other.Status != "PENDING") continue;
                other.Status = BdTicketSavedRead.VoidStatus;
                other.SettledAt = DateTime.Now;
                _key.Remove((day, other.PassType));
            }

            return Task.FromResult(ticketId);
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
            // 排除 VOID；同键多行（含历史 VOID）取最新非 VOID TicketId。
            TicketRecord? best = null;
            foreach (var r in _byId.Values)
            {
                if (r.PlanDate.Date != planDate.Date) continue;
                if (!string.Equals(r.PassType, passType, StringComparison.Ordinal)) continue;
                if (string.Equals(r.Status, BdTicketSavedRead.VoidStatus, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (best is null || r.TicketId > best.TicketId)
                    best = r;
            }
            return Task.FromResult(best is null ? null : Clone(best));
        }
    }

    /// <summary>单测专用：把已有票标成 VOID（模拟票型切换后的审计行）。</summary>
    public void MarkVoid(long ticketId)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(ticketId, out var rec)) return;
            rec.Status = BdTicketSavedRead.VoidStatus;
            rec.SettledAt = DateTime.Now;
            _key.Remove((rec.PlanDate.Date, rec.PassType));
        }
    }

    /// <summary>单测专用：插入同键第二行（历史多行场景），不走 Upsert 唯一键覆盖。</summary>
    public long SeedRaw(TicketRecord record)
    {
        lock (_gate)
        {
            if (record.TicketId <= 0)
                record.TicketId = _nextId++;
            else if (record.TicketId >= _nextId)
                _nextId = record.TicketId + 1;
            _byId[record.TicketId] = record;
            if (!string.Equals(record.Status, BdTicketSavedRead.VoidStatus, StringComparison.OrdinalIgnoreCase))
                _key[(record.PlanDate.Date, record.PassType)] = record.TicketId;
            return record.TicketId;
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
