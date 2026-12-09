using System.Globalization;
using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;

// 日期和通过线与「冻结评估协议」一致。这里不再读取成绩来改窗口。
var attempts = new List<string> { "matchId\twindow\treason" };
var timing = new List<string> { "matchId\tdecisionAt\ttrainingCutoff\tkickoff" };
var matchesPath = args.Length > 0 ? args[0] : "";
var outDir = args.Length > 1 ? args[1] : "";
if (!File.Exists(matchesPath) || string.IsNullOrWhiteSpace(outDir))
{
    Console.Error.WriteLine("usage: WalkForward <matches.tsv> <out-dir>");
    return 2;
}
Directory.CreateDirectory(outDir);

var rows = Load(matchesPath);
var predicted = new List<Pred>();
for (var month = new DateTime(2025, 1, 1); month <= new DateTime(2026, 11, 1); month = month.AddMonths(1))
{
    var next = month.AddMonths(1);
    var lookback = month.AddMonths(-18);
    var samples = rows.Where(r => r.Time >= lookback && r.Time.AddMinutes(150) <= month)
        .Select(r => new ScoreSample
        {
            MatchId = r.Id,
            LeagueName = r.League,
            HomeTeam = r.Home,
            AwayTeam = r.Away,
            HomeScore = r.HomeGoals,
            AwayScore = r.AwayGoals,
            MatchTime = r.Time
        }).ToList();
    var model = ScorelineModel.Fit(samples, asOf: month);
    var edgeCutoff = month.AddMinutes(-151);
    var edgeSamples = rows.Where(r => r.Time >= edgeCutoff.AddMonths(-18) && r.Time.AddMinutes(150) < edgeCutoff)
        .Select(r => new ScoreSample
        {
            MatchId = r.Id, LeagueName = r.League, HomeTeam = r.Home, AwayTeam = r.Away,
            HomeScore = r.HomeGoals, AwayScore = r.AwayGoals, MatchTime = r.Time
        }).ToList();
    var edgeModel = ScorelineModel.Fit(edgeSamples, asOf: edgeCutoff);
    var sameCutoff = month.AddTicks(-1);
    var sameSamples = rows.Where(r => r.Time >= sameCutoff.AddMonths(-18) && r.Time.AddMinutes(150) < sameCutoff)
        .Select(r => new ScoreSample
        {
            MatchId = r.Id, LeagueName = r.League, HomeTeam = r.Home, AwayTeam = r.Away,
            HomeScore = r.HomeGoals, AwayScore = r.AwayGoals, MatchTime = r.Time
        }).ToList();
    var sameModel = ScorelineModel.Fit(sameSamples, asOf: sameCutoff);
    var covered = 0;
    var targets = 0;
    foreach (var match in rows)
    {
        if (match.Time < month || match.Time >= next || match.Time >= new DateTime(2026, 11, 19))
            continue;
        targets++;
        var window = match.Time < new DateTime(2025, 10, 1) ? "inner"
            : match.Time < new DateTime(2026, 1, 1) ? "select" : "outer";
        var decisionAt = match.Time.AddMinutes(-150);
        ScorelineModel trained;
        DateTime trainingCutoff;
        if (decisionAt < month) { trained = edgeModel; trainingCutoff = edgeCutoff; }
        else if (decisionAt == month) { trained = sameModel; trainingCutoff = sameCutoff; }
        else { trained = model; trainingCutoff = month; }
        if (trainingCutoff >= decisionAt)
        {
            attempts.Add(match.Id + "\t" + window + "\tcutoff-not-before-decision");
            continue;
        }
        timing.Add(match.Id + "\t" + decisionAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            + "\t" + trainingCutoff.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            + "\t" + match.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        if (!trained.Ready)
        {
            attempts.Add(match.Id + "\t" + window + "\tmodel-not-ready");
            continue;
        }
        var goals = trained.ExpectedGoals(match.League, match.Home, match.Away, null);
        if (goals is null)
        {
            attempts.Add(match.Id + "\t" + window + "\tno-strength");
            continue;
        }
        var dist = FullSupportDixonColes.Create(goals.Value.Home, goals.Value.Away, trained.Rho);
        if (!dist.Ok)
        {
            attempts.Add(match.Id + "\t" + window + "\t" + dist.Status);
            continue;
        }
        var fullLoss = new double[CandidateProtocol.TemperatureGrid.Length];
        var scoreLoss = new double[CandidateProtocol.TemperatureGrid.Length];
        var goalLoss = new double[CandidateProtocol.TemperatureGrid.Length];
        var homeProb = new double[CandidateProtocol.TemperatureGrid.Length];
        var ok = true;
        for (var i = 0; i < CandidateProtocol.TemperatureGrid.Length; i++)
        {
            var scaled = TemperatureCalibrator.Apply(dist, CandidateProtocol.TemperatureGrid[i]);
            if (!scaled.Ok)
            {
                attempts.Add(match.Id + "\t" + window + "\t" + scaled.Status);
                ok = false;
                break;
            }
            if (!Losses(scaled, CandidateProtocol.TemperatureGrid[i], match.HomeGoals, match.AwayGoals, out var full, out var score, out var goal, out var home))
            {
                attempts.Add(match.Id + "\t" + window + "\tscore-rule-failed");
                ok = false;
                break;
            }
            fullLoss[i] = full;
            scoreLoss[i] = score;
            goalLoss[i] = goal;
            homeProb[i] = home;
        }
        if (!ok) continue;
        attempts.Add(match.Id + "\t" + window + "\tscored");
        predicted.Add(new Pred(match.Id, match.League, match.Time,
            goals.Value.Home, goals.Value.Away, match.HomeGoals, match.AwayGoals,
            fullLoss, scoreLoss, goalLoss, homeProb));
        covered++;
    }
    Console.WriteLine(month.ToString("yyyy-MM", CultureInfo.InvariantCulture)
        + " samples=" + samples.Count + " targets=" + targets + " covered=" + covered);
}

var inner = predicted.Where(p => p.Time < new DateTime(2025, 10, 1)).ToList();
var select = predicted.Where(p => p.Time >= new DateTime(2025, 10, 1) && p.Time < new DateTime(2026, 1, 1)).ToList();
var calibration = predicted.Where(p => p.Time < new DateTime(2026, 1, 1)).ToList();
var test = predicted.Where(p => p.Time >= new DateTime(2026, 1, 1)).ToList();
var alpha = ChooseAlpha(inner, select);
var temperature = FitTemperature(calibration, alpha.Alpha);
var identityIndex = Array.IndexOf(CandidateProtocol.TemperatureGrid, 1d);
var market = ReadMarket(args.Length > 2 ? args[2] : "");
var tIndex = temperature.Ok ? TemperatureIndex(temperature.Temperature) : -1;
var identity = MeanOf(test, p => p.Full[identityIndex]);
var calibrated = tIndex < 0 ? double.NaN : MeanOf(test, p => p.Full[tIndex]);
var gain = identity - calibrated;
var band = tIndex < 0 ? (Low: double.NaN, High: double.NaN) : Bootstrap(test, tIndex, identityIndex);
var loglossLeg = test.Count < CandidateProtocol.MinTestMatches ? "insufficient-matches"
    : !temperature.Ok ? "calibration-failed"
    : gain >= CandidateProtocol.LogLossMargin && band.Low > 0 ? "retrospective-bar-met" : "retrospective-bar-not-met";
var marketLeg = market.Status != "counted" ? market.Status
    : market.CompleteBf >= CandidateProtocol.MinTestMatches ? "counted" : "blocked-below-" + CandidateProtocol.MinTestMatches.ToString(CultureInfo.InvariantCulture);
var overall = "blocked";

var lines = new List<string>
{
    "kind=retrospective",
    "overall=" + overall,
    "fullGridLogLossLeg=" + loglossLeg,
    "spaceFull=enumerated-score-grid",
    "spaceScore=31-jingcai-score-options",
    "spaceGoals=8-total-goal-bins",
    "inner=" + inner.Count,
    "select=" + select.Count,
    "calibration=" + calibration.Count,
    "test=" + test.Count,
    "testLeagues=" + test.Select(p => p.League).Distinct().Count(),
    "population=finished-matches-in-export-not-jingcai-target",
    "alpha=" + alpha.Alpha.ToString(CultureInfo.InvariantCulture),
    "alphaStatus=" + alpha.Status,
    "alphaLosses=" + alpha.Detail,
    "innerTemperatureLosses=" + string.Join(",", CandidateProtocol.TemperatureGrid.Select((t, i) =>
        t.ToString(CultureInfo.InvariantCulture) + "=" + MeanOf(inner, p => p.Full[i]).ToString("0.000000", CultureInfo.InvariantCulture))),
    "temperature=" + (temperature.Ok ? temperature.Temperature.ToString(CultureInfo.InvariantCulture) : "none"),
    "temperatureSelectedOn=2025-inner-and-2025-select",
    "fullLogLossIdentity=" + Fmt(identity),
    "fullLogLossCalibrated=" + Fmt(calibrated),
    "fullLogLossGain=" + Fmt(gain),
    "score31LogLossIdentity=" + Fmt(MeanOf(test, p => p.Score[identityIndex])),
    "score31LogLossCalibrated=" + Fmt(tIndex < 0 ? double.NaN : MeanOf(test, p => p.Score[tIndex])),
    "goals8LogLossIdentity=" + Fmt(MeanOf(test, p => p.Goal[identityIndex])),
    "goals8LogLossCalibrated=" + Fmt(tIndex < 0 ? double.NaN : MeanOf(test, p => p.Goal[tIndex])),
    "bootstrapMatchesResampledByWeek=400",
    "bootstrapSeed=20261119",
    "bootstrapLow2.5=" + Fmt(band.Low),
    "bootstrapHigh97.5=" + Fmt(band.High),
    "bootstrapAssumption=weeks-exchangeable-no-longer-regime-model",
    "requiredGain=0.002",
    "marketStatus=" + marketLeg,
    "marketCompleteBf=" + market.Text,
    "marketRule=one-CapturedAt-at-or-before-MatchTime-minus-150",
    "calibration=" + Calibration(test, temperature.Ok ? temperature.Temperature : 1d)
};
File.WriteAllText(Path.Combine(outDir, "walkforward-summary.txt"), string.Join(Environment.NewLine, lines));
File.WriteAllLines(Path.Combine(outDir, "attempts.tsv"), attempts);
File.WriteAllLines(Path.Combine(outDir, "timing.tsv"), timing);
WriteMatches(Path.Combine(outDir, "outer-per-match.tsv"), test, identityIndex, tIndex);
Console.WriteLine(string.Join(Environment.NewLine, lines));
return 3;

static (string Status, double Alpha, string Detail) ChooseAlpha(List<Pred> inner, List<Pred> select)
{
    if (inner.Count < CandidateProtocol.MinCalibrationMatches || select.Count < CandidateProtocol.MinTestMatches)
        return ("insufficient-matches", double.NaN, "");
    double best = double.PositiveInfinity;
    var chosen = double.NaN;
    var detail = new List<string>();
    foreach (var alpha in new[] { 0.001, 0.01, 0.1 })
    {
        var fit = FitTemperature(inner, alpha);
        if (!fit.Ok)
        {
            detail.Add(alpha.ToString(CultureInfo.InvariantCulture) + ":fit-failed");
            continue;
        }
        var loss = select.Average(p => p.Full[TemperatureIndex(fit.Temperature)]);
        detail.Add(alpha.ToString(CultureInfo.InvariantCulture) + "@T"
            + fit.Temperature.ToString(CultureInfo.InvariantCulture) + "="
            + loss.ToString("0.000000", CultureInfo.InvariantCulture));
        if (loss < best)
        {
            best = loss;
            chosen = alpha;
        }
    }
    return double.IsFinite(chosen) ? ("ok", chosen, string.Join(",", detail)) : ("fit-failed", double.NaN, string.Join(",", detail));
}

static TemperatureFit FitTemperature(List<Pred> rows, double alpha)
{
    if (rows.Count < CandidateProtocol.MinCalibrationMatches || !double.IsFinite(alpha))
        return TemperatureFit.Fail("insufficient-matches");
    var bestT = 1d;
    var best = Mean(rows, 1d) + Penalty(1d, alpha);
    foreach (var t in CandidateProtocol.TemperatureGrid)
    {
        var value = Mean(rows, t) + Penalty(t, alpha);
        if (value < best)
        {
            best = value;
            bestT = t;
        }
    }
    return TemperatureFit.Computed(bestT, alpha, best, rows.Count);
}

static double Mean(List<Pred> rows, double temperature) => rows.Average(p => p.Full[TemperatureIndex(temperature)]);

static double Penalty(double temperature, double alpha)
{
    var logT = Math.Log(temperature);
    return alpha * logT * logT;
}

static int TemperatureIndex(double temperature)
{
    for (var i = 0; i < CandidateProtocol.TemperatureGrid.Length; i++)
        if (Math.Abs(CandidateProtocol.TemperatureGrid[i] - temperature) < 1e-9) return i;
    throw new InvalidOperationException("temperature outside the frozen grid");
}

static (double Low, double High) Bootstrap(List<Pred> test, int calibratedIndex, int identityIndex)
{
    if (calibratedIndex < 0 || test.Count < CandidateProtocol.MinTestMatches) return (double.NaN, double.NaN);
    var weeks = test.GroupBy(p => ISOWeek.GetYear(p.Time) * 100 + ISOWeek.GetWeekOfYear(p.Time)).Select(g => g.ToList()).ToList();
    if (weeks.Count < 8) return (double.NaN, double.NaN);
    var gains = new double[400];
    var rng = new Random(20261119);
    for (var i = 0; i < gains.Length; i++)
    {
        double sum = 0;
        var n = 0;
        for (var w = 0; w < weeks.Count; w++)
        {
            foreach (var row in weeks[rng.Next(weeks.Count)])
            {
                sum += row.Full[identityIndex] - row.Full[calibratedIndex];
                n++;
            }
        }
        gains[i] = sum / n;
    }
    Array.Sort(gains);
    return (gains[9], gains[389]);
}

static bool Losses(SupportDistribution scaled, double temperature, int home, int away, out double full, out double score, out double goal, out double homeProb)
{
    full = score = goal = homeProb = double.NaN;
    if (!scaled.Ok || home < 0 || away < 0) return false;
    var scoreMass = new double[31];
    var goalMass = new double[8];
    var trueScoreIndex = ScoreIndex(home, away);
    var trueGoal = home + away >= 7 ? 7 : home + away;
    double homeMass = 0;
    var limitH = scaled.Stride;
    var limitA = scaled.Stride;
    for (var h = 0; h < limitH; h++)
    for (var a = 0; a < limitA; a++)
    {
        var p = scaled.Prob(h, a);
        if (h > a) homeMass += p;
        var g = h + a;
        goalMass[g >= 7 ? 7 : g] += p;
        scoreMass[ScoreIndex(h, a)] += p;
    }
    var lp = TemperatureCalibrator.LogProbability(scaled, temperature, home, away);
    if (!double.IsFinite(lp)) return false;
    full = -lp;
    score = scoreMass[trueScoreIndex] > 0 ? -Math.Log(scoreMass[trueScoreIndex]) : full;
    goal = goalMass[trueGoal] > 0 ? -Math.Log(goalMass[trueGoal]) : full;
    homeProb = homeMass;
    return true;
}

static int ScoreIndex(int home, int away)
{
    if (home > away)
    {
        return (home, away) switch
        {
            (1, 0) => 0, (2, 0) => 1, (2, 1) => 2, (3, 0) => 3, (3, 1) => 4, (3, 2) => 5,
            (4, 0) => 6, (4, 1) => 7, (4, 2) => 8, (5, 0) => 9, (5, 1) => 10, (5, 2) => 11,
            _ => 12
        };
    }
    if (home == away)
    {
        return home switch { 0 => 13, 1 => 14, 2 => 15, 3 => 16, _ => 17 };
    }
    return (home, away) switch
    {
        (0, 1) => 18, (0, 2) => 19, (1, 2) => 20, (0, 3) => 21, (1, 3) => 22, (2, 3) => 23,
        (0, 4) => 24, (1, 4) => 25, (2, 4) => 26, (0, 5) => 27, (1, 5) => 28, (2, 5) => 29,
        _ => 30
    };
}

static double MeanOf(List<Pred> rows, Func<Pred, double> pick)
    => rows.Count == 0 ? double.NaN : rows.Average(pick);

static string Fmt(double value) => double.IsFinite(value) ? value.ToString("0.000000", CultureInfo.InvariantCulture) : "nan";

static (string Status, int CompleteBf, string Text) ReadMarket(string path)
{
    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        return ("not-supplied", 0, "not-supplied");
    var text = File.ReadAllText(path);
    var at = text.IndexOf("completeBF=", StringComparison.Ordinal);
    if (at < 0 || !int.TryParse(NextToken(text, at + "completeBF=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        return ("unreadable", 0, "unreadable");
    return ("counted", n, n.ToString(CultureInfo.InvariantCulture));
}

static string NextToken(string text, int start)
{
    var end = start;
    while (end < text.Length && char.IsDigit(text[end])) end++;
    return text[start..end];
}

static string Calibration(List<Pred> rows, double temperature)
{
    if (rows.Count < CandidateProtocol.MinTestMatches) return "insufficient-matches";
    var events = new (string Name, int[] Count, int[] Hit)[11];
    for (var i = 0; i < events.Length; i++)
        events[i] = ("", new int[10], new int[10]);
    var names = new[] { "home", "draw", "away", "g0", "g1", "g2", "g3", "g4", "g5", "g6", "g7plus" };
    for (var i = 0; i < names.Length; i++) events[i].Name = names[i];
    foreach (var row in rows)
    {
        var dist = FullSupportDixonColes.Create(row.LambdaHome, row.LambdaAway, 0.010);
        var scaled = TemperatureCalibrator.Apply(dist, temperature);
        if (!scaled.Ok) continue;
        double home = 0, draw = 0, away = 0;
        var goals = new double[8];
        for (var h = 0; h < scaled.Stride; h++)
        for (var a = 0; a < scaled.Stride; a++)
        {
            var p = scaled.Prob(h, a);
            if (h > a) home += p;
            else if (h == a) draw += p;
            else away += p;
            var g = h + a;
            goals[g >= 7 ? 7 : g] += p;
        }
        var happened = new[]
        {
            row.HomeGoals > row.AwayGoals, row.HomeGoals == row.AwayGoals, row.HomeGoals < row.AwayGoals,
            row.HomeGoals + row.AwayGoals == 0, row.HomeGoals + row.AwayGoals == 1,
            row.HomeGoals + row.AwayGoals == 2, row.HomeGoals + row.AwayGoals == 3,
            row.HomeGoals + row.AwayGoals == 4, row.HomeGoals + row.AwayGoals == 5,
            row.HomeGoals + row.AwayGoals == 6, row.HomeGoals + row.AwayGoals >= 7
        };
        var pred = new[] { home, draw, away, goals[0], goals[1], goals[2], goals[3], goals[4], goals[5], goals[6], goals[7] };
        for (var e = 0; e < pred.Length; e++)
        {
            var bin = Math.Min(9, (int)(Math.Clamp(pred[e], 0, 0.999999) * 10));
            events[e].Count[bin]++;
            if (happened[e]) events[e].Hit[bin]++;
        }
    }
    var parts = new string[events.Length];
    for (var e = 0; e < events.Length; e++)
    {
        var bins = new string[10];
        for (var i = 0; i < 10; i++)
            bins[i] = events[e].Count[i] == 0 ? i + ":0" : i + ":" + events[e].Hit[i] + "/" + events[e].Count[i];
        parts[e] = events[e].Name + "[" + string.Join(",", bins) + "]";
    }
    return string.Join(";", parts);
}

static void WriteMatches(string path, List<Pred> rows, int identity, int chosen)
{
    using var writer = new StreamWriter(path);
    writer.WriteLine("matchId\tleague\ttime\tfullIdentity\tfullChosen\tscore31Identity\tscore31Chosen\tgoals8Identity\tgoals8Chosen");
    foreach (var row in rows)
    {
        var chosenFull = chosen < 0 ? "nan" : Fmt(row.Full[chosen]);
        var chosenScore = chosen < 0 ? "nan" : Fmt(row.Score[chosen]);
        var chosenGoal = chosen < 0 ? "nan" : Fmt(row.Goal[chosen]);
        writer.WriteLine(row.Id.ToString(CultureInfo.InvariantCulture) + "\t" + row.League + "\t"
            + row.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\t"
            + Fmt(row.Full[identity]) + "\t" + chosenFull + "\t"
            + Fmt(row.Score[identity]) + "\t" + chosenScore + "\t"
            + Fmt(row.Goal[identity]) + "\t" + chosenGoal);
    }
}

static List<MatchRow> Load(string path)
{
    var list = new List<MatchRow>();
    foreach (var line in File.ReadLines(path))
    {
        if (line.Length == 0 || line.StartsWith("MatchId", StringComparison.Ordinal)) continue;
        var part = line.Split('\t');
        if (part.Length < 7) continue;
        if (!long.TryParse(part[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
        if (!DateTime.TryParse(part[4], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) continue;
        if (!int.TryParse(part[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var home)) continue;
        if (!int.TryParse(part[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var away)) continue;
        list.Add(new MatchRow(id, part[1], part[2], part[3], time, home, away));
    }
    list.Sort((a, b) => a.Time.CompareTo(b.Time));
    return list;
}

sealed record MatchRow(long Id, string League, string Home, string Away, DateTime Time, int HomeGoals, int AwayGoals);
sealed record Pred(long Id, string League, DateTime Time, double LambdaHome, double LambdaAway, int HomeGoals, int AwayGoals,
    double[] Full, double[] Score, double[] Goal, double[] HomeProb);
