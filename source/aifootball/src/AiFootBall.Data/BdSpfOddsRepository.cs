using AiFootBall.Core.Models;
using Dapper;

namespace AiFootBall.Data;

/// <summary>Northbound handicap SPF three-way SP pre-kick snapshots (FbBdSpfOddsHistory).</summary>
public sealed class BdSpfOddsRepository
{
    private readonly SqlConnectionFactory _factory;

    public BdSpfOddsRepository(SqlConnectionFactory factory) => _factory = factory;

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        await using var conn = await _factory.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            @"IF OBJECT_ID('dbo.FbBdSpfOddsHistory') IS NULL
              CREATE TABLE dbo.FbBdSpfOddsHistory
              (
                  MatchId BIGINT NOT NULL,
                  CapturedAt DATETIME2(0) NOT NULL,
                  Expect NVARCHAR(20) NULL,
                  MatchNo NVARCHAR(20) NOT NULL,
                  Handicap DECIMAL(4,2) NULL,
                  SpHome DECIMAL(8,2) NOT NULL,
                  SpDraw DECIMAL(8,2) NOT NULL,
                  SpAway DECIMAL(8,2) NOT NULL,
                  EndTime DATETIME2(0) NULL,
                  KickoffTime DATETIME2(0) NULL,
                  IsLastPreCutoff BIT NOT NULL CONSTRAINT DF_FbBdSpfOddsHistory_IsLastPreCutoff DEFAULT(0),
                  CONSTRAINT PK_FbBdSpfOddsHistory PRIMARY KEY (MatchId, CapturedAt)
              );
              IF OBJECT_ID('dbo.FbBdSpfOddsHistory') IS NOT NULL
                 AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_FbBdSpfOddsHistory_LastPreCutoff'
                                 AND object_id = OBJECT_ID('dbo.FbBdSpfOddsHistory'))
                CREATE INDEX IX_FbBdSpfOddsHistory_LastPreCutoff ON dbo.FbBdSpfOddsHistory (MatchId)
                WHERE IsLastPreCutoff = 1;",
            cancellationToken: ct));

        await conn.ExecuteAsync(new CommandDefinition(
            @"IF OBJECT_ID('dbo.FbBdSpfPick') IS NOT NULL
                AND COL_LENGTH('dbo.FbBdSpfPick','HandicapOddsCapturedAt') IS NULL
              ALTER TABLE dbo.FbBdSpfPick ADD HandicapOddsCapturedAt DATETIME2(0) NULL;",
            cancellationToken: ct));
    }

    public async Task<int> SavePreKickSnapshotsAsync(IReadOnlyList<BdSpfOddsSnapshot> snapshots, CancellationToken ct = default)
    {
        var rows = snapshots
            .Where(s => BdSpfOddsSnapshotRules.ShouldPersist(
                s.CapturedAt, s.KickoffTime, s.SpHome, s.SpDraw, s.SpAway))
            .ToList();
        if (rows.Count == 0) return 0;

        await using var conn = await _factory.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var matchIds = rows.Select(r => r.MatchId).Distinct().ToArray();
        var caps = rows.Select(r => r.CapturedAt).Distinct().ToArray();
        await conn.ExecuteAsync(new CommandDefinition(
            @"DELETE FROM dbo.FbBdSpfOddsHistory WHERE MatchId IN @ids AND CapturedAt IN @caps",
            new { ids = matchIds, caps }, tx, cancellationToken: ct));

        var inserted = 0;
        foreach (var s in rows)
        {
            var isLastPreCutoff = BdSpfOddsSnapshotRules.IsAtOrBeforeSaleEnd(s.CapturedAt, s.EndTime);
            if (isLastPreCutoff)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    @"UPDATE dbo.FbBdSpfOddsHistory SET IsLastPreCutoff = 0
                      WHERE MatchId = @mid AND IsLastPreCutoff = 1",
                    new { mid = s.MatchId }, tx, cancellationToken: ct));
            }

            inserted += await conn.ExecuteAsync(new CommandDefinition(
                @"INSERT INTO dbo.FbBdSpfOddsHistory
                    (MatchId, CapturedAt, Expect, MatchNo, Handicap, SpHome, SpDraw, SpAway,
                     EndTime, KickoffTime, IsLastPreCutoff)
                  VALUES (@MatchId, @CapturedAt, @Expect, @MatchNo, @Handicap, @SpHome, @SpDraw, @SpAway,
                          @EndTime, @KickoffTime, @IsLastPreCutoff)",
                new
                {
                    s.MatchId,
                    s.CapturedAt,
                    s.Expect,
                    s.MatchNo,
                    s.Handicap,
                    s.SpHome,
                    s.SpDraw,
                    s.SpAway,
                    s.EndTime,
                    s.KickoffTime,
                    IsLastPreCutoff = isLastPreCutoff ? 1 : 0
                }, tx, cancellationToken: ct));
        }

        await tx.CommitAsync(ct);
        return inserted;
    }
}