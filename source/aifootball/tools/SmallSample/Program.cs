using System.Globalization;
using AiFootBall.Core.Models;
using AiFootBall.Core.Models.Candidate;

// 温度和出票规则已在「小样本协议-先于统计」里固定。这里不再选温度。
const double FrozenTemperature = 1.1;
var historyPath = args.Length > 0 ? args[0] : "";
var booksPath = args.Length > 1 ? args[1] : "";
var oddsPath = args.Length > 2 ? args[2] : "";
var outDir = args.Length > 3 ? args[3] : "";
var writeSnapshots = args.Length > 4 && args[4] == "--write-snapshots";
if (!File.Exists(historyPath) || !File.Exists(booksPath) || !File.Exists(oddsPath) || outDir.Length == 0)
{
    Console.Error.WriteLine("usage: SmallSample <history.tsv> <books.tsv> <odds.tsv> <out-dir>");
    return 2;
}
if (Path.GetFullPath(outDir).Contains("deploy-package", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("refused: output under deploy-package");
    return 4;
}
Directory.CreateDirectory(outDir);

var history = LoadHistory(historyPath);
string? bookError = null;
var books = LoadBooks(booksPath, error => bookError = error);
if (bookError != null)
{
    Console.Error.WriteLine(bookError);
    return 2;
}
var odds = LoadOdds(oddsPath);
var byMonth = new Dictionary<DateTime, ScorelineModel>();
var timing = new List<string> { "matchId\tplay\tkickoff\tdecisionAt\toddsCapturedAt\ttrainingCutoff\torder" };
var tickets = new List<Ticket>();
var scored = new List<string>();
var losses = new List<LossRow>();
var marketRows = new List<MarketRow>();
var calib = new List<Calib>();
Directory.CreateDirectory(outDir);
var manifestPath = Path.Combine(outDir, "decision-manifest.txt");
if (writeSnapshots)
{
    Console.WriteLine("mode=write-snapshots");
}
var approval = writeSnapshots ? null : CandidateArchive.ApproveManifest(manifestPath, new[]
{
    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(booksPath))!, "..")),
    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(historyPath))!, ".."))
});
if (approval != null)
{
    Console.Error.WriteLine(approval);
    return 2;
}
var manifestHash = writeSnapshots
    ? ""
    : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(manifestPath)));
