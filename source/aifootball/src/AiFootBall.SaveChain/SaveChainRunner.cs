using System.Globalization;
using System.Text.Json;
using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AiFootBall.SaveChain;

public static class SaveChainRunner
{
    public const long HistoryFirst = 910000001;
    public const long HistoryLast = 910000030;
    public const long NormalMatch = 910000101;
    public const long UnnormalizedMatch = 910000102;
    public const long UnitMatch = 910000103;
    public const long LegacyMatch = 910000180;
    public const long FailedMatch = 910000181;
    public const long WrongDateMatch = 910000182;

    /// <summary>
    /// guard、prepare、run 共用的库身份查询。Database、Server 是保留字，别名必须括起来。
    /// 列名仍是 Server、Database，对应下面元组的两个字段。
    /// </summary>
    public const string LiveIdentitySql =
        "SELECT CAST(@@SERVERNAME AS nvarchar(256)) AS [Server], CAST(DB_NAME() AS nvarchar(256)) AS [Database]";

    public static async Task<int> GuardAsync(string connection, string database, string server)
    {
        var live = await ReadLiveAsync(connection);
        var rejected = SaveChainGuard.RejectLive(live.Server, live.Database, server, database);
        if (rejected is not null)
        {
            Console.Error.WriteLine(rejected);
            return 2;
        }
        Console.WriteLine($"STEP guard ok server={live.Server} database={live.Database}");
        return 0;
    }

    public static async Task<int> PrepareAsync(string connection, string database, string server)
    {
        var guard = await GuardAsync(connection, database, server);
        if (guard != 0) return guard;
        var dir = SchemaDir();
        var order = await File.ReadAllLinesAsync(Path.Combine(dir, "order.txt"));
        foreach (var name in order.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var path = Path.Combine(dir, name.Trim());
            Console.WriteLine("STEP script " + name.Trim());
            await ExecuteScriptAsync(connection, path);
        }
        await ApplyProductSelfHealAsync(connection);
        Console.WriteLine("STEP self-heal ok");
        await RecommendationSchema.EnsureAsync(new SqlConnectionFactory(connection));
        Console.WriteLine("STEP startup-schema ok");
        var gaps = await SaveChainContract.ReadGapsAsync(connection);
        if (gaps.Count > 0)
        {
            foreach (var gap in gaps)
                Console.Error.WriteLine("契约缺项 " + gap);
            return 3;
        }
        Console.WriteLine("STEP prepare ok");
        return 0;
    }

