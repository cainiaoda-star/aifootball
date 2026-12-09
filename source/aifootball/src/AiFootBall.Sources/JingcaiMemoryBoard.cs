using AiFootBall.Core.Models.Candidate;

namespace AiFootBall.Sources;

/// <summary>
/// 与正式库同一份提交契约的进程内棋盘。用来核对字段、重复、中断和结算。
/// 它不是数据库通过。
/// </summary>
public sealed class JingcaiMemoryBoard : IJingcaiBoard
{
    readonly object _gate = new();
    readonly Dictionary<string, State> _runs = new(StringComparer.Ordinal);

    public Task<JingcaiCommitOutcome> CommitAsync(JingcaiCommit commit, CancellationToken ct)
    {
        lock (_gate)
        {
            var key = Key(commit.SalesDate, commit.RunId);
            if (commit.Fault == "before-commit")
                throw new JingcaiSaveInterruptException();
            if (_runs.TryGetValue(key, out var existing))
            {
                if (!Same(existing.Rows, commit.Rows))
                    return Task.FromResult(new JingcaiCommitOutcome
                    {
                        Status = "blocked:duplicate-content",
                        View = ViewOf(existing, true)
                    });
                if (!existing.Published)
                {
                    existing.Published = true;
                    return Task.FromResult(new JingcaiCommitOutcome
                    {
                        Status = commit.DesiredStatus,
                        View = ViewOf(existing, true)
                    });
                }
                return Task.FromResult(new JingcaiCommitOutcome
                {
                    Status = "idempotent",
                    View = ViewOf(existing, true)
                });
            }
            var state = new State
            {
                SalesDate = commit.SalesDate.Date,
                RunId = commit.RunId,
                Rows = commit.Rows.Select(Copy).ToList(),
                Published = commit.Fault != "before-publish"
            };
            _runs[key] = state;
            if (commit.Fault == "before-publish")
                throw new JingcaiSaveInterruptException();
            return Task.FromResult(new JingcaiCommitOutcome
            {
                Status = commit.DesiredStatus,
                View = ViewOf(state, true)
            });
        }
    }

    public Task<JingcaiBoardView> ReadAsync(DateTime salesDate, string runId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (!_runs.TryGetValue(Key(salesDate, runId), out var state))
                return Task.FromResult(new JingcaiBoardView { RunId = runId, SalesDate = salesDate.Date });
            return Task.FromResult(ViewOf(state, state.Published));
        }
    }

    public Task<string> SettleAsync(JingcaiSettle settle, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_runs.TryGetValue(Key(settle.SalesDate, settle.RunId), out var state))
                return Task.FromResult("blocked:not-saved");
            var row = state.Rows.FirstOrDefault(r => r.Play == settle.Play);
            if (row == null) return Task.FromResult("blocked:not-saved");
            if (settle.State == "cancelled")
            {
                row.Settle = "void:cancelled";
                return Task.FromResult(row.Settle);
            }
            if (settle.State == "unfinished" || settle.Home is null || settle.Away is null)
            {
                row.Settle = "unsettled";
                return Task.FromResult(row.Settle);
            }
            if (row.Settle.Length > 0)
                return Task.FromResult("duplicate-settle:" + row.Settle);
            row.Settle = JingcaiOfficialChain.Score(settle.Play, row.Option, settle.Home, settle.Away, settle.Handicap ?? row.Handicap);
            return Task.FromResult(row.Settle);
        }
    }

    static bool Same(IReadOnlyList<JingcaiSavedRow> left, IReadOnlyList<JingcaiSavedRow> right)
    {
        if (left.Count != right.Count) return false;
        foreach (var row in left)
        {
            var other = right.FirstOrDefault(x => x.Play == row.Play);
            if (other == null || !JingcaiOfficialSave.SameContent(row, other))
                return false;
        }
        return true;
    }

    static JingcaiSavedRow Copy(JingcaiSavedRow row) => new()
    {
        Play = row.Play,
        Option = row.Option,
        Probability = row.Probability,
        Odds = row.Odds,
        Ev = row.Ev,
        ModelEv = row.ModelEv,
        Handicap = row.Handicap,
        HandicapSource = row.HandicapSource,
        MatchId = row.MatchId,
        RunId = row.RunId,
        SalesDate = row.SalesDate,
        DecisionAt = row.DecisionAt,
        Kickoff = row.Kickoff,
        ModelVersion = row.ModelVersion,
        EvidenceId = row.EvidenceId,
        Settle = row.Settle
    };

    static JingcaiBoardView ViewOf(State state, bool published) => new()
    {
        Published = published && state.Published,
        RunId = state.RunId,
        SalesDate = state.SalesDate,
        Rows = state.Rows
    };

    static string Key(DateTime sales, string runId) => sales.Date.ToString("yyyyMMdd") + "|" + runId;

    sealed class State
    {
        public DateTime SalesDate { get; set; }
        public string RunId { get; set; } = "";
        public List<JingcaiSavedRow> Rows { get; set; } = new();
        public bool Published { get; set; }
    }
}

public sealed class JingcaiClosedBoard : IJingcaiBoard
{
    public static readonly JingcaiClosedBoard Instance = new();

    public Task<JingcaiCommitOutcome> CommitAsync(JingcaiCommit commit, CancellationToken ct)
        => throw new InvalidOperationException("public-chain-must-not-commit");

    public Task<JingcaiBoardView> ReadAsync(DateTime salesDate, string runId, CancellationToken ct)
        => throw new InvalidOperationException("public-chain-must-not-commit");

    public Task<string> SettleAsync(JingcaiSettle settle, CancellationToken ct)
        => throw new InvalidOperationException("public-chain-must-not-commit");
}