var archivePaths = new List<string>();
var snapshotLines = new Dictionary<string, string>(StringComparer.Ordinal);
if (!writeSnapshots)
{
    var snapshotPath = Path.Combine(outDir, "fit-snapshots.tsv");
    if (!File.Exists(snapshotPath))
    {
        Console.Error.WriteLine("blocked:fit-snapshot-missing");
        return 2;
    }
    foreach (var line in File.ReadLines(snapshotPath))
    {
        if (line.Length == 0 || line.StartsWith("cutoff", StringComparison.Ordinal)) continue;
        var part = line.Split('\t');
        if (part.Length < 5)
        {
            Console.Error.WriteLine("blocked:fit-snapshot-bad");
            return 2;
        }
        var key = part[0] + "\t" + part[1];
        if (!snapshotLines.TryAdd(key, line))
        {
            Console.Error.WriteLine("blocked:fit-snapshot-duplicate\t" + key);
            return 2;
        }
    }
}
var writtenSnapshots = new Dictionary<string, string>(StringComparer.Ordinal);
var archiveNoMatch = 0;
var archiveNoStrength = 0;
var archiveOutside = 0;
foreach (var book in books.Where(b => b.Status == "eligible"))
{
    var decisionAt = book.Time.AddMinutes(-150);
    var cutoff = decisionAt > decisionAt.Date ? decisionAt.Date : decisionAt.AddTicks(-1);
    if (!byMonth.TryGetValue(cutoff, out var model))
    {
        var samples = history.Where(r => r.Time >= cutoff.AddMonths(-18) && r.Time.AddMinutes(150) < cutoff)
            .Select(r => new ScoreSample
            {
                MatchId = r.Id, LeagueName = r.League, HomeTeam = r.Home, AwayTeam = r.Away,
                HomeScore = r.HomeGoals, AwayScore = r.AwayGoals, MatchTime = r.Time
            }).ToList();
        model = ScorelineModel.Fit(samples, asOf: cutoff);
        byMonth[cutoff] = model;
    }
    timing.Add(string.Join('\t', book.MatchId.ToString(CultureInfo.InvariantCulture), book.Play,
        book.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        decisionAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        book.OddsAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        cutoff.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        (cutoff < decisionAt ? "cutoff-before-decision" : "cutoff-not-before-decision")));
    var match = history.FirstOrDefault(r => r.Id == book.MatchId);
    if (match is null)
    {
        archiveNoMatch++;
        scored.Add(book.MatchId + "\t" + book.Play + "\tnot-in-score-export");
        continue;
    }
    var goals = model.Ready ? model.ExpectedGoals(match.League, match.Home, match.Away, null) : null;
    if (goals is null)
    {
        archiveNoStrength++;
        scored.Add(book.MatchId + "\t" + book.Play + "\tno-strength");
        continue;
    }
    var cutoffText = cutoff.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
    var snap = string.Join('\t', cutoffText, book.MatchId.ToString(CultureInfo.InvariantCulture),
        goals.Value.Home.ToString("0.00000000", CultureInfo.InvariantCulture),
        goals.Value.Away.ToString("0.00000000", CultureInfo.InvariantCulture),
        model.Rho.ToString("0.000", CultureInfo.InvariantCulture));
    var snapKey = cutoffText + "\t" + book.MatchId.ToString(CultureInfo.InvariantCulture);
    if (writtenSnapshots.TryAdd(snapKey, snap) && !writeSnapshots
        && (!snapshotLines.TryGetValue(snapKey, out var sealedLine) || sealedLine != snap))
    {
        Console.Error.WriteLine("blocked:fit-snapshot-mismatch\t" + snapKey);
        return 2;
    }
    var raw = FullSupportDixonColes.Create(goals.Value.Home, goals.Value.Away, model.Rho);
    var identity = TemperatureCalibrator.Apply(raw, 1);
    var scaled = TemperatureCalibrator.Apply(raw, FrozenTemperature);
    var margin = book.Play switch
    {
        "BF" => PlayMargins.AggregateScores(scaled),
        "JQ" => PlayMargins.AggregateGoals(scaled),
        "SPF" => PlayMargins.AggregateResult(scaled),
        "NSPF" => book.Handicap is decimal k ? PlayMargins.AggregateHandicap(scaled, k) : Margin.Fail("handicap-missing"),
        _ => Margin.Fail("play-not-in-observation")
    };
    if (!margin.Ok)
    {
        scored.Add(book.MatchId + "\t" + book.Play + "\t" + margin.Status);
        continue;
    }
    var codes = Codes(book.Play);
    var trueCode = TrueCode(book, match);
    var trueIndex = Array.IndexOf(codes, trueCode);
    if (trueIndex < 0 || margin.Values[trueIndex] <= 0)
    {
        scored.Add(book.MatchId + "\t" + book.Play + "\ttrue-option-missing");
        continue;
    }
    var identityMargin = book.Play switch
    {
        "BF" => PlayMargins.AggregateScores(identity),
        "JQ" => PlayMargins.AggregateGoals(identity),
        "SPF" => PlayMargins.AggregateResult(identity),
        "NSPF" => book.Handicap is decimal idk ? PlayMargins.AggregateHandicap(identity, idk) : Margin.Fail("handicap-missing"),
        _ => Margin.Fail("play-not-in-observation")
    };
    var lossIdentity = identityMargin.Ok && identityMargin.Values[trueIndex] > 0 ? -Math.Log(identityMargin.Values[trueIndex]) : double.NaN;
    var loss = -Math.Log(margin.Values[trueIndex]);
    double brier = 0;
    for (var i = 0; i < margin.Values.Length; i++)
    {
        var y = i == trueIndex ? 1d : 0d;
        var diff = margin.Values[i] - y;
        brier += diff * diff;
    }
    Ticket? best = null;
    var prices = odds.Where(o => o.MatchId == book.MatchId && o.Play == book.Play).ToList();
    var snapshot = DecisionDelivery.MarketText(prices.Select(o => (o.Code, o.Odds)));
    if (prices.Count > 0)
    {
        var marketProblem = CandidateArchive.MarketStatus(book.Play, snapshot);
        if (marketProblem != null)
        {
            Console.Error.WriteLine(marketProblem + "\t" + book.MatchId + "\t" + book.Play);
            return 2;
        }
        decimal inverse = 0;
        foreach (var price in prices) inverse += 1m / price.Odds;
        double marketLl = double.NaN;
        double marketBrier = 0;
        foreach (var price in prices)
        {
            var q = (double)((1m / price.Odds) / inverse);
            var y = price.Code == trueCode ? 1d : 0d;
            if (y == 1d) marketLl = q > 0 ? -Math.Log(q) : double.NaN;
            var gap = q - y;
            marketBrier += gap * gap;
        }
        marketRows.Add(new MarketRow(book.Play, loss, marketLl, brier, marketBrier));
    }
    foreach (var price in prices)
    {
        var index = Array.IndexOf(codes, price.Code);
        if (index < 0) continue;
        var p = margin.Values[index];
        var ev = (decimal)p * price.Odds - 1m;
        if (ev <= 0) continue;
        var candidate = new Ticket(book, price.Code, price.Odds, p, ev, price.Code == trueCode, loss, brier);
        if (best is null || candidate.Probability > best.Probability) best = candidate;
    }
    for (var i = 0; i < margin.Values.Length; i++)
        calib.Add(new Calib(book.Play, i, margin.Values[i], i == trueIndex ? 1 : 0));
    losses.Add(new LossRow(book.Play, loss, brier, lossIdentity));
    if (best is not null && !writeSnapshots)
    {
        tickets.Add(best);
        archivePaths.Add(CandidateArchive.WriteRetrospective(outDir, new ArchiveRow
        {
            RunId = DecisionDelivery.DecisionRunId,
            MatchId = book.MatchId,
            LambdaHome = goals.Value.Home,
            LambdaAway = goals.Value.Away,
            Rho = model.Rho,
            Temperature = FrozenTemperature,
            Home = match.HomeGoals,
            Away = match.AwayGoals,
            StoredProbability = best.Probability,
            ModelVersion = DecisionDelivery.RuntimeModel(),
            CodeHash = BuildInfo.Version,
            TrainCutoff = cutoff.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
            AliasHash = "official-integer-handicap",
            SampleRef = "jingcai-decision-v7",
            ManifestHash = manifestHash,
            Play = book.Play,
            Option = best.Option,
            Odds = best.Odds,
            OddsSnapshot = snapshot,
            Handicap = book.Handicap ?? 0m,
            HandicapText = book.Handicap is decimal official ? official.ToString("0.000", CultureInfo.InvariantCulture) : "absent",
            AsOf = book.OddsAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            Lane = "research",
            Decision = "ticket",
            Reason = "highest-probability-among-ev-positive",
            EvidenceId = "retrospective-not-unseen",
            RuleVersion = "one-ticket-ev-positive-T1.1",
            RiskState = "not-reserved-candidate-off"
        }));
    }
    scored.Add(book.MatchId + "\t" + book.Play + "\tprobability-scored\t" + loss.ToString("0.000000", CultureInfo.InvariantCulture));
}

