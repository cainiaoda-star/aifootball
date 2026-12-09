using System.Globalization;
using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;

namespace AiFootBall.Sources;

/// <summary>
/// 竞彩三条正式链共用的时序。决策必须在开球前，结算必须在开球后。
/// 不用当天机器时间凑赛前。隔离白名单才调用保存；公开候选开关保持关闭。
/// </summary>
public static class JingcaiOfficialSave
{
    public readonly record struct Clock(DateTime DecisionAt, DateTime Kickoff, DateTime SettleAt);

    public static Clock Frozen(DateTime salesDate)
    {
        var sales = salesDate.Date;
        var kickoff = sales.AddDays(1).AddHours(3).AddMinutes(30);
        return new Clock(sales.AddHours(10), kickoff, kickoff.AddHours(3));
    }

    public static string ClockStatus(DateTime decisionAt, DateTime kickoff, DateTime settleAt)
    {
        if (decisionAt >= kickoff) return "blocked:decision-after-kickoff";
        if (settleAt < kickoff) return "blocked:settle-before-kickoff";
        return "clock-ok";
    }

    public const string ModelEvName = "modelEv=p_model*odds-1";
    public const string OldEvColumn = "tickets.tsv 的 ev 列就是这个 modelEv，没有另写旧基线";

    public static readonly string[] PageDecisions =
    {
        "决策日、受注日、开球日分开放，不并成一个日期",
        "票面要显示的期望值名称是 modelEv=p_model*odds-1",
        "若要另列旧基线，由页面决定；本包不改 tickets.tsv 的 ev 列",
        "大奶落库概率是百分数，模型内部是 0 到 1"
    };

    public readonly record struct Line(string Play, string Option, decimal Odds, double Probability, bool HasHandicap, decimal Handicap, string HandicapSource = "");

    public readonly record struct Quote(string Play, string Option, decimal Odds, double Probability, bool HasHandicap, decimal Handicap, string HandicapSource = "captured-at");

    public readonly record struct Input(
        DateTime SalesDate,
        DateTime DecisionAt,
        DateTime Kickoff,
        DateTime SettleAt,
        string RunId,
        long MatchId,
        string MatchNo,
        bool CandidateEnabled,
        bool IsolateWhitelist,
        bool CollectCalled,
        IReadOnlyList<Line> Lines,
        IReadOnlyList<Quote>? Quotes = null,
        DateTime ObservedAt = default,
        DateTime OddsAt = default,
        string ModelVersion = "",
        string EvidenceId = "",
        string Fault = "");

    public readonly record struct Prepared(
        string Status,
        RecommendationRecord? Recommendation,
        IReadOnlyList<MilkPick> Milk);

    public static decimal ModelEv(double probability, decimal odds)
        => (decimal)probability * odds - 1m;

    public static Prepared Prepare(Input input, string modelVersion, string evidence = "")
    {
        var status = Gate(input);
        if (status != "ready") return new Prepared(status, null, Array.Empty<MilkPick>());
        Line? Find(string play)
        {
            foreach (var line in input.Lines)
                if (line.Play == play) return line;
            return null;
        }
        var spf = Find("SPF");
        var nspf = Find("NSPF");
        RecommendationRecord? recommendation = spf is null && nspf is null ? null : new RecommendationRecord
        {
            Board = Boards.Jc,
            Expect = "胜",
            MatchId = input.MatchId,
            MatchNo = input.MatchNo,
            HomeTeam = "探针主",
            AwayTeam = "探针客",
            MatchTime = input.Kickoff,
            RecResult = spf is Line s && s.Option.Length > 0 ? s.Option[0] : null,
            IsCoverAll = false,
            Confidence = spf is Line c ? (decimal)c.Probability : null,
            SignalLevel = 1,
            SignalDesc = "isolate-chain;k-source=" + (nspf is Line k && k.HandicapSource.Length > 0 ? k.HandicapSource : "captured-at"),
            RecHandicap = nspf is Line n && n.Option.Length > 0 ? n.Option[0] : null,
            Handicap = nspf is Line h ? h.Handicap : null,
            RecDate = input.SalesDate.Date,
            PickOdds = spf is Line o ? o.Odds : null,
            ModelTag = modelVersion
        };
        MilkPick Pick(Line line, string evidenceId) => new()
        {
            MatchId = input.MatchId,
            MatchNo = input.MatchNo,
            LeagueName = "德甲",
            HomeTeam = "探针主",
            AwayTeam = "探针客",
            MatchTime = input.Kickoff,
            PlayType = line.Play,
            OptionCode = line.Option,
            OptionName = line.Option,
            Odds = line.Odds,
            ModelProbability = (decimal)line.Probability * 100m,
            Ev = ModelEv(line.Probability, line.Odds),
            ModelEv = ModelEv(line.Probability, line.Odds),
            ModelVersion = modelVersion,
            DivergenceNote = Note(line, evidenceId)
        };
        var milk = new List<MilkPick>();
        foreach (var play in PlayOrder)
            if (Find(play) is Line line) milk.Add(Pick(line, evidence));
        return new Prepared(status, recommendation, milk);
    }

