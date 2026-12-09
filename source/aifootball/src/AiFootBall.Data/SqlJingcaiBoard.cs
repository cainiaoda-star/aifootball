using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>
/// 隔离验收用的正式仓储适配器。提交顺序是开轮、写入、最后才发布。
/// 中断留在 running，榜面不选它。相同内容重试只补发布，不另开一轮覆盖历史。
/// </summary>
public sealed class SqlJingcaiBoard : IJingcaiBoard
{
    readonly SqlConnectionFactory _db;
    readonly MilkPickRepository _milk;
    readonly SemaphoreSlim _gate = new(1, 1);

    public SqlJingcaiBoard(SqlConnectionFactory db, BettingRepository bets, MilkPickRepository milk)
    {
        _ = bets;
        _db = db;
        _milk = milk;
    }

    public async Task<JingcaiCommitOutcome> CommitAsync(JingcaiCommit commit, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await IsolateChainSchema.EnsureAsync(_db, ct);
            if (commit.Fault == "before-commit")
                throw new JingcaiSaveInterruptException();
            var existing = await ReadAsync(commit.SalesDate, commit.RunId, ct);
            if (existing.Rows.Count > 0 || existing.Published)
            {
                if (existing.Rows.Any(row => commit.Rows.All(saved => saved.Play != row.Play || !SameRow(row, saved))))
                    return new JingcaiCommitOutcome { Status = "blocked:duplicate-content", View = existing };
                var missing = commit.Rows.Where(row => existing.Rows.All(saved => saved.Play != row.Play)).Select(row => row.Play).ToList();
                if (missing.Count > 0)
                    await _milk.SaveDayAsync(commit.SalesDate,
                        commit.Milk.Where(pick => missing.Contains(pick.PlayType)).ToList(),
                        commit.RunId, ct, replaceUnsettled: false);
                if (existing.Published && missing.Count == 0)
                    return new JingcaiCommitOutcome { Status = "idempotent", View = existing };
                return await PublishWhenReadable(commit, ct);
            }
            await EnsureMatch(commit, ct);
            await _milk.StartRunAsync(new MilkRun
            {
                RunId = commit.RunId,
                StartedAt = commit.DecisionAt,
                RawMatches = 1,
                SalesDates = new[] { commit.SalesDate.Date },
                VersionTag = commit.ModelVersion
            }, commit.SalesDate, "rewrite", "jingcai-chain", ct);
            await _milk.SaveDayAsync(commit.SalesDate, commit.Milk, commit.RunId, ct);
            if (commit.Fault == "before-publish")
                throw new JingcaiSaveInterruptException();
            return await PublishWhenReadable(commit, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JingcaiBoardView> ReadAsync(DateTime salesDate, string runId, CancellationToken ct)
    {
        await IsolateChainSchema.EnsureAsync(_db, ct);
        await using var conn = await _db.OpenAsync(ct);
        var status = await conn.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            "SELECT Status FROM dbo.FbMilkRun WHERE RunId=@run",
            new { run = runId }, cancellationToken: ct));
        var milk = (await conn.QueryAsync<MilkFace>(new CommandDefinition(
            @"SELECT p.PlayType, p.OptionCode, p.Odds, p.ModelProbability, p.Ev, p.MatchId,
                     p.MatchTime, p.ModelVersion, p.DivergenceNote, r.StartedAt
              FROM dbo.FbMilkPick p
              LEFT JOIN dbo.FbMilkRun r ON r.RunId = p.RunId
              WHERE p.RunId=@run AND p.PickDate=@d",
            new { run = runId, d = salesDate.Date }, cancellationToken: ct))).ToList();
        var rows = milk.Select(row => Map(row, runId, salesDate)).ToList();
        return new JingcaiBoardView
        {
            Published = string.Equals(status, MilkRunStatus.Success, StringComparison.Ordinal),
            RunId = runId,
            SalesDate = salesDate.Date,
            Rows = rows
        };
    }