    public static async Task<int> RunScenarioAsync(
        string connection, string database, string server, string scenario, string snapshot, DateTime? clock)
    {
        var guard = await GuardAsync(connection, database, server);
        if (guard != 0) return guard;
        Directory.CreateDirectory(snapshot);
        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        var serverNow = await conn.ExecuteScalarAsync<DateTime>("SELECT SYSDATETIME()");
        if (clock is DateTime frozen && Math.Abs((frozen - serverNow).TotalMinutes) > 2)
        {
            Console.Error.WriteLine("时钟与数据库 SYSDATETIME 相差超过 2 分钟。在售和采集完整度仍按数据库时间，本次停止。");
            return 2;
        }

        var outside = await conn.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM dbo.BettingCard
            WHERE Board='jc' AND MatchTime > SYSDATETIME()
              AND (MatchId IS NULL OR MatchId NOT BETWEEN 910000101 AND 910000103)
            """);
        if (outside > 0)
        {
            Console.Error.WriteLine("专用库里还有其他未开赛竞彩受注卡。本工具不删除它们，本次停止，避免把采集判成不完整。");
            return 4;
        }

        await EnsureHistoryAsync(conn);
        var wall = RecommendationSelection.JcSaleHours.Now();
        Console.WriteLine(
            $"STEP clock db={serverNow:yyyy-MM-dd HH:mm:ss.fffffff} wall={wall:yyyy-MM-dd HH:mm:ss.fffffff}");
        var slate = ChooseSlate(serverNow);
        Console.WriteLine($"STEP slate sales={slate.Sales:yyyy-MM-dd} kick={slate.Kick:yyyy-MM-dd HH:mm} no={slate.Prefix}");
        foreach (var planned in SaveChainPhases.All)
            Console.WriteLine(
                $"STEP plan {planned.Name} source={Join(planned.SourceMatches)} input={Join(planned.InputMatches)} rejections=none prior={(planned.RequiresPriorSuccess ? "上一成功榜" : "无")} expect={planned.Expected} note={planned.Note}");
        var blocker = new BlockingHandler();
        var service = CreateService(connection, blocker, snapshot, serverNow);

        return scenario switch
        {
            "A" => await ScenarioA(service, conn, slate, snapshot, serverNow),
            "B" => await ScenarioB(service, conn, slate, snapshot, serverNow),
            "C" => await ScenarioC(service, conn, slate, snapshot, serverNow),
            "D" => await ScenarioD(service, conn, slate, snapshot, connection, serverNow),
            "E" => await ScenarioE(service, conn, slate, snapshot, serverNow),
            "F" => await ScenarioF(service, conn, slate, snapshot, serverNow),
            _ => 2
        };
    }

    private static async Task<int> ScenarioA(
        RecommendationService service, SqlConnection conn, Slate slate, string snapshot, DateTime serverNow)
    {
        var outcome = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.A);
        return await ExpectPublished(conn, slate, snapshot, outcome, SaveChainPhases.A.Matches, "A");
    }

    private static async Task<int> ScenarioB(
        RecommendationService service, SqlConnection conn, Slate slate, string snapshot, DateTime serverNow)
    {
        decimal marketSum = 0;
        var sawUnnorm = false;
        var sawUnit = false;
        service.BeforeQuarantine = build =>
        {
            marketSum = SumMarket(build, NormalMatch, "BF");
            sawUnnorm = Distort(build, UnnormalizedMatch, ratio: false);
            sawUnit = Distort(build, UnitMatch, ratio: true);
        };
        var outcome = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.B);
        Console.WriteLine("STEP marketPctSum match=" + NormalMatch + " play=BF sum="
            + marketSum.ToString("0.###", CultureInfo.InvariantCulture));
        if (!sawUnnorm || !sawUnit)
        {
            Console.Error.WriteLine("构建没有给出不归一或单位比场次的存档。隔离分支没有被这次输入触发。");
            return 4;
        }
        return await ExpectPublished(conn, slate, snapshot, outcome, new[] { NormalMatch }, "B");
    }

    private static async Task<int> ScenarioC(
        RecommendationService service, SqlConnection conn, Slate slate, string snapshot, DateTime serverNow)
    {
        var first = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.CPrior);
        var published = await ExpectPublished(conn, slate, snapshot, first, SaveChainPhases.CPrior.Matches, "C-prior");
        if (published != 0) return published;
        var before = await BoardKeys(conn, slate.Sales);
        var sawUnnorm = false;
        var sawUnit = false;
        service.BeforeQuarantine = build =>
        {
            sawUnnorm = Distort(build, UnnormalizedMatch, ratio: false);
            sawUnit = Distort(build, UnitMatch, ratio: true);
        };
        var second = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.CAfter);
        if (!sawUnnorm || !sawUnit)
        {
            Console.Error.WriteLine("构建没有给出不归一或单位比场次的存档。隔离分支没有被这次输入触发。");
            return 4;
        }
        PrintEnd(second, false);
        if (second.Published)
        {
            Console.Error.WriteLine("隔离后仍然发布了。");
            return 4;
        }
        if (second.Reason.Contains("未刷新", StringComparison.Ordinal) == false)
        {
            Console.Error.WriteLine("失败原因没有写明未刷新：" + second.Reason);
            return 4;
        }
        if (!ManifestUnrefreshed(snapshot, slate.Sales, second.RunId))
            return 4;
        if (await IsSuccess(conn, second.RunId))
        {
            Console.Error.WriteLine("失败轮被标成 success。");
            return 4;
        }
        var after = await BoardKeys(conn, slate.Sales);
        if (!before.SequenceEqual(after))
        {
            Console.Error.WriteLine("上一成功榜被改写。");
            return 4;
        }
        Console.WriteLine("STEP C ok previous=" + first.RunId + " failed=" + second.RunId);
        return 0;
    }

    private static async Task<int> ScenarioD(
        RecommendationService service, SqlConnection conn, Slate slate, string snapshot, string connection, DateTime serverNow)
    {
        var first = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.DPrior);
        var published = await ExpectPublished(conn, slate, snapshot, first, SaveChainPhases.DPrior.Matches, "D-prior");
        if (published != 0) return published;
        var before = await BoardKeys(conn, slate.Sales);
        await ExecuteScriptAsync(connection, Path.Combine(SchemaDir(), "90_fault.sql"));
        await conn.ExecuteAsync(
            """
            UPDATE dbo.SaveChainFault SET Armed=0 WHERE Target=N'FbMilkPick';
            IF @@ROWCOUNT=0 INSERT INTO dbo.SaveChainFault (Target, Armed) VALUES (N'FbMilkPick', 0);
            UPDATE dbo.SaveChainFault SET Armed=1 WHERE Target=N'FbMilkPick';
            """);
        try
        {
            var failed = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.DFault);
            PrintEnd(failed, false);
            if (failed.Published)
            {
                Console.Error.WriteLine("故障注入后仍然发布。");
                return 4;
            }
            var leftover = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.FbMilkPick WHERE RunId=@run", new { run = failed.RunId });
            if (leftover != 0)
            {
                Console.Error.WriteLine("事务失败后仍留下本轮注单 " + leftover);
                return 4;
            }
            if (await IsSuccess(conn, failed.RunId))
            {
                Console.Error.WriteLine("事务失败轮被标成 success。");
                return 4;
            }
            var after = await BoardKeys(conn, slate.Sales);
            if (!before.SequenceEqual(after))
            {
                Console.Error.WriteLine("事务失败后上一成功榜变了。");
                return 4;
            }
            Console.WriteLine("STEP D ok faultRun=" + failed.RunId + " previous=" + first.RunId);
            Console.WriteLine("STEP D boundary 触发器只覆盖夹具 MatchId 的 FbMilkPick INSERT。不覆盖发布事务、闸门、存档和源账本。");
            return 0;
        }
        finally
        {
            await conn.ExecuteAsync("UPDATE dbo.SaveChainFault SET Armed=0 WHERE Target=N'FbMilkPick'");
            Console.WriteLine("STEP D disarmed");
        }
    }

    private static async Task<int> ScenarioE(
        RecommendationService service, SqlConnection conn, Slate slate, string snapshot, DateTime serverNow)
    {
        // 14 建的 FbMilkPick 没有 RunId。产品在 GetDayAsync 里补列并改唯一键。
        // 先走这次真实读榜，再写证据行。读榜本身不插注。
        await BoardMatchIds(conn, slate.Sales);
        Console.WriteLine("STEP evidence columns ensured by GetDayAsync");
        await InsertEvidenceAsync(conn, slate.Sales);
        var outcome = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.E);
        var published = await ExpectPublished(conn, slate, snapshot, outcome, SaveChainPhases.E.Matches, "E");
        if (published != 0) return published;
        var board = await BoardMatchIds(conn, slate.Sales);
        foreach (var id in new[] { LegacyMatch, FailedMatch, WrongDateMatch })
        {
            if (board.Contains(id))
            {
                Console.Error.WriteLine("官方榜混入了非本轮行 " + id);
                return 4;
            }
        }
        var kept = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.FbMilkPick WHERE MatchId IN @ids",
            new { ids = new[] { LegacyMatch, FailedMatch, WrongDateMatch } });
        if (kept < 3)
        {
            Console.Error.WriteLine("证据行被删掉了，剩下 " + kept);
            return 4;
        }
        Console.WriteLine("STEP E ok evidenceKept=" + kept);
        return 0;
    }

    private static async Task<int> ScenarioF(
        RecommendationService service, SqlConnection conn, Slate slate, string snapshot, DateTime serverNow)
    {
        ScaleSeen seen = new();
        service.BeforeQuarantine = build =>
        {
            seen = ReadScale(build, NormalMatch, JcPlayTypes.Bf);
        };
        var outcome = await RunPhaseAsync(service, conn, slate, serverNow, SaveChainPhases.F);
        var formula = PreviewBfMarketSum(SaveChainPhases.F.BfImpliedSum);
        Console.WriteLine(
            "STEP scale play=BF rows=" + seen.Rows
            + " market=" + seen.Market.ToString("0.000", CultureInfo.InvariantCulture)
            + " pure=" + seen.Pure.ToString("0.000", CultureInfo.InvariantCulture)
            + " blended=" + seen.Blend.ToString("0.000", CultureInfo.InvariantCulture)
            + " formula=" + formula.ToString("0.000", CultureInfo.InvariantCulture));
        Console.WriteLine("STEP F boundary 比分 MarketPct 来自真实构建的赔率去水。本阶段不写入概率，也不改固定水位。纯模型和混合列仍由构建归一。");
        if (seen.Rows != JcPlayDomain.Bf.Count || seen.PureRows != seen.Rows || seen.BlendRows != seen.Rows)
        {
            Console.Error.WriteLine("比分存档不齐，不能把部分合计当成核验结果。");
            return 4;
        }
        if (seen.Market != formula)
        {
            Console.Error.WriteLine("构建看到的 MarketPct 合计与同一套赔率公式不一致。");
            return 4;
        }
        if (formula < 103.425m || formula > 103.536m)
        {
            Console.Error.WriteLine("比分 MarketPct 合计不在约 103.5 的区间。");
            return 4;
        }
        if (Math.Abs(seen.Pure - 100m) > MilkProbScale.Tolerance
            || Math.Abs(seen.Blend - 100m) > MilkProbScale.Tolerance)
        {
            Console.Error.WriteLine("纯模型或混合列没有合计到 100。");
            return 4;
        }
        var ratio = seen.Pure / seen.Market;
        if (ratio < 0.9m || ratio > 1.1m)
        {
            Console.Error.WriteLine("单位比越界：" + ratio.ToString("0.000", CultureInfo.InvariantCulture));
            return 4;
        }
        return await ExpectPublished(conn, slate, snapshot, outcome, SaveChainPhases.F.Matches, "F");
    }

    private static async Task<int> ExpectPublished(
        SqlConnection conn, Slate slate, string snapshot, MilkSaveOutcome outcome, long[] matches, string name)
    {
        PrintEnd(outcome, true);
        if (!outcome.Published || string.IsNullOrWhiteSpace(outcome.RunId))
        {
            Console.Error.WriteLine(name + " 没有发布：" + outcome.Kind + " " + outcome.Reason);
            return 4;
        }
        var status = await conn.ExecuteScalarAsync<string>(
            "SELECT Status FROM dbo.FbMilkRun WHERE RunId=@run", new { run = outcome.RunId });
        var bound = await conn.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM dbo.FbMilkRunDate d
            JOIN dbo.FbMilkRun r ON r.RunId=d.RunId
            WHERE d.RunId=@run AND d.SalesDate=@d AND r.Status='success'
            """,
            new { run = outcome.RunId, d = slate.Sales.Date });
        if (status != "success" || bound != 1)
        {
            Console.Error.WriteLine($"轮次状态={status} 受注日绑定={bound}");
            return 4;
        }
        var board = await BoardKeys(conn, slate.Sales);
        var wanted = board.Where(k => matches.Any(m => k.StartsWith(m + "|", StringComparison.Ordinal))).ToArray();
        if (wanted.Length == 0 || board.Length != wanted.Length)
        {
            Console.Error.WriteLine("榜面场次与预期不一致：" + string.Join(",", board));
            return 4;
        }
        var official = ReadOfficial(snapshot, slate.Sales, outcome.RunId!);
        if (official is null || !official.SequenceEqual(board))
        {
            Console.Error.WriteLine("official.json 与 GetDayAsync 不一致。");
            return 4;
        }
        if (!await OfficialFaceMatches(conn, slate, snapshot, outcome.RunId!))
            return 4;
        Console.WriteLine($"STEP {name} ok run={outcome.RunId} picks={board.Length}");
        return 0;
    }

    private static void PrintEnd(MilkSaveOutcome outcome, bool expectPublished)
    {
        var note = MilkJobEndNote.Format(
            outcome.Published, outcome.RunId, outcome.Written, outcome.Voided,
            outcome.Skipped, outcome.Unused, outcome.Reason, "本入口未跑胜平负管线", 0);
        Console.WriteLine("STEP end " + note);
        var head = outcome.Published ? "大奶榜已刷新" : "本轮未刷新";
        if (!note.StartsWith(head, StringComparison.Ordinal))
            throw new InvalidOperationException("结束语与发布结论不一致。");
        if (expectPublished && outcome.Published && !note.StartsWith("大奶榜已刷新", StringComparison.Ordinal))
            throw new InvalidOperationException("成功结束语不对。");
    }

    private static async Task<MilkSaveOutcome> SaveAsync(RecommendationService service, Slate slate, IEnumerable<long> ids)
    {
        var recs = ids.Select(id => new MatchRecommendation
        {
            Board = Boards.Jc,
            MatchNo = slate.Number(id),
            MatchId = id,
            LeagueName = "英超",
            HomeTeam = "合成主",
            AwayTeam = "合成客",
            MatchTime = slate.Kick
        }).ToList();
        Console.WriteLine("STEP save matches=" + string.Join(",", recs.Select(r => r.MatchId)));
        var outcome = await service.SaveMilkAsync(recs, default);
        Console.WriteLine($"STEP result kind={outcome.Kind} run={outcome.RunId} reason={outcome.Reason}");
        return outcome;
    }

    private static RecommendationService CreateService(
        string connection, BlockingHandler blocker, string snapshot, DateTime? clock)
    {
        var factory = new SqlConnectionFactory(connection);
        var repo = new BettingRepository(factory);
        var hit = new HitProbabilityService(repo, new MilkModelFitStore(factory));
        return new RecommendationService(
            new BettingCardSource(new HttpClient(blocker)),
            repo,
            new JcOddsRepository(factory),
            hit: hit,
            tickets: new TicketRepository(factory),
            milkPicks: new MilkPickRepository(factory),
            fitStore: new MilkModelFitStore(factory))
        {
            SnapshotRoot = snapshot,
            Clock = clock is null ? null : () => clock.Value
        };
    }

    internal static async Task EnsureHistoryAsync(SqlConnection conn)
    {
        var start = new DateTime(2026, 1, 1, 15, 0, 0);
        for (var i = 0; i < 30; i++)
        {
            var id = HistoryFirst + i;
            await conn.ExecuteAsync(
                """
                IF NOT EXISTS (SELECT 1 FROM dbo.FbMatch WHERE MatchId=@id)
                INSERT INTO dbo.FbMatch
                    (MatchId, LeagueName, MatchTime, HomeTeamName, AwayTeamName, HomeScore, AwayScore, Status)
                VALUES (@id, N'英超', @time, @home, @away, 1, 1, 3)
                """,
                new
                {
                    id,
                    time = start.AddDays(i),
                    home = i < 6 ? "合成主" : "主" + i,
                    away = i is >= 6 and < 12 ? "合成客" : "客" + i
                });
        }
    }

    internal static readonly string[] IssueNames = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };

    /// <summary>
    /// 用传入的业务时钟选合成场次，不再另取墙上的 <c>JcSaleHours.Now()</c>。
    /// 先试四小时后的开赛；产品在售规则不接受时，再试之后仍可售的 20:00 / 16:00。
    /// </summary>
    internal static Slate ChooseSlate(DateTime clock)
    {
        var skipped = new List<string>();
        foreach (var kick in CandidateKicks(clock))
        {
            string? prefix = null;
            foreach (var name in IssueNames)
            {
                if (RecommendationSelection.JcSaleHours.Sellable(name + "001", kick, clock))
                {
                    prefix = name;
                    break;
                }
            }
            if (prefix is null)
            {
                skipped.Add(kick.ToString("yyyy-MM-dd HH:mm"));
                continue;
            }
            var sales = SteadyPickRules.SalesDate(prefix + "001", kick, clock.Date);
            if (skipped.Count > 0)
            {
                Console.Error.WriteLine(
                    "STEP slate-skip clock=" + clock.ToString("yyyy-MM-dd HH:mm:ss")
                    + " rejected=" + string.Join(",", skipped)
                    + "。这些开赛时刻在产品在售规则下没有可售期号。");
            }
            return new Slate(prefix, kick, sales);
        }
        var message = "这一刻没有可售期号，停止。clock=" + clock.ToString("yyyy-MM-dd HH:mm:ss")
            + " rejected=" + string.Join(",", skipped);
        Console.Error.WriteLine("STEP slate-fail " + message);
        throw new InvalidOperationException(message);
    }

    private static IEnumerable<DateTime> CandidateKicks(DateTime clock)
    {
        yield return clock.AddHours(4);
        var earliest = clock.AddHours(3);
        for (var day = 0; day < 8; day++)
        {
            var date = earliest.Date.AddDays(day);
            var evening = date.AddHours(20);
            if (evening > clock) yield return evening;
            var afternoon = date.AddHours(16);
            if (afternoon > clock) yield return afternoon;
        }
    }

    private static async Task<MilkSaveOutcome> RunPhaseAsync(
        RecommendationService service, SqlConnection conn, Slate slate, DateTime serverNow, SaveChainPhase phase)
    {
        await AlignSourceAsync(conn, slate, phase, serverNow);
        Console.WriteLine(
            $"STEP phase {phase.Name} source={Join(phase.SourceMatches)} input={Join(phase.InputMatches)} rejections=none prior={(phase.RequiresPriorSuccess ? "上一成功榜" : "无")} expect={phase.Expected}");
        return await SaveAsync(service, slate, phase.Matches);
    }

    internal static async Task AlignSourceAsync(SqlConnection conn, Slate slate, SaveChainPhase phase, DateTime serverNow)
    {
        var captured = serverNow.AddSeconds(-3);
        await conn.ExecuteAsync(SaveChainPhases.FixtureSourceTrimSql, new { keep = phase.Matches });
        foreach (var id in phase.Matches)
        {
            var no = slate.Number(id);
            await conn.ExecuteAsync(
                """
                DELETE FROM dbo.FbJcOddsHistory WHERE MatchId=@id;
                DELETE FROM dbo.BettingCard WHERE Board='jc' AND MatchId=@id;
                UPDATE dbo.FbMatch
                SET LeagueName=N'英超', MatchTime=@kick, HomeTeamName=N'合成主', AwayTeamName=N'合成客', Status=0
                WHERE MatchId=@id;
                IF @@ROWCOUNT=0
                INSERT INTO dbo.FbMatch (MatchId, LeagueName, MatchTime, HomeTeamName, AwayTeamName, Status)
                VALUES (@id, N'英超', @kick, N'合成主', N'合成客', 0);
                INSERT INTO dbo.BettingCard
                    (Board, MatchNo, MatchId, LeagueName, HomeTeam, AwayTeam, MatchTime, CapturedAt)
                VALUES ('jc', @no, @id, N'英超', N'合成主', N'合成客', @kick, @cap);
                """,
                new { id, no, kick = slate.Kick, cap = captured });
            foreach (var point in Book(id, no, captured, phase.BfImpliedSum))
            {
                await conn.ExecuteAsync(
                    """
                    INSERT INTO dbo.FbJcOddsHistory
                        (MatchId, MatchNo, PlayType, OptionCode, OptionName, Odds, CapturedAt)
                    VALUES (@MatchId, @MatchNo, @PlayType, @OptionCode, @OptionName, @Odds, @CapturedAt)
                    """,
                    point);
            }
        }
    }

    private static string Join(IEnumerable<long> ids)
        => string.Join(",", ids);

    private static IEnumerable<JcOddsHistoryPoint> Book(long matchId, string matchNo, DateTime captured, decimal bfImpliedSum)
    {
        var points = new List<JcOddsHistoryPoint>();
        Add(points, matchId, matchNo, captured, JcPlayTypes.Jq, JcPlayDomain.Jq, 1.254m,
            new Dictionary<string, decimal> { ["2"] = 4.50m });
        Add(points, matchId, matchNo, captured, JcPlayTypes.Bq, JcPlayDomain.Bq, 1.254m,
            new Dictionary<string, decimal> { ["3-1"] = 3.50m, ["0-1"] = 3.50m });
        Add(points, matchId, matchNo, captured, JcPlayTypes.Bf, JcPlayDomain.Bf, bfImpliedSum, null);
        Add(points, matchId, matchNo, captured, JcPlayTypes.Spf, JcPlayDomain.Spf, 1.139m, null);
        Add(points, matchId, matchNo, captured, JcPlayTypes.Nspf, JcPlayDomain.Nspf, 1.139m, null);
        return points;
    }

    /// <summary>
    /// 用产品同一条去水式预览比分 MarketPct 合计：round(100 ÷ 赔率 ÷ 固定水位, 3)。
    /// 固定水位读 MilkPickEngine.StandardOverRound，不在这里另写。
    /// </summary>
    public static decimal PreviewBfMarketSum(decimal impliedSum)
    {
        var over = MilkPickEngine.StandardOverRound(JcPlayTypes.Bf);
        decimal sum = 0;
        var n = 0;
        foreach (var point in Book(NormalMatch, "周一001", DateTime.MinValue, impliedSum))
        {
            if (point.PlayType != JcPlayTypes.Bf) continue;
            n++;
            if (point.Odds <= 1m) continue;
            sum += Math.Round(100m / point.Odds / over, 3);
        }
        if (n != JcPlayDomain.Bf.Count)
            throw new InvalidOperationException("比分合成档数是 " + n);
        return sum;
    }

    private static void Add(
        List<JcOddsHistoryPoint> points, long matchId, string matchNo, DateTime captured,
        string play, IReadOnlyList<string> codes, decimal over, Dictionary<string, decimal>? pinned)
    {
        pinned ??= new Dictionary<string, decimal>();
        var rest = codes.Where(c => !pinned.ContainsKey(c)).ToList();
        var share = (over - pinned.Values.Sum(odds => 1m / odds)) / rest.Count;
        if (share <= 0) throw new InvalidOperationException(play + " 合成水位没有剩余。");
        foreach (var code in codes)
        {
            var name = code.Length <= 32 ? code : code[..32];
            points.Add(new JcOddsHistoryPoint
            {
                MatchId = matchId,
                MatchNo = matchNo,
                PlayType = play,
                OptionCode = code,
                OptionName = name,
                Odds = decimal.Round(pinned.TryGetValue(code, out var fixedOdds) ? fixedOdds : 1m / share, 3),
                CapturedAt = captured
            });
        }
    }

    private static bool Distort(MilkBuildResult build, long matchId, bool ratio)
    {
        var rows = build.ProbSnapshots.Where(r => r.MatchId == matchId).ToList();
        if (rows.Count == 0) return false;
        foreach (var row in rows)
        {
            if (ratio)
            {
                if (row.MarketPct is > 0)
                    row.ModelPctPure = row.MarketPct.Value / 100m;
            }
            else if (row.ModelPctPure is not null)
            {
                row.ModelPctPure /= 2m;
                if (row.BlendedPct is not null) row.BlendedPct /= 2m;
            }
        }
        return true;
    }

    private static decimal SumMarket(MilkBuildResult build, long matchId, string play)
        => build.ProbSnapshots
            .Where(r => r.MatchId == matchId && r.PlayType == play && r.MarketPct is not null)
            .Sum(r => r.MarketPct!.Value);

    private sealed class ScaleSeen
    {
        public int Rows { get; set; }
        public int PureRows { get; set; }
        public int BlendRows { get; set; }
        public decimal Market { get; set; }
        public decimal Pure { get; set; }
        public decimal Blend { get; set; }
    }

    private static ScaleSeen ReadScale(MilkBuildResult build, long matchId, string play)
    {
        var rows = build.ProbSnapshots.Where(r => r.MatchId == matchId && r.PlayType == play).ToList();
        return new ScaleSeen
        {
            Rows = rows.Count,
            PureRows = rows.Count(r => r.ModelPctPure is not null),
            BlendRows = rows.Count(r => r.BlendedPct is not null),
            Market = rows.Where(r => r.MarketPct is not null).Sum(r => r.MarketPct!.Value),
            Pure = rows.Where(r => r.ModelPctPure is not null).Sum(r => r.ModelPctPure!.Value),
            Blend = rows.Where(r => r.BlendedPct is not null).Sum(r => r.BlendedPct!.Value)
        };
    }

    private static async Task<bool> OfficialFaceMatches(
        SqlConnection conn, Slate slate, string snapshot, string runId)
    {
        var path = Path.Combine(snapshot, slate.Sales.ToString("yyyy-MM-dd"), runId, "official.json");
        if (!File.Exists(path))
        {
            Console.Error.WriteLine("没有 official.json：" + path);
            return false;
        }
        var repo = new MilkPickRepository(new SqlConnectionFactory(conn.ConnectionString));
        var stored = await repo.GetOfficialFaceAsync(slate.Sales, runId);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var picks = doc.RootElement.GetProperty("picks").EnumerateArray().ToList();
        if (picks.Count != stored.Count)
        {
            Console.Error.WriteLine($"official.json {picks.Count} 行，该 RunId 库内 {stored.Count} 行。");
            return false;
        }
        var byKey = new Dictionary<string, MilkPick>(StringComparer.Ordinal);
        foreach (var row in stored)
        {
            var key = row.MatchId + "|" + row.PlayType + "|" + row.OptionCode;
            if (!byKey.TryAdd(key, row))
            {
                Console.Error.WriteLine("库内票面键重复：" + key);
                return false;
            }
        }
        foreach (var pick in picks)
        {
            var key = pick.GetProperty("matchId").GetInt64()
                + "|" + pick.GetProperty("playType").GetString()
                + "|" + pick.GetProperty("optionCode").GetString();
            if (!byKey.TryGetValue(key, out var row))
            {
                Console.Error.WriteLine("official.json 有库内没有的票：" + key);
                return false;
            }
            var odds = pick.GetProperty("odds").GetDecimal();
            if (odds != row.Odds)
            {
                Console.Error.WriteLine(
                    key + " 赔率 official=" + odds.ToString("G29", CultureInfo.InvariantCulture)
                    + " db=" + row.Odds.ToString("G29", CultureInfo.InvariantCulture));
                return false;
            }
            if (!Same(pick, "matchNo", row.MatchNo)
                || !Same(pick, "homeTeam", row.HomeTeam)
                || !Same(pick, "awayTeam", row.AwayTeam)
                || !Same(pick, "playType", row.PlayType)
                || !Same(pick, "optionCode", row.OptionCode)
                || !Same(pick, "optionName", row.OptionName))
            {
                Console.Error.WriteLine("票面字段与库不一致：" + key);
                return false;
            }
            if (pick.GetProperty("pickDate").GetString() != slate.Sales.ToString("yyyy-MM-dd")
                || pick.GetProperty("runId").GetString() != runId
                || pick.GetProperty("status").GetString() != "published")
            {
                Console.Error.WriteLine("票面日期、轮次或状态与该成功轮不一致：" + key);
                return false;
            }
        }
        Console.WriteLine("STEP official face=" + stored.Count + " run=" + runId);
        return true;
    }

    private static bool Same(JsonElement pick, string name, string? stored)
    {
        var text = pick.GetProperty(name).ValueKind == JsonValueKind.Null
            ? null
            : pick.GetProperty(name).GetString();
        return string.Equals(text, stored, StringComparison.Ordinal);
    }

    private static async Task InsertEvidenceAsync(SqlConnection conn, DateTime sales)
    {
        await conn.ExecuteAsync(
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.FbMilkRun WHERE RunId=N'savechain-failed-round')
            INSERT INTO dbo.FbMilkRun
                (RunId, RunDate, StartedAt, Status, FailReason)
            VALUES (N'savechain-failed-round', @d, '2026-01-01', 'failed', N'验收证据：失败轮');
            IF NOT EXISTS (SELECT 1 FROM dbo.FbMilkRun WHERE RunId=N'savechain-wrong-date')
            INSERT INTO dbo.FbMilkRun
                (RunId, RunDate, StartedAt, Status)
            VALUES (N'savechain-wrong-date', @other, '2026-01-02', 'success');
            IF NOT EXISTS (SELECT 1 FROM dbo.FbMilkRunDate WHERE RunId=N'savechain-wrong-date')
            INSERT INTO dbo.FbMilkRunDate (RunId, SalesDate, PickCount)
            VALUES (N'savechain-wrong-date', @other, 1);
            """,
            new { d = sales.Date, other = sales.Date.AddDays(-7) });
        await InsertPick(conn, sales, LegacyMatch, null, "遗留001");
        await InsertPick(conn, sales, FailedMatch, "savechain-failed-round", "失败001");
        await InsertPick(conn, sales, WrongDateMatch, "savechain-wrong-date", "错日001");
        Console.WriteLine("STEP evidence legacy/failed/wrong-date kept");
    }

    private static async Task InsertPick(SqlConnection conn, DateTime sales, long matchId, string? runId, string matchNo)
    {
        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.FbMilkPick WHERE MatchId=@id", new { id = matchId });
        if (exists > 0) return;
        await conn.ExecuteAsync(
            """
            INSERT INTO dbo.FbMilkPick
                (PickDate, MatchId, MatchNo, HomeTeam, AwayTeam, PlayType, OptionCode, OptionName, Odds, RunId)
            VALUES (@d, @id, @no, N'证据主', N'证据客', 'BF', '1:0', N'1:0', 5.50, @run)
            """,
            new { d = sales.Date, id = matchId, no = matchNo, run = runId });
    }

    private static async Task<string[]> BoardKeys(SqlConnection conn, DateTime sales)
    {
        var repo = new MilkPickRepository(new SqlConnectionFactory(conn.ConnectionString));
        var rows = await repo.GetDayAsync(sales);
        return rows
            .Select(r => r.MatchId + "|" + r.PlayType + "|" + r.OptionCode)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();
    }

    private static async Task<HashSet<long>> BoardMatchIds(SqlConnection conn, DateTime sales)
    {
        var repo = new MilkPickRepository(new SqlConnectionFactory(conn.ConnectionString));
        var rows = await repo.GetDayAsync(sales);
        return rows.Select(r => r.MatchId).ToHashSet();
    }

    private static string[]? ReadOfficial(string snapshot, DateTime sales, string runId)
    {
        var path = Path.Combine(snapshot, sales.ToString("yyyy-MM-dd"), runId, "official.json");
        if (!File.Exists(path))
        {
            Console.Error.WriteLine("没有 official.json：" + path);
            return null;
        }
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var rows = doc.RootElement.GetProperty("picks").EnumerateArray()
            .Select(p => p.GetProperty("matchId").GetInt64()
                + "|" + p.GetProperty("playType").GetString()
                + "|" + p.GetProperty("optionCode").GetString())
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();
        return rows;
    }

    private static bool ManifestUnrefreshed(string snapshot, DateTime sales, string? runId)
    {
        if (string.IsNullOrWhiteSpace(runId)) return false;
        var dir = Path.Combine(snapshot, sales.ToString("yyyy-MM-dd"), runId);
        if (File.Exists(Path.Combine(dir, "official.json")))
        {
            Console.Error.WriteLine("未发布轮写出了 official.json。");
            return false;
        }
        var path = Path.Combine(dir, "manifest.json");
        if (!File.Exists(path))
        {
            Console.Error.WriteLine("没有未刷新清单：" + path);
            return false;
        }
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var status = doc.RootElement.GetProperty("status").GetString();
        if (status != "未刷新")
        {
            Console.Error.WriteLine("清单状态=" + status);
            return false;
        }
        Console.WriteLine("STEP manifest 未刷新 run=" + runId);
        return true;
    }

    private static async Task<bool> IsSuccess(SqlConnection conn, string? runId)
    {
        var status = await conn.ExecuteScalarAsync<string>(
            "SELECT Status FROM dbo.FbMilkRun WHERE RunId=@run", new { run = runId });
        return status == "success";
    }

    /// <summary>
    /// 调用产品自己的补列和建表。不写注单，不删除已有行。
    /// GetDay / GetGate 只读。空存档在建表之后直接返回，不进入删除。
    /// </summary>
    private static async Task ApplyProductSelfHealAsync(string connection)
    {
        var factory = new SqlConnectionFactory(connection);
        var repo = new MilkPickRepository(factory);
        var day = new DateTime(2000, 1, 1);
        await repo.GetDayAsync(day);
        await repo.GetGateAsync(day);
        await repo.EnsureCounterCandidateTableAsync();
        await repo.SaveProbSnapshotsAsync(day, Array.Empty<MilkProbSnapshot>());
    }

    private static async Task<(string Server, string Database)> ReadLiveAsync(string connection)
    {
        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        var row = await conn.QuerySingleAsync<(string Server, string Database)>(LiveIdentitySql);
        return row;
    }

    internal static async Task ExecuteScriptAsync(string connection, string path)
    {
        var sql = await File.ReadAllTextAsync(path);
        await using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        foreach (var batch in RecommendationSchema.SplitBatches(sql))
        {
            RecommendationSchema.RejectDatabaseSwitch(batch, Path.GetFileName(path));
            await using var cmd = new SqlCommand(batch, conn) { CommandTimeout = 120 };
            await cmd.ExecuteNonQueryAsync();
        }
    }

    internal static string SchemaDir()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "schema");
        if (!Directory.Exists(dir))
            throw new InvalidOperationException("找不到 schema 目录：" + dir);
        return dir;
    }

    internal sealed record Slate(string Prefix, DateTime Kick, DateTime Sales)
    {
        public string Number(long matchId)
            => Prefix + (matchId - NormalMatch + 1).ToString("000", CultureInfo.InvariantCulture);
    }
}
