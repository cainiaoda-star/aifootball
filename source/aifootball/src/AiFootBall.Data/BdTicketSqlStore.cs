using AiFootBall.Core.Models;
using Dapper;
using Microsoft.Data.SqlClient;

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
        // 关开关：只允许草稿库 AiFootBall_BdTicketDev，禁止误写生产 AiFootBall。
        BdTicketDraftDb.GuardWriteTarget(_factory, BdTicketSwitch.Enabled);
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
            int? expectHint = null;
            if (leg.MatchId is long mid)
            {
                row = await conn.QueryFirstOrDefaultAsync<BdScoreRow>(new CommandDefinition(
                    @"SELECT TOP 1 HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                      FROM dbo.FbBdHistory
                      WHERE MatchId=@mid AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                      ORDER BY CapturedAt DESC",
                    new { mid }, cancellationToken: ct));
                if (row is null)
                {
                    expectHint = await conn.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
                        @"SELECT TOP 1 Expect FROM dbo.FbBdHistory WHERE MatchId=@mid ORDER BY CapturedAt DESC",
                        new { mid }, cancellationToken: ct));
                }
            }

            // 队名兜底：必须限期号或日期；命中行数≠1 → 视为不唯一，保持未结算。
            if (row is null && !string.IsNullOrWhiteSpace(leg.HomeTeam) && !string.IsNullOrWhiteSpace(leg.AwayTeam))
            {
                row = await ResolveUniqueTeamFallbackAsync(
                    conn, leg.HomeTeam!, leg.AwayTeam!, expectHint, ticket.PlanDate.Date, ct);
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
    /// 队名兜底：有期号则按 Expect；否则按 PlanDate±1 天的 EndTime。
    /// 候选完场行不是恰好 1 条时返回 null（整票保持 PENDING）。
    /// </summary>
    private static async Task<BdScoreRow?> ResolveUniqueTeamFallbackAsync(
        SqlConnection conn, string home, string away, int? expect, DateTime planDate, CancellationToken ct)
    {
        var dayFrom = planDate.Date.AddDays(-1);
        var dayTo = planDate.Date.AddDays(1);
        IReadOnlyList<BdScoreRow> rows;
        if (expect is int exp)
        {
            rows = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                  FROM dbo.FbBdHistory
                  WHERE HomeTeam=@h AND AwayTeam=@a
                    AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                    AND Expect=@exp",
                new { h = home, a = away, exp }, cancellationToken: ct))).ToList();
        }
        else
        {
            rows = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                  FROM dbo.FbBdHistory
                  WHERE HomeTeam=@h AND AwayTeam=@a
                    AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                    AND EndTime IS NOT NULL
                    AND CAST(EndTime AS date) >= @d0 AND CAST(EndTime AS date) <= @d1",
                new { h = home, a = away, d0 = dayFrom, d1 = dayTo }, cancellationToken: ct))).ToList();
        }

        return rows.Count == 1 ? rows[0] : null;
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