    public async Task<string> SettleAsync(JingcaiSettle settle, CancellationToken ct)
    {
        await IsolateChainSchema.EnsureAsync(_db, ct);
        var view = await ReadAsync(settle.SalesDate, settle.RunId, ct);
        var row = view.Rows.FirstOrDefault(r => r.Play == settle.Play);
        if (row == null) return "blocked:not-saved";
        if (settle.State == "cancelled") return "void:cancelled";
        if (settle.State == "unfinished" || settle.Home is null || settle.Away is null) return "unsettled";
        await using var conn = await _db.OpenAsync(ct);
        var prior = await conn.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
            "SELECT SettledAt FROM dbo.FbMilkPick WHERE RunId=@run AND PlayType=@play AND MatchId=@id",
            new { run = settle.RunId, play = settle.Play, id = row.MatchId }, cancellationToken: ct));
        var text = JingcaiOfficialChain.Score(settle.Play, row.Option, settle.Home, settle.Away, settle.Handicap ?? row.Handicap);
        if (prior is not null) return "duplicate-settle:" + text;
        await conn.ExecuteAsync(new CommandDefinition(
            @"UPDATE dbo.FbMilkPick
              SET Hit=@hit, ActualScore=@score, ActualGoals=@goals, SettledAt=SYSDATETIME()
              WHERE RunId=@run AND PlayType=@play AND MatchId=@id AND SettledAt IS NULL",
            new
            {
                hit = text == "hit",
                score = settle.Home + ":" + settle.Away,
                goals = settle.Home + settle.Away,
                run = settle.RunId,
                play = settle.Play,
                id = row.MatchId
            }, cancellationToken: ct));
        return text;
    }

    async Task<JingcaiCommitOutcome> PublishWhenReadable(JingcaiCommit commit, CancellationToken ct)
    {
        var stored = await ReadAsync(commit.SalesDate, commit.RunId, ct);
        if (!stored.Published && !Same(stored.Rows, commit.Rows))
            return new JingcaiCommitOutcome { Status = "blocked:stored-face-mismatch", View = stored };
        var marked = await Publish(commit, ct);
        var visible = await ReadAsync(commit.SalesDate, commit.RunId, ct);
        if (marked < 1 || !visible.Published || !Same(visible.Rows, commit.Rows))
            return new JingcaiCommitOutcome { Status = "blocked:not-readable", View = visible };
        return new JingcaiCommitOutcome { Status = commit.DesiredStatus, View = visible };
    }

    async Task<int> Publish(JingcaiCommit commit, CancellationToken ct)
    {
        return await _milk.PublishRunAsync(commit.RunId,
            new[] { new MilkRunDateCount { SalesDate = commit.SalesDate.Date, PickCount = commit.Milk.Count } },
            1, 0, 0, commit.Milk.Count, "jingcai-chain", ct);
    }

    async Task EnsureMatch(JingcaiCommit commit, CancellationToken ct)
    {
        await using var conn = await _db.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "IF NOT EXISTS (SELECT 1 FROM dbo.FbMatch WHERE MatchId=@id) "
            + "INSERT INTO dbo.FbMatch (MatchId, LeagueName, MatchTime, HomeTeamName, AwayTeamName, HomeScore, AwayScore, Status, Handicap, ResultSpf) "
            + "VALUES (@id, N'德甲', @time, N'探针主', N'探针客', 1, 0, 3, @hcp, '3');";
        var id = cmd.CreateParameter(); id.ParameterName = "@id"; id.Value = commit.MatchId; cmd.Parameters.Add(id);
        var time = cmd.CreateParameter(); time.ParameterName = "@time"; time.Value = commit.Kickoff; cmd.Parameters.Add(time);
        var hcp = cmd.CreateParameter(); hcp.ParameterName = "@hcp";
        hcp.Value = (object?)commit.Rows.FirstOrDefault(r => r.Play == "NSPF")?.Handicap ?? DBNull.Value;
        cmd.Parameters.Add(hcp);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    static bool Same(IReadOnlyList<JingcaiSavedRow> left, IReadOnlyList<JingcaiSavedRow> right)
    {
        if (left.Count != right.Count) return false;
        foreach (var row in left)
        {
            var other = right.FirstOrDefault(x => x.Play == row.Play);
            if (other == null || !SameRow(row, other)) return false;
        }
        return true;
    }

    static bool SameRow(JingcaiSavedRow left, JingcaiSavedRow right)
        => OfficialTicketFace.SameStored(left, right);

    internal static JingcaiSavedRow Map(MilkFace row, string runId, DateTime sales)
    {
        var note = ParseNote(row.DivergenceNote);
        var probability = row.ModelProbability / 100m;
        var modelEv = row.Ev;
        return new JingcaiSavedRow
        {
            Play = row.PlayType,
            Option = row.OptionCode,
            Probability = (double)probability,
            Odds = row.Odds,
            Ev = modelEv,
            ModelEv = modelEv,
            Handicap = note.Handicap,
            HandicapSource = note.Source,
            MatchId = row.MatchId,
            RunId = runId,
            SalesDate = sales.Date,
            DecisionAt = row.StartedAt ?? default,
            Kickoff = row.MatchTime ?? default,
            ModelVersion = row.ModelVersion ?? "",
            EvidenceId = note.Evidence
        };
    }

    internal static (decimal? Handicap, string Source, string Evidence) ParseNote(string? note)
        => OfficialTicketFace.ParseNote(note);

    internal sealed class MilkFace
    {
        public string PlayType { get; set; } = "";
        public string OptionCode { get; set; } = "";
        public decimal Odds { get; set; }
        public decimal ModelProbability { get; set; }
        public decimal Ev { get; set; }
        public long MatchId { get; set; }
        public DateTime? MatchTime { get; set; }
        public string? ModelVersion { get; set; }
        public string? DivergenceNote { get; set; }
        public DateTime? StartedAt { get; set; }
    }

}

/// <summary>隔离探针的固定场次。选择器不在这里。</summary>
public static class JingcaiChainProbeMatch
{
    public const long MatchId = 99000020;
    public const string MatchNo = "链9001";
    public const decimal Handicap = -1m;
}