if (writeSnapshots)
{
    var lines = new List<string> { "cutoff\tmatchId\tlambdaHome\tlambdaAway\trho" };
    lines.AddRange(writtenSnapshots.Values.OrderBy(x => x, StringComparer.Ordinal));
    File.WriteAllLines(Path.Combine(outDir, "fit-snapshots.tsv"), lines);
    Console.WriteLine("snapshots=" + writtenSnapshots.Count.ToString(CultureInfo.InvariantCulture));
    return 0;
}
var replay = CandidateArchive.Replay(outDir);
var recomputed = 0;
var replayFailed = 0;
string firstFailure = "";
foreach (var path in archivePaths)
{
    var status = CandidateArchive.Recompute(path, manifestPath);
    if (status == "recomputed") recomputed++;
    else
    {
        replayFailed++;
        if (firstFailure.Length == 0) firstFailure = status;
    }
}
var evaluate = archivePaths.Count == 0 ? CandidateArchive.Evaluate(null) : CandidateArchive.Evaluate(archivePaths[0]);
File.WriteAllLines(Path.Combine(outDir, "archive-replay.txt"), new[]
{
    "written=" + archivePaths.Count.ToString(CultureInfo.InvariantCulture),
    "replayed=" + replay.Count.ToString(CultureInfo.InvariantCulture),
    "recomputed=" + recomputed.ToString(CultureInfo.InvariantCulture),
    "failed=" + replayFailed.ToString(CultureInfo.InvariantCulture),
    "firstFailure=" + (firstFailure.Length == 0 ? "none" : firstFailure),
    "noMatch=" + archiveNoMatch.ToString(CultureInfo.InvariantCulture),
    "noStrength=" + archiveNoStrength.ToString(CultureInfo.InvariantCulture),
    "scoreOutsideOrZero=" + archiveOutside.ToString(CultureInfo.InvariantCulture),
    "archiveKind=decision-ticket",
    "oddsPlaceholder=0",
    "identity=file-hash",
    "approval=runtime-dll",
    "binding=source-row",
    "evaluate=" + evaluate,
    "bq=blocked-no-joint",
    "kind=retrospective"
});
WriteReports(outDir, books, tickets, scored, losses, calib, timing, marketRows);
Console.WriteLine("eligible=" + books.Count(b => b.Status == "eligible"));
Console.WriteLine("tickets=" + tickets.Count);
Console.WriteLine("launch=blocked-below-" + CandidateProtocol.MinTestMatches.ToString(System.Globalization.CultureInfo.InvariantCulture));
return 3;

