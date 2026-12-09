using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.SaveChain;

/// <summary>
/// 周四001 的真实核对：源名必须是维多利亚对布拉干蒂诺RB。
/// 新 Core 走当前进程里的引擎和核对闸门；旧 Core 用单独的加载上下文，字节必须是现网已部署的那一份。
/// 不写 FbMilkPick，不发布。
/// </summary>
public static class AliasGate
{
    public const string BaselineCoreSha = "978D754F91DFD1605CA36850934CE39F7FCD2CDA71BD6EF2C499DD84B306E661";
    public const string LiveDataSha = "08D9C2073F8C75DF5C2BAA335E204F64C6306B4E9D28E488584A92F62A60C923";
    public const string LiveSourcesSha = "8F1E5C37A8AA3F1270936EBB78E8D2434062BC6300CF023CA11F84910DC44085";
    public const string DataSha = "B8442200952C3373F4A04DAC71496915A1C882EA3A7A9B043BBE432AD36C7FCE";
    public const string SourcesSha = "8A16FB7B8D855756C9CB0D7F7F6F3AF4634B7A11214A84A51F7E9100C73E5978";

    public const long SlateMatchId = 1362504;
    public const string MatchNo = "周四001";
    public const string League = "巴甲";
    public const string Home = "维多利亚";
    public const string Away = "布拉干蒂诺RB";
    public const string CanonicalName = "巴甘蒂诺";
    public const string Youth = "布拉干蒂诺RB青年队";
    public const string Women = "布拉干蒂诺女足";
    public const string OtherClub = "布拉干萨";
    public const int SeniorGames = 4;
    public const int SideGames = 2;

    public readonly record struct AliasSample(
        long MatchId, string League, string Home, string Away, int HomeScore, int AwayScore, DateTime When)
    {
        public ScoreSample ToSample() => new()
        {
            MatchId = MatchId, LeagueName = League, HomeTeam = Home, AwayTeam = Away,
            HomeScore = HomeScore, AwayScore = AwayScore, MatchTime = When
        };
    }

    public static List<AliasSample> Samples(DateTime now)
    {
        var list = new List<AliasSample>();
        var id = 8801360101L;
        void Add(string league, string home, string away, int daysAgo)
            => list.Add(new AliasSample(id++, league, home, away, 1, 0, now.AddDays(-daysAgo)));

        for (var i = 0; i < SeniorGames; i++) Add(League, Home, "陪练甲", 20 + i);
        for (var i = 0; i < SeniorGames; i++) Add(League, CanonicalName, "陪练乙", 30 + i);
        for (var i = 0; i < SideGames; i++) Add("巴青锦", Youth, "青年陪练", 40 + i);
        for (var i = 0; i < SideGames; i++) Add("巴女甲", Women, "女足陪练", 50 + i);
        for (var i = 0; i < SideGames; i++) Add("葡杯", OtherClub, "葡陪练", 60 + i);
        for (var i = 0; i < 20; i++) Add(League, "陪练甲", "陪练乙", 70 + i);
        return list;
    }

