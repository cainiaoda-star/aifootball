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
                // MatchId 禁止裸查，且必须再限本票日期窗口（不得用窗口外的「全局唯一 Expect」）。
                var d0 = BdTicketSettleScope.DateFrom(ticket.PlanDate);
                var d1 = BdTicketSettleScope.DateTo(ticket.PlanDate);

                // 本票期号：仅统计本票窗口内的 Expect；恰好 1 个才可用。
                var expects = (await conn.QueryAsync<int>(new CommandDefinition(
                    @"SELECT DISTINCT Expect FROM dbo.FbBdHistory
                      WHERE MatchId=@mid
                        AND EndTime IS NOT NULL
                        AND CAST(EndTime AS date) >= @d0 AND CAST(EndTime AS date) <= @d1",
                    new { mid, d0, d1 }, cancellationToken: ct))).ToList();

                IReadOnlyList<BdScoreRow> byId;
                if (expects.Count == 1)
                {
                    expectHint = expects[0];
                    // 本票期号 + 本票日期（双重限定）
                    byId = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                        @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                          FROM dbo.FbBdHistory
                          WHERE MatchId=@mid AND Expect=@exp
                            AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                            AND EndTime IS NOT NULL
                            AND CAST(EndTime AS date) >= @d0 AND CAST(EndTime AS date) <= @d1",
                        new { mid, exp = expectHint.Value, d0, d1 }, cancellationToken: ct))).ToList();
                }
                else
                {
                    // 窗口内无唯一期号 → 仅本票日期；Expect 提示作废。
                    expectHint = null;
                    byId = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                        @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                          FROM dbo.FbBdHistory
                          WHERE MatchId=@mid
                            AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                            AND EndTime IS NOT NULL
                            AND CAST(EndTime AS date) >= @d0 AND CAST(EndTime AS date) <= @d1",
                        new { mid, d0, d1 }, cancellationToken: ct))).ToList();
                }

                row = byId.Count == 1 ? byId[0] : null;
            }

            // 队名兜底：有唯一期号则按 Expect；无期号则锁定日期窗口（BdTicketSettleScope）。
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
    /// 队名兜底：有期号则 Expect + 本票日期窗口；无期号则仅本票日期窗口。
    /// 候选完场行不是恰好 1 条时返回 null（整票保持 PENDING）。
    /// </summary>
    private static async Task<BdScoreRow?> ResolveUniqueTeamFallbackAsync(
        SqlConnection conn, string home, string away, int? expect, DateTime planDate, CancellationToken ct)
    {
        IReadOnlyList<BdScoreRow> rows;
        var day0 = BdTicketSettleScope.DateFrom(planDate);
        var day1 = BdTicketSettleScope.DateTo(planDate);
        if (expect is int exp)
        {
            // 期号路径也再限本票日期：同期同名但窗口外完场不得结算。
            rows = (await conn.QueryAsync<BdScoreRow>(new CommandDefinition(
                @"SELECT HomeScore AS Home, AwayScore AS Away, ResultSp AS Sp
                  FROM dbo.FbBdHistory
                  WHERE HomeTeam=@h AND AwayTeam=@a
                    AND HomeScore IS NOT NULL AND AwayScore IS NOT NULL
                    AND Expect=@exp
                    AND EndTime IS NOT NULL
                    AND CAST(EndTime AS date) >= @d0 AND CAST(EndTime AS date) <= @d1",
                new { h = home, a = away, exp, d0 = day0, d1 = day1 }, cancellationToken: ct))).ToList();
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

    /// <summary>
    /// 最新草稿证据。只认对应 TicketPlan 仍非 VOID 的行——证据若仍指向已被票型切换作废的票，不当作现行草稿。
    /// </summary>
    public async Task<object?> GetLatestDraftEvidenceAsync(DateTime? planDate = null, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        if (planDate is DateTime d)
        {
            return await conn.QueryFirstOrDefaultAsync(new CommandDefinition(
                @"SELECT TOP 1 e.EvidenceId, e.TicketId, e.PlanDate, e.PassType, e.LegCount, e.BetCount, e.BetAmount, e.SavedAt, e.Note
                  FROM dbo.BdTicketDraftEvidence e
                  INNER JOIN dbo.TicketPlan t ON t.TicketId = e.TicketId
                  WHERE e.PlanDate=@d AND t.Status <> 'VOID'
                  ORDER BY e.EvidenceId DESC",
                new { d = d.Date }, cancellationToken: ct));
        }
        return await conn.QueryFirstOrDefaultAsync(new CommandDefinition(
            @"SELECT TOP 1 e.EvidenceId, e.TicketId, e.PlanDate, e.PassType, e.LegCount, e.BetCount, e.BetAmount, e.SavedAt, e.Note
              FROM dbo.BdTicketDraftEvidence e
              INNER JOIN dbo.TicketPlan t ON t.TicketId = e.TicketId
              WHERE t.Status <> 'VOID'
              ORDER BY e.EvidenceId DESC",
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