static string[] Codes(string play) => play switch
{
    "JQ" => new[] { "0", "1", "2", "3", "4", "5", "6", "7" },
    "BF" => JcPlayDomain.Bf.ToArray(),
    _ => new[] { "3", "1", "0" }
};

static string TrueCode(Book book, History match)
{
    if (book.Play == "JQ")
    {
        var g = match.HomeGoals + match.AwayGoals;
        return (g >= 7 ? 7 : g).ToString(CultureInfo.InvariantCulture);
    }
    if (book.Play == "BF") return PlayMargins.OfficialCode(match.HomeGoals, match.AwayGoals);
    var adj = book.Play == "NSPF"
        ? (match.HomeGoals - match.AwayGoals) + (int)book.Handicap!.Value
        : match.HomeGoals - match.AwayGoals;
    return adj > 0 ? "3" : adj == 0 ? "1" : "0";
}

static void WriteReports(string outDir, List<Book> books, List<Ticket> tickets, List<string> scored, List<LossRow> losses, List<Calib> calib, List<string> timing, List<MarketRow> marketRows)
{
    File.WriteAllLines(Path.Combine(outDir, "probability-rows.tsv"), scored);
    File.WriteAllLines(Path.Combine(outDir, "timing.tsv"), timing);
    WriteDaily(outDir, "daily-kickoff.tsv", books, tickets, b => b.Time.Date);
    WriteDaily(outDir, "daily-decision.tsv", books, tickets, b => b.Time.AddMinutes(-150).Date);
    var ticketLines = new List<string> { "date\tcategory\tmatchId\tplay\toption\todds\tprobability\tev\thit\tlogLoss\tbrier" };
    foreach (var t in tickets.OrderBy(t => t.Book.Time).ThenBy(t => t.Book.MatchId))
        ticketLines.Add(string.Join('\t', t.Book.Time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Category(t.Book.Play),
            t.Book.MatchId.ToString(CultureInfo.InvariantCulture), t.Book.Play, t.Option,
            t.Odds.ToString(CultureInfo.InvariantCulture), t.Probability.ToString("0.000000", CultureInfo.InvariantCulture),
            t.Ev.ToString("0.0000", CultureInfo.InvariantCulture), t.Hit ? "1" : "0",
            t.LogLoss.ToString("0.000000", CultureInfo.InvariantCulture), t.Brier.ToString("0.000000", CultureInfo.InvariantCulture)));
    File.WriteAllLines(Path.Combine(outDir, "tickets.tsv"), ticketLines);

    WriteDaily(outDir, "daily.tsv", books, tickets, b => b.Time.Date);
    WriteRest(outDir, books, tickets, losses, calib, marketRows);
}