    public static async Task<int> RunAsync(string connection, string database, string server, string baselineCore)
    {
        var guard = await SaveChainRunner.GuardAsync(connection, database, server);
        if (guard != 0) return guard;

        var productDir = AppContext.BaseDirectory;
        var dataPath = Path.Combine(productDir, "AiFootBall.Data.dll");
        var sourcesPath = Path.Combine(productDir, "AiFootBall.Sources.dll");
        var dataHash = Sha256(dataPath);
        var sourcesHash = Sha256(sourcesPath);
        var baselineHash = Sha256(baselineCore);
        Console.WriteLine("ALIAS-GATE baseline " + baselineHash);
        Console.WriteLine("ALIAS-GATE data " + dataHash);
        Console.WriteLine("ALIAS-GATE data-live " + LiveDataSha);
        Console.WriteLine("ALIAS-GATE sources " + sourcesHash);
        Console.WriteLine("ALIAS-GATE sources-live " + LiveSourcesSha);
        Console.WriteLine("ALIAS-GATE core " + Sha256(typeof(TeamAliases).Assembly.Location));
        if (!string.Equals(baselineHash, BaselineCoreSha, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("旧 Core 不是现网已部署字节。");
            return 4;
        }
        if (string.Equals(dataHash, LiveDataSha, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Data 仍是现网字节。青年队历史查询的缺口 LIKE 不在这份程序里。");
            return 4;
        }
        if (!string.Equals(dataHash, DataSha, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Data 不是本次青年队查询修复的字节。");
            return 4;
        }
        if (string.Equals(sourcesHash, LiveSourcesSha, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Sources 仍是现网字节。超时和异常日志还不能同时定位作业、来源、出榜槽、耗时和原因。");
            return 4;
        }
        if (!string.Equals(sourcesHash, SourcesSha, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Sources 不是本次故障日志修复的字节。");
            return 4;
        }

        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        var now = await conn.ExecuteScalarAsync<DateTime>("SELECT SYSDATETIME()");
        var samples = Samples(now);
        await SeedAsync(conn, samples);
        Console.WriteLine("RELATION production-team-3343 spelling=巴甘蒂诺 fixture-team-id=9003343 rows-not-copied senior-games=" + SeniorGames);
        Console.WriteLine("RELATION production-97 is home 维多利亚 same-identity count; fixture seeds " + SeniorGames + " exact rows, not 97");

        var repo = new BettingRepository(new SqlConnectionFactory(connection));
        var names = new[] { Home, Away, CanonicalName, Youth, Women, OtherClub };
        var games = await repo.GetRecentTeamGamesAsync(names);
        foreach (var name in names)
            Console.WriteLine($"ALIAS-GATE new-count {name}={games.GetValueOrDefault(name)}");

        var current = EvaluateCurrent(samples);
        Console.WriteLine(current.Log);
        if (!current.Ok)
        {
            Console.Error.WriteLine("新 Core 没有越过 name-unresolved。");
            return 4;
        }
        if (games.GetValueOrDefault(Away) != SeniorGames
            || games.GetValueOrDefault(CanonicalName) != SeniorGames
            || games.GetValueOrDefault(Youth) != SideGames
            || games.GetValueOrDefault(Women) != SideGames
            || games.GetValueOrDefault(OtherClub) != SideGames
            || games.GetValueOrDefault(Home) != SeniorGames)
        {
            Console.Error.WriteLine("新 Core 的 18 个月库检场次与夹具不符，或把青年队、女足、布拉干萨并进了一线队。");
            return 4;
        }

        var oldGames = await OldCoreProbe.CountAsync(baselineCore, productDir, connection, names);
        foreach (var name in names)
            Console.WriteLine($"ALIAS-GATE old-count {name}={oldGames.GetValueOrDefault(name)}");
        var old = OldCoreProbe.Evaluate(baselineCore, productDir, samples, oldGames);
        Console.WriteLine(old.Log);
        if (!old.Ok)
        {
            Console.Error.WriteLine("旧 Core 没有复现 name-unresolved 拒绝。");
            return 4;
        }
        if (oldGames.GetValueOrDefault(Away) != 0 || oldGames.GetValueOrDefault(Home) < MilkThresholds.MinTeamGames)
        {
            Console.Error.WriteLine("旧 Core 库检不是「客队 0、主队达到门槛」。");
            return 4;
        }

        var picks = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkPick");
        var runs = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.FbMilkRun");
        Console.WriteLine($"ALIAS-GATE official-picks={picks} runs={runs}");
        if (picks != 0 || runs != 0)
        {
            Console.Error.WriteLine("本场景写出了官方票或轮次。");
            return 4;
        }
        Console.WriteLine("ALIAS-GATE ok");
        return 0;
    }

    public static GateOutcome EvaluateCurrent(IReadOnlyList<AliasSample> samples)
    {
        var log = new StringWriter();
        var model = ScorelineModel.Fit(samples.Select(s => s.ToSample()).ToList());
        var resolved = model.Resolve(League, Away);
        log.WriteLine("ALIAS-GATE new resolve=" + (resolved ?? ""));
        log.WriteLine("ALIAS-GATE new knows=" + model.KnowsTeam(League, Away));
        log.WriteLine("ALIAS-GATE new ready=" + model.Ready);
        if (!model.Ready || resolved != CanonicalName || !model.KnowsTeam(League, Away))
            return new GateOutcome(false, log.ToString());
        if (resolved == Youth || resolved == Women || resolved == OtherClub)
            return new GateOutcome(false, log.ToString());

        var built = MilkPickEngine.BuildDetailed(
            new[] { Recommendation() },
            Odds(),
            model);
        foreach (var rejection in built.Rejections)
            log.WriteLine("ALIAS-GATE new rejection " + rejection);
        var named = built.Rejections.Any(r =>
            r.MatchId == SlateMatchId
            && string.Equals(r.Reason, MilkInputRejection.ReasonNameUnresolved, StringComparison.Ordinal));
        if (named || built.Rejections.Any(r => r.Reason == MilkInputRejection.ReasonModelNotReady))
            return new GateOutcome(false, log.ToString());
        log.WriteLine("ALIAS-GATE new name-unresolved=0");
        return new GateOutcome(true, log.ToString());
    }

    private static MatchRecommendation Recommendation() => new()
    {
        Board = Boards.Jc,
        MatchNo = MatchNo,
        MatchId = SlateMatchId,
        LeagueName = League,
        HomeTeam = Home,
        AwayTeam = Away,
        MatchTime = DateTime.Now.AddDays(1),
        TotalLine = 2.5m
    };

    private static Dictionary<long, List<JcOddsHistoryPoint>> Odds() => new()
    {
        [SlateMatchId] = new()
        {
            new JcOddsHistoryPoint
            {
                MatchId = SlateMatchId, PlayType = JcPlayTypes.Spf, OptionCode = "3",
                OptionName = "胜", Odds = 2.10m, CapturedAt = DateTime.Now
            }
        }
    };

    private static async Task SeedAsync(SqlConnection conn, IReadOnlyList<AliasSample> samples)
    {
        await conn.ExecuteAsync(
            "DELETE FROM dbo.FbMatch WHERE MatchId BETWEEN 8801360101 AND 8801360199");
        foreach (var s in samples)
        {
            int? team = s.Home switch
            {
                Home => 9001589,
                CanonicalName => 9003343,
                Youth => 90038206,
                Women => 90076136,
                OtherClub => 9003927,
                _ => null
            };
            await conn.ExecuteAsync(
                @"INSERT INTO dbo.FbMatch
                    (MatchId, LeagueName, MatchTime, HomeTeamId, HomeTeamName, AwayTeamName,
                     HomeScore, AwayScore, Status, Source)
                  VALUES (@id, @lg, @at, @team, @home, @away, @hs, @aa, 3, '500')",
                new
                {
                    id = s.MatchId, lg = s.League, at = s.When, team,
                    home = s.Home, away = s.Away, hs = s.HomeScore, aa = s.AwayScore
                });
        }
    }

    public static string Sha256(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    public readonly record struct GateOutcome(bool Ok, string Log);
}

static class OldCoreProbe
{
    public static async Task<Dictionary<string, int>> CountAsync(
        string baselineCore, string productDir, string connection, IReadOnlyList<string> names)
    {
        var alc = new AliasAlc(baselineCore, productDir);
        var data = alc.LoadFromAssemblyPath(Path.Combine(productDir, "AiFootBall.Data.dll"));
        var factory = Activator.CreateInstance(data.GetType("AiFootBall.Data.SqlConnectionFactory")!, connection)!;
        var repo = Activator.CreateInstance(data.GetType("AiFootBall.Data.BettingRepository")!, factory)!;
        var method = repo.GetType().GetMethod("GetRecentTeamGamesAsync")!;
        var task = (Task)method.Invoke(repo, new object?[] { names, 18, CancellationToken.None })!;
        await task.ConfigureAwait(false);
        var result = task.GetType().GetProperty("Result")!.GetValue(task)!;
        var dict = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in (System.Collections.IEnumerable)result)
        {
            var entry = item!;
            var key = (string)entry.GetType().GetProperty("Key")!.GetValue(entry)!;
            var value = (int)entry.GetType().GetProperty("Value")!.GetValue(entry)!;
            dict[key] = value;
        }
        return dict;
    }

    public static AliasGate.GateOutcome Evaluate(
        string baselineCore, string productDir, IReadOnlyList<AliasGate.AliasSample> samples,
        IReadOnlyDictionary<string, int> games)
    {
        var log = new StringWriter();
        var alc = new AliasAlc(baselineCore, productDir);
        var core = alc.LoadFromAssemblyPath(baselineCore);
        var sources = alc.LoadFromAssemblyPath(Path.Combine(productDir, "AiFootBall.Sources.dll"));
        var model = Fit(core, samples);
        var resolve = model.GetType().GetMethod("Resolve")!;
        var knows = model.GetType().GetMethod("KnowsTeam")!;
        var resolved = resolve.Invoke(model, new object?[] { AliasGate.League, AliasGate.Away }) as string;
        var known = (bool)knows.Invoke(model, new object?[] { AliasGate.League, AliasGate.Away })!;
        log.WriteLine("ALIAS-GATE old resolve=" + (resolved ?? ""));
        log.WriteLine("ALIAS-GATE old knows=" + known);
        if (known || string.Equals(resolved, AliasGate.CanonicalName, StringComparison.Ordinal))
            return new AliasGate.GateOutcome(false, log.ToString());

        var built = Build(sources, core, model);
        var rejections = (System.Collections.IEnumerable)built.GetType().GetProperty("Rejections")!.GetValue(built)!;
        var saw = false;
        string evidence = "";
        foreach (var rejection in rejections)
        {
            var reason = (string)rejection.GetType().GetProperty("Reason")!.GetValue(rejection)!;
            evidence = (string)rejection.GetType().GetProperty("Evidence")!.GetValue(rejection)!;
            log.WriteLine("ALIAS-GATE old rejection " + reason + " " + evidence);
            if (string.Equals(reason, "name-unresolved", StringComparison.Ordinal)
                && evidence.Contains("team=" + AliasGate.Away, StringComparison.Ordinal))
                saw = true;
        }
        if (!saw) return new AliasGate.GateOutcome(false, log.ToString());

        var report = Verify(core, games);
        var issues = (System.Collections.IEnumerable)report.GetType().GetProperty("Issues")!.GetValue(report)!;
        var blocked = false;
        foreach (var issue in issues)
        {
            var key = (string)issue.GetType().GetProperty("Key")!.GetValue(issue)!;
            log.WriteLine("ALIAS-GATE old verify " + key);
            if (key.Contains("队名存疑", StringComparison.Ordinal) && key.Contains("不是新队", StringComparison.Ordinal))
                blocked = true;
        }
        var final = (System.Collections.IEnumerable)report.GetType().GetProperty("Rejections")!.GetValue(report)!;
        foreach (var rejection in final)
        {
            var accepted = (bool)rejection.GetType().GetProperty("Accepted")!.GetValue(rejection)!;
            log.WriteLine("ALIAS-GATE old accepted=" + accepted);
            if (accepted) blocked = false;
        }
        return new AliasGate.GateOutcome(blocked, log.ToString());
    }

    private static object Fit(Assembly core, IReadOnlyList<AliasGate.AliasSample> samples)
    {
        var sampleType = core.GetType("AiFootBall.Core.Models.ScoreSample")!;
        var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(sampleType))!;
        foreach (var s in samples)
        {
            var row = Activator.CreateInstance(sampleType)!;
            Set(row, "MatchId", s.MatchId);
            Set(row, "LeagueName", s.League);
            Set(row, "HomeTeam", s.Home);
            Set(row, "AwayTeam", s.Away);
            Set(row, "HomeScore", s.HomeScore);
            Set(row, "AwayScore", s.AwayScore);
            Set(row, "MatchTime", s.When);
            list.Add(row);
        }
        var fit = core.GetType("AiFootBall.Core.Models.ScorelineModel")!
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "Fit" && m.GetParameters().Length >= 1);
        var args = new object?[fit.GetParameters().Length];
        args[0] = list;
        for (var i = 1; i < args.Length; i++)
        {
            var p = fit.GetParameters()[i];
            args[i] = p.ParameterType == typeof(bool) ? false : null;
        }
        return fit.Invoke(null, args)!;
    }

    private static object Build(Assembly sources, Assembly core, object model)
    {
        var recType = core.GetType("AiFootBall.Core.Models.MatchRecommendation")!;
        var rec = Activator.CreateInstance(recType)!;
        Set(rec, "Board", "jc");
        Set(rec, "MatchNo", AliasGate.MatchNo);
        Set(rec, "MatchId", AliasGate.SlateMatchId);
        Set(rec, "LeagueName", AliasGate.League);
        Set(rec, "HomeTeam", AliasGate.Home);
        Set(rec, "AwayTeam", AliasGate.Away);
        Set(rec, "MatchTime", DateTime.Now.AddDays(1));
        Set(rec, "TotalLine", 2.5m);
        var recs = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(recType))!;
        recs.Add(rec);

        var pointType = core.GetType("AiFootBall.Core.Models.JcOddsHistoryPoint")!;
        var point = Activator.CreateInstance(pointType)!;
        Set(point, "MatchId", AliasGate.SlateMatchId);
        Set(point, "PlayType", "SPF");
        Set(point, "OptionCode", "3");
        Set(point, "OptionName", "胜");
        Set(point, "Odds", 2.10m);
        Set(point, "CapturedAt", DateTime.Now);
        var points = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(pointType))!;
        points.Add(point);
        var odds = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(long), points.GetType()))!;
        odds.GetType().GetMethod("Add")!.Invoke(odds, new object[] { AliasGate.SlateMatchId, points });

