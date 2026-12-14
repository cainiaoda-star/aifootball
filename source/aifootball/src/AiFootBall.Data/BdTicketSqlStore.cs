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
            if (leg.MatchId is long mid and > 0)
            {
                // MatchId：完场行必须恰好 1 条，禁止 TOP 1 猜。
                var byId = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                    @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                      FROM dbo.FbBdHistory
                      WHERE MatchId=@mid AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL",
                    new { mid }, cancellationToken: ct))).ToList();
                row = byId.Count == 1 ? byId[0] : null;

                // 期号提示：MatchId 对应的 Expect 也必须唯一，否则不拿去队名兜底。
                var expects = (await conn.QueryAsync<int>(new CommandDefinition(
                    @"SELECT DISTINCT Expect FROM dbo.FbBdHistory WHERE MatchId=@mid",
                    new { mid }, cancellationToken: ct))).ToList();
                if (expects.Count == 1) expectHint = expects[0];
            }

            // 队名兜底：有唯一期号则按 Expect；无期号则仅 PlanDate～PlanDate+1（北单跨夜，不含前一天）。
            // 候选完场行不是恰好 1 条 → null，整票 PENDING。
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
    /// 队名兜底：有期号则按 Expect；无期号则按 PlanDate 与次日 EndTime（收紧，不再含前一天）。
    /// 候选完场行不是恰好 1 条时返回 null（整票保持 PENDING）。
    /// </summary>
    private static async Task<BdScoreRow?> ResolveUniqueTeamFallbackAsync(
        SqlConnection conn, string home, string away, int? expect, DateTime planDate, CancellationToken ct)
    {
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
            var day0 = planDate.Date;
            var day1 = planDate.Date.AddDays(1);
            rows = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                  FROM dbo.FbBdHistory
                  WHERE HomeTeam=@h AND AwayTeam=@a
                    AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                    AND EndTime IS NOT NULL
                    AND CAST(EndTime AS date) >= @d0 AND CAST(EndTime AS date) <= @d1",
                new { h = home, a = away, d0 = day0, d1 = day1 }, cancellationToken: ct))).ToList();
        }

        return rows.Count == 1 ? rows[0] : null;
    }

    /// <summary>独立库保存证据行（显式保存后写入）。</summary>
    public async Task WriteDraftEvidenceAsync(long ticketId, TicketDraft draft, string? note = null,
        CancellationToken ct = default)
    {
        BdTicketDraftDb.GuardWriteTarget(_factory, BdTicketSwitch.Enabled);
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            @"INSERT INTO dbo.BdTicketDraftEvidence
                (TicketId, PlanDate, PassType, LegCount, BetCount, BetAmount, Note)
              VALUES (@TicketId, @PlanDate, @PassType, @LegCount, @BetCount, @BetAmount, @Note)",
            new
            {
                TicketId = ticketId,
                PlanDate = draft.PlanDate.Date,
                draft.PassType,
                draft.LegCount,
                draft.BetCount,
                draft.BetAmount,
                Note = note ?? "explicit-save-draft"
            }, cancellationToken: ct));
    }

    public async Task<object?> GetLatestDraftEvidenceAsync(DateTime? planDate = null, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        if (planDate is DateTime d)
        {
            return await conn.QueryFirstOrDefaultAsync(new CommandDefinition(
                @"SELECT TOP 1 EvidenceId, TicketId, PlanDate, PassType, LegCount, BetCount, BetAmount, SavedAt, Note
                  FROM dbo.BdTicketDraftEvidence WHERE PlanDate=@d ORDER BY EvidenceId DESC",
                new { d = d.Date }, cancellationToken: ct));
        }
        return await conn.QueryFirstOrDefaultAsync(new CommandDefinition(
            @"SELECT TOP 1 EvidenceId, TicketId, PlanDate, PassType, LegCount, BetCount, BetAmount, SavedAt, Note
              FROM dbo.BdTicketDraftEvidence ORDER BY EvidenceId DESC",
            cancellationToken: ct));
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