    public static string Gate(Input input)
    {
        if (input.CollectCalled) return "blocked:collect-called";
        if (input.CandidateEnabled) return "blocked:candidate-enabled";
        if (!input.IsolateWhitelist) return "blocked:public-save-closed";
        var clock = ClockStatus(input.DecisionAt, input.Kickoff, input.SettleAt);
        if (clock != "clock-ok") return clock;
        if (string.IsNullOrWhiteSpace(input.RunId)) return "blocked:run-id-missing";
        if (input.SalesDate.Date != input.DecisionAt.Date) return "blocked:sales-date";
        if (input.Lines.Count == 0) return "empty-board";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in input.Lines)
        {
            if (line.Play == "BQ") return "blocked:half-full-joint-missing";
            if (line.Play is not ("SPF" or "NSPF" or "BF" or "JQ")) return "blocked:play";
            if (!seen.Add(line.Play)) return "blocked:duplicate-content";
            if (line.Option.Length == 0) return "no-qualified-input";
            if (line.Play == "NSPF" && !line.HasHandicap) return "blocked:handicap-missing";
            if (line.Play != "NSPF" && line.HasHandicap) return "blocked:handicap-not-official";
        }
        if (seen.Count == 0) return "no-qualified-input";
        return "ready";
    }

    public static readonly string[] PlayOrder = { "SPF", "NSPF", "BF", "JQ" };

    /// <summary>
    /// 每个玩法只留一张。净期望 modelEv = p × 十进制赔率 − 1，只在大于 0 的选项里取概率最高的。
    /// 并列用严格大于，先出现的留下。一个正期望都没有，这个玩法不出票。
    /// </summary>
    public static IReadOnlyList<Line> Select(IReadOnlyList<Quote> quotes)
    {
        var chosen = new List<Line>();
        foreach (var play in PlayOrder)
        {
            string best = "";
            double bestP = -1;
            Quote bestQuote = default;
            var any = false;
            foreach (var quote in quotes)
            {
                if (!string.Equals(quote.Play, play, StringComparison.Ordinal)) continue;
                if (play == "JQ" && !MilkPickEngine.IsGoalCandidate(quote.Option)) continue;
                if (quote.Option.Length == 0 || ModelEv(quote.Probability, quote.Odds) <= 0m) continue;
                if (quote.Probability > bestP)
                {
                    best = quote.Option;
                    bestP = quote.Probability;
                    bestQuote = quote;
                    any = true;
                }
            }
            if (!any) continue;
            var official = play == "NSPF" && bestQuote.HasHandicap;
            chosen.Add(new Line(play, best, bestQuote.Odds, bestP, official, bestQuote.Handicap, bestQuote.HandicapSource));
        }
        return chosen;
    }

    public static Input Public(DateTime salesDate)
    {
        var clock = Frozen(salesDate);
        return new Input(
            salesDate, clock.DecisionAt, clock.Kickoff, clock.SettleAt, "public-chain",
            0, "", false, false, false, Array.Empty<Line>());
    }

    public static Input Acceptance(DateTime salesDate, IReadOnlyList<Quote> quotes, string runId, string modelVersion, string fault = "")
    {
        var clock = Frozen(salesDate);
        return new Input(
            salesDate, clock.DecisionAt, clock.Kickoff, clock.SettleAt, runId,
            JingcaiChainProbe.MatchId, JingcaiChainProbe.MatchNo,
            false, true, false, Array.Empty<Line>(), quotes, clock.DecisionAt, clock.DecisionAt,
            modelVersion, DecisionDelivery.ApprovedEvidence, fault);
    }

    public readonly record struct MarketMatch(long MatchId, string MatchNo, DateTime Kickoff, decimal? OfficialHandicap);

    /// <summary>
    /// 正式入口的输入。盘口来自已经算完的全档快照，让球 k 来自该场官方整数让球。
    /// 半全场不送进选择器。这里不写库。
    /// </summary>
    public static IReadOnlyList<Input> FromMarket(
        IReadOnlyList<MilkProbSnapshot> snapshots,
        IReadOnlyList<MarketMatch> matches,
        DateTime observedAt,
        string runId,
        string modelVersion,
        string evidenceId)
    {
        var byId = matches.ToDictionary(m => m.MatchId);
        var inputs = new List<Input>();
        foreach (var group in snapshots.GroupBy(s => s.MatchId).OrderBy(g => g.Key))
        {
            if (!byId.TryGetValue(group.Key, out var match)) continue;
            var quotes = new List<Quote>();
            foreach (var snap in group)
            {
                if (snap.PlayType is not ("SPF" or "NSPF" or "BF" or "JQ")) continue;
                if (snap.Odds is not decimal odds || odds <= 1m || string.IsNullOrWhiteSpace(snap.OptionCode)) continue;
                var percent = snap.ModelPctPure ?? snap.BlendedPct;
                if (percent is not decimal p) continue;
                var official = snap.PlayType == "NSPF"
                    && match.OfficialHandicap is decimal k
                    && decimal.Truncate(k) == k;
                quotes.Add(new Quote(
                    snap.PlayType, snap.OptionCode, odds, (double)(p / 100m),
                    official, official ? match.OfficialHandicap!.Value : 0m,
                    official ? "captured-at" : ""));
            }
            if (quotes.Count == 0) continue;
            var sales = group.Select(s => s.SnapshotDate.Date).First();
            var kickoff = match.Kickoff;
            inputs.Add(new Input(
                sales, observedAt, kickoff, kickoff.AddHours(3), runId,
                match.MatchId, match.MatchNo,
                false, false, false, Array.Empty<Line>(), quotes,
                observedAt, observedAt,
                string.IsNullOrWhiteSpace(modelVersion) ? group.Select(s => s.ModelVersion).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "" : modelVersion,
                evidenceId));
        }
        return inputs;
    }

    public static async Task<string> RunPrepared(IReadOnlyList<Input> inputs, IJingcaiBoard board, CancellationToken ct = default)
    {
        if (inputs.Count == 0) return "blocked:market-missing";
        var statuses = new List<string>();
        foreach (var input in inputs)
        {
            var outcome = await Execute(input, board, ct);
            if (!statuses.Contains(outcome.Status)) statuses.Add(outcome.Status);
        }
        return string.Join(";", statuses);
    }

    public static async Task<JingcaiCommitOutcome> Execute(Input input, IJingcaiBoard board, CancellationToken ct = default)
    {
        if (input.CollectCalled) return new JingcaiCommitOutcome { Status = "blocked:collect-called" };
        if (input.CandidateEnabled) return new JingcaiCommitOutcome { Status = "blocked:candidate-enabled" };
        var refusal = MarketRefusal(input);
        if (refusal != null) return new JingcaiCommitOutcome { Status = refusal };
        if (!input.IsolateWhitelist)
            return ClosedDecision(input);
        var closed = ClosedStatus(input);
        if (closed != null) return new JingcaiCommitOutcome { Status = closed };
        var lines = input.Quotes is { Count: > 0 } ? Select(input.Quotes) : input.Lines;
        var gated = input with { Lines = lines };
        var status = Gate(gated);
        if (status == "empty-board") status = "empty-board-success";
        if (status != "ready" && status != "empty-board-success")
            return new JingcaiCommitOutcome { Status = status };
        var model = gated.ModelVersion.Length == 0 ? "unset" : gated.ModelVersion;
        var evidence = gated.EvidenceId.Length == 0 ? DecisionDelivery.ApprovedEvidence : gated.EvidenceId;
        Prepared prepared = status == "ready"
            ? Prepare(gated, model, evidence)
            : new Prepared(status, null, Array.Empty<MilkPick>());
        var rows = new List<JingcaiSavedRow>();
        foreach (var line in gated.Lines)
            rows.Add(Row(line, gated, model, evidence));
        if (status == "empty-board-success")
            rows.Clear();
        return await board.CommitAsync(new JingcaiCommit
        {
            SalesDate = gated.SalesDate,
            DecisionAt = gated.DecisionAt,
            Kickoff = gated.Kickoff,
            SettleAt = gated.SettleAt,
            RunId = gated.RunId,
            ModelVersion = model,
            EvidenceId = evidence,
            MatchId = gated.MatchId,
            MatchNo = gated.MatchNo,
            Recommendation = prepared.Recommendation,
            Milk = prepared.Milk,
            Rows = rows,
            Publish = true,
            Fault = gated.Fault,
            DesiredStatus = status == "empty-board-success" ? "empty-board-success" : "published"
        }, ct);
    }

    public static async Task<string> RunAcceptance(DateTime sales, string? caseName, IJingcaiBoard board, string modelVersion, CancellationToken ct = default)
    {
        var name = caseName ?? "";
        var quotes = JingcaiChainProbe.Quotes();
        var runId = "isolate-chain-" + sales.ToString("yyyyMMdd");
        if (name == "public")
            return (await Execute(Public(sales), board, ct)).Status;
        if (name == "missing-market")
            return (await Execute(Acceptance(sales, quotes.Where(q => q.Play != "BF").ToArray(), runId, modelVersion), board, ct)).Status;
        if (name == "missing-k")
            return (await Execute(Acceptance(sales, quotes.Select(q => q.Play == "NSPF" ? q with { HasHandicap = false } : q).ToArray(), runId, modelVersion), board, ct)).Status;
        if (name == "future")
        {
            var clock = Frozen(sales);
            var input = Acceptance(sales, quotes, runId, modelVersion) with { OddsAt = clock.Kickoff.AddMinutes(1) };
            return (await Execute(input, board, ct)).Status;
        }
        if (name == "kicked-off")
        {
            var clock = Frozen(sales);
            var input = Acceptance(sales, quotes, runId, modelVersion) with { ObservedAt = clock.Kickoff };
            return (await Execute(input, board, ct)).Status;
        }
        if (name == "empty")
        {
            var dead = quotes.Select(q => q with { Probability = 0.01, Odds = 1.50m }).ToArray();
            var outcome = await Execute(Acceptance(sales, dead, runId + "-empty", modelVersion), board, ct);
            return "status=" + outcome.Status + "\nrows=" + outcome.View.Rows.Count.ToString(CultureInfo.InvariantCulture)
                + "\npublished=" + (outcome.View.Published ? "yes" : "no");
        }
        if (name == "duplicate")
        {
            var input = Acceptance(sales, quotes, runId + "-dup", modelVersion);
            var first = await Execute(input, board, ct);
            var second = await Execute(input, board, ct);
            return "first=" + first.Status + "\nsecond=" + second.Status + "\nrows=" + second.View.Rows.Count.ToString(CultureInfo.InvariantCulture);
        }
        if (name == "conflict")
        {
            var input = Acceptance(sales, quotes, runId + "-conflict", modelVersion);
            var first = await Execute(input, board, ct);
            var selected = first.View.Rows.First(r => r.Play == "SPF").Option;
            var changed = quotes.Select(q => q.Play == "SPF"
                ? q with { Probability = q.Option == selected ? 0.01 : 0.80, Odds = q.Option == selected ? 1.20m : 8m }
                : q).ToArray();
            var second = await Execute(Acceptance(sales, changed, runId + "-conflict", modelVersion), board, ct);
            var kept = await board.ReadAsync(sales, runId + "-conflict", ct);
            return "first=" + first.Status + "\nsecond=" + second.Status + "\nkept=" + (kept.Rows.FirstOrDefault(r => r.Play == "SPF")?.Option ?? "");
        }
        if (name == "interrupt")
        {
            var input = Acceptance(sales, quotes, runId + "-interrupt", modelVersion, "before-publish");
            JingcaiCommitOutcome first;
            try { first = await Execute(input, board, ct); }
            catch (JingcaiSaveInterruptException) { first = new JingcaiCommitOutcome { Status = "blocked:save-interrupted" }; }
            var hidden = await board.ReadAsync(sales, runId + "-interrupt", ct);
            var second = await Execute(Acceptance(sales, quotes, runId + "-interrupt", modelVersion), board, ct);
            return "first=" + first.Status + "\nhiddenPublished=" + (hidden.Published ? "yes" : "no")
                + "\nsecond=" + second.Status + "\nrows=" + second.View.Rows.Count.ToString(CultureInfo.InvariantCulture);
        }
        if (name == "cross-day")
        {
            var day1 = await Execute(Acceptance(sales, quotes, runId + "-d1", modelVersion), board, ct);
            var day2 = await Execute(Acceptance(sales.AddDays(1), quotes, runId + "-d2", modelVersion), board, ct);
            var again = await board.ReadAsync(sales, runId + "-d1", ct);
            return "day1=" + day1.View.Rows.Count.ToString(CultureInfo.InvariantCulture)
                + "\nday2=" + day2.View.Rows.Count.ToString(CultureInfo.InvariantCulture)
                + "\nstill=" + again.Rows.Count.ToString(CultureInfo.InvariantCulture);
        }
        if (name == "settle")
        {
            var saved = await Execute(Acceptance(sales, quotes, runId + "-settle", modelVersion), board, ct);
            var reread = await board.ReadAsync(sales, runId + "-settle", ct);
            var lines = new List<string> { "saved=" + saved.Status, "kSource=divergence-note" };
            foreach (var play in PlayOrder)
            {
                var row = reread.Rows.First(r => r.Play == play);
                var k = play == "NSPF" ? row.Handicap : null;
                var expected = JingcaiOfficialChain.Score(play, row.Option, 1, 0, k);
                var settle = new JingcaiSettle
                {
                    SalesDate = sales,
                    RunId = runId + "-settle",
                    Play = play,
                    Home = 1,
                    Away = 0,
                    State = "final"
                };
                var actual = await board.SettleAsync(settle, ct);
                var repeat = await board.SettleAsync(settle, ct);
                lines.Add("face" + play + "=" + row.Option
                    + "|" + (k?.ToString("0.###", CultureInfo.InvariantCulture) ?? "absent")
                    + "|" + actual
                    + "|" + expected
                    + "|" + repeat);
            }
            var nspf = reread.Rows.First(r => r.Play == "NSPF");
            lines.Add("readK=" + (nspf.Handicap?.ToString("0.###", CultureInfo.InvariantCulture) ?? "absent"));
            lines.Add("nspfDrawMinus=" + JingcaiOfficialChain.Score("NSPF", "1", 1, 0, -1m));
            lines.Add("nspfWinMinus=" + JingcaiOfficialChain.Score("NSPF", "3", 1, 0, -1m));
            lines.Add("nspfLoseMinus=" + JingcaiOfficialChain.Score("NSPF", "0", 1, 0, -1m));
            lines.Add("nspfWinPlus=" + JingcaiOfficialChain.Score("NSPF", "3", 1, 0, 1m));
            lines.Add("nspfDrawPlus=" + JingcaiOfficialChain.Score("NSPF", "1", 1, 0, 1m));
            lines.Add("nspfLosePlus=" + JingcaiOfficialChain.Score("NSPF", "0", 0, 2, 1m));
            return string.Join('\n', lines);
        }
        var savedOutcome = await Execute(Acceptance(sales, quotes, runId, modelVersion), board, ct);
        return Protocol(savedOutcome, sales);
    }

    public static string Protocol(JingcaiCommitOutcome outcome, DateTime sales)
    {
        string Cell(string play) => outcome.View.Rows.FirstOrDefault(r => r.Play == play)?.Option ?? "";
        var spf = outcome.View.Rows.FirstOrDefault(r => r.Play == "SPF");
        var nspf = outcome.View.Rows.FirstOrDefault(r => r.Play == "NSPF");
        var clock = Frozen(sales);
        return string.Join('\n', new[]
        {
            "matchId=" + JingcaiChainProbe.MatchId.ToString(CultureInfo.InvariantCulture),
            "runId=" + outcome.View.RunId,
            "spf=" + Cell("SPF"),
            "nspf=" + Cell("NSPF"),
            "handicap=" + (nspf?.Handicap ?? JingcaiChainProbe.Handicap).ToString(CultureInfo.InvariantCulture),
            "bf=" + Cell("BF"),
            "jq=" + Cell("JQ"),
            "bq=blocked-no-joint",
            "bd=not-this-chain",
            "candidate=off",
            "collect=not-called",
            "fund=not-read",
            "decisionAt=" + clock.DecisionAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            "kickoff=" + clock.Kickoff.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            "settleAt=" + clock.SettleAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            "clock=frozen-before-kickoff",
            "modelProbabilityUnit=0-1",
            "milkProbabilityUnit=percent",
            "spfOdds=" + (spf?.Odds ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "spfP=" + (spf?.Probability ?? 0).ToString("0.000000", CultureInfo.InvariantCulture),
            "spfEv=" + (spf?.ModelEv ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "nspfOdds=" + (nspf?.Odds ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "nspfP=" + (nspf?.Probability ?? 0).ToString("0.000000", CultureInfo.InvariantCulture),
            "nspfEv=" + (nspf?.ModelEv ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "bfOdds=" + (outcome.View.Rows.FirstOrDefault(r => r.Play == "BF")?.Odds ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "bfP=" + (outcome.View.Rows.FirstOrDefault(r => r.Play == "BF")?.Probability ?? 0).ToString("0.000000", CultureInfo.InvariantCulture),
            "bfEv=" + (outcome.View.Rows.FirstOrDefault(r => r.Play == "BF")?.ModelEv ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "jqOdds=" + (outcome.View.Rows.FirstOrDefault(r => r.Play == "JQ")?.Odds ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "jqP=" + (outcome.View.Rows.FirstOrDefault(r => r.Play == "JQ")?.Probability ?? 0).ToString("0.000000", CultureInfo.InvariantCulture),
            "jqEv=" + (outcome.View.Rows.FirstOrDefault(r => r.Play == "JQ")?.ModelEv ?? 0m).ToString("0.000", CultureInfo.InvariantCulture),
            "saved=" + outcome.View.Rows.Count(r => r.Play is "BF" or "JQ").ToString(CultureInfo.InvariantCulture),
            "status=" + outcome.Status,
            "modelEv=" + JingcaiOfficialSave.ModelEvName,
            "evidence=" + DecisionDelivery.ApprovedEvidence,
            "published=" + (outcome.View.Published ? "yes" : "no")
        });
    }

    static string? MarketRefusal(Input input)
    {
        var quotes = input.Quotes ?? Array.Empty<Quote>();
        if (quotes.Count == 0) return null;
        var observed = input.ObservedAt == default ? input.DecisionAt : input.ObservedAt;
        if (observed >= input.Kickoff) return "blocked:already-kicked-off";
        var oddsAt = input.OddsAt == default ? input.DecisionAt : input.OddsAt;
        if (oddsAt > input.Kickoff) return "blocked:future-input";
        if (quotes.Any(q => q.Play == "BQ")) return "blocked:half-full-joint-missing";
        foreach (var play in PlayOrder)
            if (!quotes.Any(q => q.Play == play)) return "blocked:market-missing";
        if (!quotes.Any(q => q.Play == "NSPF" && q.HasHandicap)) return "blocked:handicap-missing";
        return null;
    }

    static JingcaiCommitOutcome ClosedDecision(Input input)
    {
        var lines = input.Quotes is { Count: > 0 } ? Select(input.Quotes) : input.Lines;
        var model = input.ModelVersion.Length == 0 ? "unset" : input.ModelVersion;
        var evidence = input.EvidenceId.Length == 0 ? DecisionDelivery.ApprovedEvidence : input.EvidenceId;
        return new JingcaiCommitOutcome
        {
            Status = "blocked:public-save-closed",
            View = new JingcaiBoardView
            {
                Published = false,
                RunId = input.RunId,
                SalesDate = input.SalesDate.Date,
                Rows = lines.Select(line => Row(line, input, model, evidence)).ToList()
            }
        };
    }

    public static string Note(Line line, string evidence)
    {
        var source = line.Play == "NSPF" && line.HasHandicap ? line.HandicapSource : "absent";
        var k = line.Play == "NSPF" && line.HasHandicap
            ? line.Handicap.ToString("0.###", CultureInfo.InvariantCulture)
            : "absent";
        return "k=" + k + ";k-source=" + source + ";evidence=" + evidence;
    }

    public static bool SameContent(JingcaiSavedRow left, JingcaiSavedRow right)
        => OfficialTicketFace.SameStored(left, right);

    static string? ClosedStatus(Input input)
    {
        if (input.CollectCalled) return "blocked:collect-called";
        if (input.CandidateEnabled) return "blocked:candidate-enabled";
        if (!input.IsolateWhitelist) return "blocked:public-save-closed";
        var observed = input.ObservedAt == default ? input.DecisionAt : input.ObservedAt;
        if (observed >= input.Kickoff) return "blocked:already-kicked-off";
        var oddsAt = input.OddsAt == default ? input.DecisionAt : input.OddsAt;
        if (oddsAt > input.Kickoff) return "blocked:future-input";
        var quotes = input.Quotes ?? Array.Empty<Quote>();
        if (quotes.Any(q => q.Play == "BQ")) return "blocked:half-full-joint-missing";
        if (quotes.Count == 0) return "blocked:market-missing";
        foreach (var play in PlayOrder)
            if (!quotes.Any(q => q.Play == play)) return "blocked:market-missing";
        if (quotes.Any(q => q.Play == "NSPF") && !quotes.Any(q => q.Play == "NSPF" && q.HasHandicap))
            return "blocked:handicap-missing";
        return null;
    }

    static JingcaiSavedRow Row(Line line, Input input, string model, string evidence) => new()
    {
        Play = line.Play,
        Option = line.Option,
        Probability = line.Probability,
        Odds = line.Odds,
        Ev = ModelEv(line.Probability, line.Odds),
        ModelEv = ModelEv(line.Probability, line.Odds),
        Handicap = line.Play == "NSPF" ? line.Handicap : null,
        HandicapSource = line.Play == "NSPF" ? (line.HandicapSource.Length == 0 ? "captured-at" : line.HandicapSource) : "absent",
        MatchId = input.MatchId,
        RunId = input.RunId,
        SalesDate = input.SalesDate.Date,
        DecisionAt = input.DecisionAt,
        Kickoff = input.Kickoff,
        ModelVersion = model,
        EvidenceId = evidence
    };
}