        var build = sources.GetType("AiFootBall.Sources.MilkPickEngine")!
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "BuildDetailed");
        var args = new object?[build.GetParameters().Length];
        args[0] = recs;
        args[1] = odds;
        args[2] = model;
        for (var i = 3; i < args.Length; i++)
            args[i] = build.GetParameters()[i].ParameterType == typeof(bool) ? false : null;
        return build.Invoke(null, args)!;
    }

    private static object Verify(Assembly core, IReadOnlyDictionary<string, int> games)
    {
        var sourceType = core.GetType("AiFootBall.Core.Models.MilkSourceMatch")!;
        var source = Activator.CreateInstance(sourceType)!;
        Set(source, "MatchId", AliasGate.SlateMatchId);
        Set(source, "MatchNo", AliasGate.MatchNo);
        Set(source, "LeagueName", AliasGate.League);
        Set(source, "HomeTeam", AliasGate.Home);
        Set(source, "AwayTeam", AliasGate.Away);
        Set(source, "SalesDate", DateTime.Today);
        var keys = new List<string>();
        foreach (var play in JcPlayDomain.Plays)
        {
            var domain = JcPlayDomain.Of(play);
            if (domain is null) continue;
            foreach (var code in domain) keys.Add(play + "|" + code);
        }
        Set(source, "OptionKeys", keys);
        var sources = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(sourceType))!;
        sources.Add(source);

        var rejectionType = core.GetType("AiFootBall.Core.Models.MilkInputRejection")!;
        var rejection = Activator.CreateInstance(rejectionType)!;
        Set(rejection, "MatchId", AliasGate.SlateMatchId);
        Set(rejection, "MatchNo", AliasGate.MatchNo);
        Set(rejection, "LeagueName", AliasGate.League);
        Set(rejection, "HomeTeam", AliasGate.Home);
        Set(rejection, "AwayTeam", AliasGate.Away);
        Set(rejection, "Reason", "name-unresolved");
        Set(rejection, "Evidence", "team=" + AliasGate.Away + ";league=" + AliasGate.League + ";games=0;min=3");
        var rejections = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(rejectionType))!;
        rejections.Add(rejection);

        Func<string?, int> teamGames = name =>
            !string.IsNullOrWhiteSpace(name) && games.TryGetValue(name.Trim(), out var n) ? n : -1;
        var verify = core.GetType("AiFootBall.Core.Models.MilkSourceSlate")!
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "Verify");
        var args = new object?[verify.GetParameters().Length];
        args[0] = sources;
        args[1] = null;
        args[2] = rejections;
        args[3] = DateTime.Now;
        args[4] = teamGames;
        if (args.Length > 5) args[5] = 3;
        return verify.Invoke(null, args)!;
    }

    private static void Set(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name)!;
        prop.SetValue(target, value);
    }

    private sealed class AliasAlc : AssemblyLoadContext
    {
        private readonly string _core;
        private readonly string _dir;

        public AliasAlc(string core, string dir) : base("alias-gate-old-" + Guid.NewGuid().ToString("N"), true)
        {
            _core = core;
            _dir = dir;
        }

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == "AiFootBall.Core") return LoadFromAssemblyPath(_core);
            if (name.Name is "AiFootBall.Data" or "AiFootBall.Sources")
                return LoadFromAssemblyPath(Path.Combine(_dir, name.Name + ".dll"));
            return null;
        }
    }
}
