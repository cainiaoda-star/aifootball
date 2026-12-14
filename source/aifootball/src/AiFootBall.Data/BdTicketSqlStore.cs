using AiFootBall.Core.Models;
using Dapper;

namespace AiFootBall.Data;

/// <summary>
/// 北单票 SQL 台账：写/读 TicketPlan（Board=bd），按票结算用 FbBdHistory 比分 + ResultSp。
/// 不走竞彩 FbMatch 让球盘。不等于开启出票开关。
/// </summary>
public sealed class BdTicketSqlStore : IBdTicketStore
{
    private readonly TicketRepository _tickets;
    private readonly SqlConnectionFactory _factory;

    public BdTicketSqlStore(SqlConnectionFactory factory)
    {
        _factory = factory;
        _tickets = new TicketRepository(factory);
    }

    public BdTicketSqlStore(TicketRepository tickets, SqlConnectionFactory factory)
    {
        _tickets = tickets;
        _factory = factory;
    }

    public async Task<long> UpsertAsync(TicketDraft draft, CancellationToken ct = default)
    {
        if (!string.Equals(draft.Board, Boards.Bd, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("BdTicketSqlStore only accepts Board=bd");
        return await _tickets.UpsertAsync(draft, ct);
    }

    public Task<TicketRecord?> GetAsync(long ticketId, CancellationToken ct = default)
        => _tickets.GetAsync(ticketId, ct);

    public Task<TicketRecord?> GetByKeyAsync(DateTime planDate, string passType, CancellationToken ct = default)
        => _tickets.GetByKeyAsync(planDate, Boards.Bd, passType, ct);

    public async Task ApplySettlementAsync(long ticketId, BdTicketSettlement.Result result, CancellationToken ct = default)
    {
        if (result.Status is BdTicketSettlement.StatusPending) return;
        if (result.Status is not (BdTicketSettlement.StatusWon or BdTicketSettlement.StatusLost)) return;

        var ticket = await _tickets.GetAsync(ticketId, ct);
        if (ticket is null) return;
        if (!string.Equals(ticket.Board, Boards.Bd, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("refusing to settle non-bd ticket via BdTicketSqlStore");

        for (var i = 0; i < ticket.Legs.Count && i < result.LineHits.Count; i++)
            ticket.Legs[i].LineHit = result.LineHits[i];

        var won = result.Status == BdTicketSettlement.StatusWon;
        await _tickets.MarkSettledAsync(
            ticketId, ticket.Legs, won, result.HitLegCount ?? 0, result.PrizeAmount ?? 0m, ct);
    }

    /// <summary>
    /// 从 FbBdHistory 为各腿装载完场比分与开奖 SP。缺行则对应 Outcome 分数字段为空（整票保持 PENDING）。
    /// </summary>
    private sealed class BdScoreRow
    {
        public byte? Home { get; set; }
        public byte? Away { get; set; }
        public decimal? Sp { get; set; }
    }

    public async Task<List<BdTicketSettlement.LegOutcome>> LoadOutcomesAsync(TicketRecord ticket,
        CancellationToken ct = default)
    {
        var list = new List<BdTicketSettlement.LegOutcome>(ticket.Legs.Count);
        await using var conn = await _factory.OpenAsync(ct);
        foreach (var leg in ticket.Legs.OrderBy(l => l.Seq))
        {
            BdScoreRow? row = null;
            if (leg.MatchId is long mid)
            {
                row = await conn.QueryFirstOrDefaultAsync<BdScoreRow>(new CommandDefinition(
                    @"SELECT TOP 1 HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                      FROM dbo.FbBdHistory
                      WHERE MatchId=@mid AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                      ORDER BY CapturedAt DESC",
                    new { mid }, cancellationToken: ct));
            }
            if (row is null && !string.IsNullOrWhiteSpace(leg.HomeTeam) && !string.IsNullOrWhiteSpace(leg.AwayTeam))
            {
                row = await conn.QueryFirstOrDefaultAsync<BdScoreRow>(new CommandDefinition(
                    @"SELECT TOP 1 HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                      FROM dbo.FbBdHistory
                      WHERE HomeTeam=@h AND AwayTeam=@a AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                      ORDER BY CapturedAt DESC",
                    new { h = leg.HomeTeam, a = leg.AwayTeam }, cancellationToken: ct));
            }

            list.Add(new BdTicketSettlement.LegOutcome
            {
                HomeScore = row?.Home,
                AwayScore = row?.Away,
                ResultSp = row?.Sp
            });
        }
        return list;
    }

    /// <summary>
    /// 结算所有 PENDING 的北单票。缺比分/缺开奖 SP 的保持 PENDING。
    /// 不启用任何作业；调用方显式触发。
    /// </summary>
    public async Task<int> SettlePendingAsync(DateTime? until = null, CancellationToken ct = default)
    {
        var pending = await _tickets.GetPendingByBoardAsync(Boards.Bd, until, ct);
        var settled = 0;
        foreach (var ticket in pending)
        {
            var outcomes = await LoadOutcomesAsync(ticket, ct);
            var result = BdTicketSettlement.Settle(ticket, outcomes);
            if (result.Status == BdTicketSettlement.StatusPending) continue;
            await ApplySettlementAsync(ticket.TicketId, result, ct);
            settled++;
        }
        return settled;
    }
}