static void WriteDaily(string outDir, string name, List<Book> books, List<Ticket> tickets, Func<Book, DateTime> dayOf)
{
    var daily = new List<string> { "date\tcategory\teligibleMatches\ttickets\tsettledMatches\tmatchesWithAnyHit\tticketHits\tticketRate\tcoverage\todds<2\todds2to4\todds4to10\todds>=10" };
    foreach (var group in books.Where(b => b.Status == "eligible").GroupBy(b => dayOf(b).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\t" + Category(b.Play)))
    {
        var key = group.Key.Split('\t');
        var dayTickets = tickets.Where(t => dayOf(t.Book).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == key[0] && Category(t.Book.Play) == key[1]).ToList();
        var eligibleMatches = group.Select(b => b.MatchId).Distinct().Count();
        var settled = dayTickets.Select(t => t.Book.MatchId).Distinct().Count();
        var anyHit = dayTickets.GroupBy(t => t.Book.MatchId).Count(g => g.Any(t => t.Hit));
        var hits = dayTickets.Count(t => t.Hit);
        var rate = dayTickets.Count == 0 ? "空榜" : (hits / (double)dayTickets.Count).ToString("0.000", CultureInfo.InvariantCulture);
        var coverage = eligibleMatches == 0 ? "0" : (settled / (double)eligibleMatches).ToString("0.000", CultureInfo.InvariantCulture);
        daily.Add(string.Join('\t', key[0], key[1], eligibleMatches, dayTickets.Count, settled, dayTickets.Count == 0 ? "空榜" : anyHit.ToString(CultureInfo.InvariantCulture),
            dayTickets.Count == 0 ? "空榜" : hits.ToString(CultureInfo.InvariantCulture), rate, coverage,
            dayTickets.Count(t => t.Odds < 2m), dayTickets.Count(t => t.Odds >= 2m && t.Odds < 4m),
            dayTickets.Count(t => t.Odds >= 4m && t.Odds < 10m), dayTickets.Count(t => t.Odds >= 10m)));
    }
    File.WriteAllLines(Path.Combine(outDir, name), daily);
}

static void WriteRest(string outDir, List<Book> books, List<Ticket> tickets, List<LossRow> losses, List<Calib> calib, List<MarketRow> marketRows)
{
    var byMatch = new List<string> { "matchId\ttickets\thits\tplays" };
    foreach (var g in tickets.GroupBy(t => t.Book.MatchId).OrderBy(g => g.Key))
        byMatch.Add(g.Key.ToString(CultureInfo.InvariantCulture) + "\t" + g.Count() + "\t" + g.Count(t => t.Hit)
            + "\t" + string.Join(",", g.Select(t => t.Book.Play + ":" + t.Option + (t.Hit ? ":hit" : ":miss"))));
    File.WriteAllLines(Path.Combine(outDir, "by-match.tsv"), byMatch);

    var summary = new List<string>
    {
        "kind=small-sample-retrospective",
        "temperature=1.1",
        "temperatureRefitOnThisSample=no",
        "launch=blocked-below-" + CandidateProtocol.MinTestMatches.ToString(CultureInfo.InvariantCulture),
        "candidate=off",
        "bq=blocked-no-joint",
        "engineeringPassIsNotUnseenValidation=yes"
    };
    var eligible = books.Where(b => b.Status == "eligible" && b.Play is "BF" or "JQ" or "SPF" or "NSPF").ToList();
    var milkMatches = eligible.Where(b => b.Play is "BF" or "JQ").Select(b => b.MatchId).ToHashSet();
    var spfMatches = eligible.Where(b => b.Play == "SPF").Select(b => b.MatchId).ToHashSet();
    var nspfMatches = eligible.Where(b => b.Play == "NSPF").Select(b => b.MatchId).ToHashSet();
    var intersection = milkMatches.Count(id => spfMatches.Contains(id) && nspfMatches.Contains(id));
    summary.Add("timezone=Asia/Shanghai");
    summary.Add("utcOffset=+08:00");
    summary.Add("eligibleRecords=" + eligible.Count.ToString(CultureInfo.InvariantCulture) + " unit=match-x-play");
    summary.Add("eligibleMatches=" + eligible.Select(b => b.MatchId).Distinct().Count().ToString(CultureInfo.InvariantCulture));
    summary.Add("intersectionMatches=" + intersection.ToString(CultureInfo.InvariantCulture) + " categories=大奶,胜平负,让球胜平负");
    summary.Add("ticketMatches=" + tickets.Select(t => t.Book.MatchId).Distinct().Count().ToString(CultureInfo.InvariantCulture));
    var parent = books.GroupBy(b => b.MatchId).ToList();
    summary.Add("parentMatches=" + parent.Count.ToString(CultureInfo.InvariantCulture));
    summary.Add("parentWithEligible=" + parent.Count(g => g.Any(b => b.Status == "eligible")).ToString(CultureInfo.InvariantCulture));
    summary.Add("parentWithoutEligible=" + parent.Count(g => g.All(b => b.Status != "eligible")).ToString(CultureInfo.InvariantCulture));
    var at0230 = books.Where(b => b.Time.Hour == 2 && b.Time.Minute == 30 && b.Time.Second == 0).ToList();
    summary.Add("kickoff0230Records=" + at0230.Count.ToString(CultureInfo.InvariantCulture) + " unit=match-x-play");
    summary.Add("kickoff0230Matches=" + at0230.Select(b => b.MatchId).Distinct().Count().ToString(CultureInfo.InvariantCulture));
    foreach (var statusGroup in books.GroupBy(b => b.Status).OrderBy(g => g.Key, StringComparer.Ordinal))
        summary.Add("status " + statusGroup.Key + "=" + statusGroup.Count().ToString(CultureInfo.InvariantCulture));
    var byDay = eligible.GroupBy(b => b.Time.Date);
    var issuedDays = 0;
    var noHitDays = 0;
    var emptyDays = 0;
    foreach (var day in byDay)
    {
        var dayTickets = tickets.Where(t => t.Book.Time.Date == day.Key).ToList();
        if (dayTickets.Count == 0) emptyDays++;
        else
        {
            issuedDays++;
            if (dayTickets.All(t => !t.Hit)) noHitDays++;
        }
    }
    summary.Add("daysWithTickets=" + issuedDays.ToString(CultureInfo.InvariantCulture));
    summary.Add("daysWithNoHit=" + noHitDays.ToString(CultureInfo.InvariantCulture));
    summary.Add("daysWithNoTicket=" + emptyDays.ToString(CultureInfo.InvariantCulture));
    if (tickets.Count > 0)
    {
        summary.Add("marketComparison=de-vig-q=(1/odds)/sum(1/odds) on the same full board");
        summary.Add("smallSampleMarketFile=odds.tsv");
        summary.Add("walkForwardMarketFile=not-supplied");
        summary.Add("issuedTicketMeanModelProbability=" + tickets.Average(t => t.Probability).ToString("0.000000", CultureInfo.InvariantCulture));
        summary.Add("issuedTicketMeanRawImplied=1/odds-of-chosen-option-not-de-vig-not-accuracy " + tickets.Average(t => 1d / (double)t.Odds).ToString("0.000000", CultureInfo.InvariantCulture));
        summary.Add("marketSignificance=not-tested point-estimate-only");
    }
    foreach (var play in new[] { "BF", "JQ", "BQ", "SPF", "NSPF" })
    {
        var rows = books.Where(b => b.Play == play).ToList();
        var issued = tickets.Where(t => t.Book.Play == play).ToList();
        var playLoss = losses.Where(x => x.Play == play).ToList();
        var playMarket = marketRows.Where(x => x.Play == play).ToList();
        summary.Add(play + " eligible=" + rows.Count(b => b.Status == "eligible")
            + " excluded=" + rows.Count(b => b.Status != "eligible")
            + " probabilityRows=" + playLoss.Count
            + " tickets=" + issued.Count
            + " ticketHits=" + issued.Count(t => t.Hit)
            + " logLossT1=" + Mean(playLoss.Select(x => x.LossIdentity).Where(double.IsFinite).ToArray())
            + " logLossT1.1=" + Mean(playLoss.Select(x => x.Loss).ToArray())
            + " brierT1.1=" + Mean(playLoss.Select(x => x.Brier).ToArray())
            + " marketDeVigLogLoss=" + Mean(playMarket.Select(x => x.MarketLogLoss).Where(double.IsFinite).ToArray())
            + " marketDeVigBrier=" + Mean(playMarket.Select(x => x.MarketBrier).Where(double.IsFinite).ToArray())
            + " marketRows=" + playMarket.Count.ToString(CultureInfo.InvariantCulture));
    }
    File.WriteAllLines(Path.Combine(outDir, "summary.txt"), summary);
    var bins = new List<string> { "play\toptionIndex\tbin\thits\tcount" };
    foreach (var g in calib.GroupBy(c => c.Play + "\t" + c.Index))
    {
        var count = new int[10];
        var hits = new int[10];
        foreach (var row in g)
        {
            var bin = Math.Min(9, (int)(Math.Clamp(row.P, 0, 0.999999) * 10));
            count[bin]++;
            hits[bin] += row.Hit;
        }
        for (var i = 0; i < 10; i++)
            if (count[i] > 0) bins.Add(g.Key + "\t" + i + "\t" + hits[i] + "\t" + count[i]);
    }
    File.WriteAllLines(Path.Combine(outDir, "calibration.tsv"), bins);
    var diag = new List<string> { "play\ttickets\thitRate\tmeanProbability\tgap\tdiagnosis" };
    foreach (var play in new[] { "BF", "JQ", "BQ", "SPF", "NSPF" })
    {
        var issued = tickets.Where(t => t.Book.Play == play).ToList();
        if (issued.Count == 0)
        {
            diag.Add(play + "\t0\tna\tna\tna\t" + (play == "BQ" ? "blocked-no-joint" : "no-tickets"));
            continue;
        }
        var rate = issued.Count(t => t.Hit) / (double)issued.Count;
        var mean = issued.Average(t => t.Probability);
        var gap = mean - rate;
        diag.Add(play + "\t" + issued.Count + "\t" + rate.ToString("0.000000", CultureInfo.InvariantCulture)
            + "\t" + mean.ToString("0.000000", CultureInfo.InvariantCulture)
            + "\t" + gap.ToString("0.000000", CultureInfo.InvariantCulture)
            + "\t" + (gap > 0 ? "model-above-realized" : "not-above-realized"));
    }
    File.WriteAllLines(Path.Combine(outDir, "overconfidence.tsv"), diag);
}

static string Mean(double[] values) => values.Length == 0 ? "na" : values.Average().ToString("0.000000", CultureInfo.InvariantCulture);
static string Category(string play) => play is "BF" or "JQ" ? "大奶" : play == "SPF" ? "胜平负" : play == "NSPF" ? "让球胜平负" : "阻断";

static List<History> LoadHistory(string path)
{
    var list = new List<History>();
    foreach (var line in File.ReadLines(path))
    {
        var part = line.Split('\t');
        if (part.Length < 7 || !long.TryParse(part[0], out var id)) continue;
        if (!DateTime.TryParse(part[4], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) continue;
        if (!int.TryParse(part[5], out var home) || !int.TryParse(part[6], out var away)) continue;
        list.Add(new History(id, part[1], part[2], part[3], time, home, away));
    }
    return list;
}

static List<Book> LoadBooks(string path, Action<string> reject)
{
    var list = new List<Book>();
    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (var line in File.ReadLines(path))
    {
        if (line.StartsWith("MatchId", StringComparison.Ordinal)) continue;
        var part = line.Split('\t');
        if (part.Length < 9 || !long.TryParse(part[0], out var id)) continue;
        if (!DateTime.TryParse(part[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) continue;
        if (!int.TryParse(part[2], out var home) || !int.TryParse(part[3], out var away)) continue;
        var eligible = part[8] == "eligible";
        var hasOddsAt = DateTime.TryParse(part[5], CultureInfo.InvariantCulture, DateTimeStyles.None, out var captured);
        if (eligible && !hasOddsAt)
        {
            reject("blocked:time-missing\t" + id.ToString(CultureInfo.InvariantCulture) + "\t" + part[4]);
            return list;
        }
        decimal? handicap = decimal.TryParse(part[6], NumberStyles.Number, CultureInfo.InvariantCulture, out var h) ? h : null;
        if (eligible && part[4] == "NSPF" && handicap is null)
        {
            reject("blocked:handicap-missing\t" + id.ToString(CultureInfo.InvariantCulture));
            return list;
        }
        if (eligible && !seen.Add(id.ToString(CultureInfo.InvariantCulture) + "\t" + part[4]))
        {
            reject("blocked:source-row-duplicate\t" + id.ToString(CultureInfo.InvariantCulture) + "\t" + part[4]);
            return list;
        }
        list.Add(new Book(id, time, home, away, part[4], handicap, part[8], hasOddsAt ? captured : time));
    }
    return list;
}

static List<Price> LoadOdds(string path)
{
    var list = new List<Price>();
    foreach (var line in File.ReadLines(path))
    {
        if (line.StartsWith("MatchId", StringComparison.Ordinal)) continue;
        var part = line.Split('\t');
        if (part.Length < 4 || !long.TryParse(part[0], out var id)) continue;
        if (!decimal.TryParse(part[3], NumberStyles.Number, CultureInfo.InvariantCulture, out var odds)) continue;
        list.Add(new Price(id, part[1], part[2], odds));
    }
    return list;
}

sealed record History(long Id, string League, string Home, string Away, DateTime Time, int HomeGoals, int AwayGoals);
sealed record Book(long MatchId, DateTime Time, int HomeGoals, int AwayGoals, string Play, decimal? Handicap, string Status, DateTime OddsAt);
sealed record Price(long MatchId, string Play, string Code, decimal Odds);
sealed record Ticket(Book Book, string Option, decimal Odds, double Probability, decimal Ev, bool Hit, double LogLoss, double Brier);
sealed record LossRow(string Play, double Loss, double Brier, double LossIdentity);
sealed record MarketRow(string Play, double ModelLogLoss, double MarketLogLoss, double ModelBrier, double MarketBrier);
sealed record Calib(string Play, int Index, double P, int Hit);
