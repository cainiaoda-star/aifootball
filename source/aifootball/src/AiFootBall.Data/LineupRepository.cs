using AiFootBall.Core.Models;
using Dapper;

namespace AiFootBall.Data;

/// <summary>预计阵容 / 首发 / 替补 / 伤停仓储（仅写未开赛赛前快照，不覆盖已开赛场次）。</summary>
public sealed class LineupRepository
{
    private readonly SqlConnectionFactory _factory;

    public LineupRepository(SqlConnectionFactory factory) => _factory = factory;

    /// <summary>取未来指定小时内待采阵容的受注场次（优先尚未采过或距上次采样超过 recheckMinutes）。</summary>
    public async Task<List<long>> GetUpcomingMatchIdsAsync(
        double hoursAhead = 24, int recheckMinutes = 120, int limit = 40, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<long>(new CommandDefinition(
            @"SELECT TOP (@limit) m.MatchId
              FROM (SELECT DISTINCT MatchId FROM dbo.BettingCard WHERE MatchId IS NOT NULL) c
              JOIN dbo.FbMatch m ON m.MatchId = c.MatchId
              LEFT JOIN (
                  SELECT MatchId, MAX(CapturedAt) AS LastAt
                  FROM dbo.FbMatchLineup
                  GROUP BY MatchId
              ) l ON l.MatchId = m.MatchId
              WHERE m.MatchTime >= DATEADD(MINUTE, 5, SYSDATETIME())
                AND m.MatchTime <= DATEADD(MINUTE, @mins, SYSDATETIME())
                AND (l.LastAt IS NULL OR l.LastAt < DATEADD(MINUTE, -@recheck, SYSDATETIME()))
              ORDER BY m.MatchTime ASC",
            new
            {
                limit = Math.Clamp(limit, 1, 200),
                mins = (int)Math.Max(30, Math.Round(hoursAhead * 60)),
                recheck = Math.Max(15, recheckMinutes)
            }, cancellationToken: ct));
        return rows.ToList();
    }

    /// <summary>写入/刷新单场未开赛阵容快照（开赛后禁止写入或覆盖，防止赛后数据混入赛前）。</summary>
    public async Task<int> ReplacePreKickAsync(MatchLineupResult lineup, CancellationToken ct = default)
    {
        if (!lineup.Found || lineup.Players.Count == 0) return 0;

        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var matchTime = await conn.ExecuteScalarAsync<DateTime?>(new CommandDefinition(
            "SELECT MatchTime FROM dbo.FbMatch WHERE MatchId = @mid",
            new { mid = lineup.MatchId }, tx, cancellationToken: ct));
        if (matchTime is null || DateTime.Now >= matchTime.Value)
        {
            await tx.RollbackAsync(ct);
            return 0;
        }

        await conn.ExecuteAsync(new CommandDefinition(
            "DELETE FROM dbo.FbMatchLineup WHERE MatchId = @mid",
            new { mid = lineup.MatchId }, tx, cancellationToken: ct));

        var now = DateTime.Now;
        var rows = lineup.Players.Select(p => new
        {
            p.MatchId,
            Side = p.Side.ToString(),
            p.Role,
            p.PlayerId,
            p.PlayerName,
            p.ShirtNo,
            p.Position,
            p.Reason,
            p.Formation,
            CapturedAt = now
        }).ToList();

        var inserted = await conn.ExecuteAsync(new CommandDefinition(
            @"INSERT INTO dbo.FbMatchLineup
                  (MatchId, Side, Role, PlayerId, PlayerName, ShirtNo, Position, Reason, Formation, CapturedAt)
              VALUES (@MatchId, @Side, @Role, @PlayerId, @PlayerName, @ShirtNo, @Position, @Reason, @Formation, @CapturedAt)",
            rows, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
        return inserted;
    }

    public async Task<List<MatchLineupPlayer>> GetByMatchAsync(long matchId, CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<MatchLineupPlayer>(new CommandDefinition(
            @"SELECT MatchId, Side, Role, PlayerId, PlayerName, ShirtNo, Position, Reason, Formation, CapturedAt
              FROM dbo.FbMatchLineup
              WHERE MatchId = @mid
              ORDER BY Side DESC, CASE Role WHEN 'starter' THEN 0 WHEN 'sub' THEN 1 ELSE 2 END, Id",
            new { mid = matchId }, cancellationToken: ct));
        return rows.ToList();
    }
}
