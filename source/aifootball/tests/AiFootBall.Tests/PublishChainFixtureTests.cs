using System.Net.Http;
using AiFootBall.Core.Models;
using AiFootBall.Data;
using AiFootBall.Sources;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// RecommendAllAndSaveAsync / SaveMilkForFixtureAsync / HTTP 读榜。
/// 采集、源站、时钟都注入。不连生产库，不访问源站。
/// 同槽 20 分钟重试不在作业线程空等。本类不注入持久化存储，仍核对进程内字典的原规则。
/// 生产 API 注入数据库存储；数据库不可用时不回退到这个字典。
/// </summary>
public class PublishChainFixtureTests
{
    private sealed class BoomHandler : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("不得访问源站 " + request.RequestUri);
        }
    }

    private sealed class Row
    {
        public DateTime Day { get; init; }
        public string? RunId { get; init; }
        public long MatchId { get; init; }
        public string OptionCode { get; init; } = "";
    }

    private sealed class Run
    {
        public DateTime Day { get; init; }
        public string RunId { get; init; } = "";
        public string Status { get; init; } = "";
        public DateTime Started { get; init; }
    }

    private sealed class Board
    {
        public List<Row> Rows { get; } = new();
        public List<Run> Runs { get; } = new();

        public string? LatestSuccess(DateTime day) => Runs
            .Where(r => r.Day == day.Date && r.Status == "success")
            .OrderByDescending(r => r.Started)
            .ThenByDescending(r => r.RunId, StringComparer.Ordinal)
            .Select(r => r.RunId)
            .FirstOrDefault();

        public List<Row> Visible(DateTime day)
        {
            var run = LatestSuccess(day);
            return Rows.Where(r => r.Day == day.Date && MilkOfficialRows.OnBoard(r.RunId, run)).ToList();
        }
    }

    private static RecommendationService NewService(out BoomHandler boom)
    {
        boom = new BoomHandler();
        var http = new HttpClient(boom);
        var factory = new SqlConnectionFactory(
            "Server=(localdb)\\none;Database=AiFootBall_ChainProbe_DO_NOT_CONNECT;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=1");
        MilkSlotRetryStore.Reset();
        var hooks = new RecommendSaveHooks { SuppressLegacyDatabaseWrites = true };
        var svc = new RecommendationService(
            new BettingCardSource(http),
            new BettingRepository(factory),
            new JcOddsRepository(factory),
            hooks: hooks)
        {
            HonorSlotRetry = true,
            JcBoardSource = _ => Task.FromResult(new List<MatchRecommendation>())
        };
        return svc;
    }

    private static MilkGateProbe AllowProbe(DateTime cap)
        => new()
        {
            ReadCapture = _ => Task.FromResult<(DateTime?, bool, string?)>((cap, true, null)),
            FetchJc = _ => throw new InvalidOperationException("当日 cap 不得再打源站"),
            ReadSync = _ => Task.FromResult<(CardsSyncRec?, DateTime?, string?)>((
                new CardsSyncRec
                {
                    TaskName = "job:cards-daily",
                    FinishedAt = cap,
                    RowsAffected = 2,
                    Message = "jc ok"
                },
                null,
                null))
        };

    private static async Task<string> HttpGet(Board board, string path)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = "AiFootBall.PublishChainFixture",
            Args = Array.Empty<string>()
        });
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        app.MapGet("/api/milk/picks", (string date) =>
        {
            var d = DateTime.Parse(date);
            var run = board.LatestSuccess(d);
            return Results.Ok(board.Visible(d).Select(r => new
            {
                matchId = r.MatchId,
                optionCode = r.OptionCode,
                runId = r.RunId,
                official = MilkOfficialRows.IsOfficialTicket(r.RunId, run is null ? null : "success")
            }));
        });
        app.MapGet("/api/milk/options", (string date) =>
        {
            var d = DateTime.Parse(date);
            var map = board.Visible(d)
                .GroupBy(r => r.MatchId)
                .ToDictionary(g => g.Key.ToString(), g => g.Select(r => r.OptionCode).ToList());
            return Results.Ok(map);
        });
        await app.StartAsync();
        try
        {
            return await app.GetTestClient().GetStringAsync(path);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static MilkProbSnapshot Snap(long match, decimal pure, decimal blend, decimal market)
        => new()
        {
            MatchId = match,
            PlayType = "BF",
            OptionCode = "1:0",
            ModelPctPure = pure,
            BlendedPct = blend,
            MarketPct = market
        };

    private static MilkPick Pick(long match, string code)
        => new()
        {
            MatchId = match,
            MatchNo = "周二00" + match,
            PlayType = "BF",
            OptionCode = code,
            OptionName = code,
            Odds = 5.7m
        };

    private static MilkSaveOutcome ApplySave(Board board, DateTime day, string runId, MilkBuildResult build, string snapRoot)
    {
        var originals = build.Picks.ToList();
        var q = MilkRoundQuarantine.Apply(build);
        if (q.NoPublishable || q.RunFatal)
        {
            foreach (var p in originals)
            {
                board.Rows.Add(new Row
                {
                    Day = day, RunId = runId, MatchId = p.MatchId ?? 0, OptionCode = p.OptionCode
                });
            }
            board.Runs.Add(new Run { Day = day, RunId = runId, Status = "failed", Started = day.AddHours(9) });
            var reason = q.NoPublishable
                ? "本轮未刷新：单场隔离后没有可发布场次"
                : (string.IsNullOrWhiteSpace(q.FatalDetail) ? "本轮未刷新：账本级核对失败" : q.FatalDetail);
            var failed = MilkSaveOutcome.Fail(reason, runId, "rewrite", originals.Count)
                .WithTally(originals.Count, 0, q.Dropped, originals.Count);
            MilkOfficialSnapshot.WriteUnrefreshed(
                snapRoot, day, runId, reason, failed.Written, failed.Voided, failed.Skipped, failed.Unused);
            return failed;
        }

        board.Runs.Add(new Run { Day = day, RunId = runId, Status = "success", Started = day.AddHours(9) });
        foreach (var p in build.Picks)
        {
            board.Rows.Add(new Row
            {
                Day = day, RunId = runId, MatchId = p.MatchId ?? 0, OptionCode = p.OptionCode
            });
        }
        MilkOfficialSnapshot.WritePublished(snapRoot, day, runId, build.Picks);
        return MilkSaveOutcome.Ok(runId, "已发布", day.AddHours(9), build.Picks.Count)
            .WithTally(build.Picks.Count, 0, q.Dropped, 0);
    }

    [Fact]
    public async Task No_Success_Http_Board_Is_Empty_Including_Legacy_And_Failed()
    {
        var day = new DateTime(2026, 11, 17);
        var board = new Board();
        board.Rows.Add(new Row { Day = day, RunId = null, MatchId = 1, OptionCode = "LEGACY" });
        board.Rows.Add(new Row { Day = day, RunId = "20261117T114017-209f57", MatchId = 2, OptionCode = "FAIL9" });
        board.Runs.Add(new Run
        {
            Day = day, RunId = "20261117T114017-209f57", Status = "failed", Started = day.AddHours(11)
        });

        Assert.DoesNotContain("RunId IS NULL", MilkOfficialReadSql.BoardDayWhere);
        Assert.Contains("@run IS NOT NULL AND RunId=@run", MilkOfficialReadSql.BoardDayWhere);
        Assert.DoesNotContain("RunId IS NULL", MilkOfficialReadSql.LatestSuccessOnly);

        var picks = await HttpGet(board, "/api/milk/picks?date=2026-11-17");
        var options = await HttpGet(board, "/api/milk/options?date=2026-11-17");
        Assert.Equal("[]", picks.Trim());
        Assert.DoesNotContain("LEGACY", picks);
        Assert.DoesNotContain("FAIL9", picks);
        Assert.Equal("{}", options.Trim());
        Assert.True(MilkOfficialRows.IsLegacyNonOfficial(null));
        Assert.False(MilkOfficialRows.IsOfficialTicket(null, null));
    }

    [Fact]
    public async Task Success_Http_Board_And_Options_Are_Only_That_Run()
    {
        var day = new DateTime(2026, 11, 17);
        var success = "20261117T204019-35458e";
        var board = new Board();
        board.Rows.Add(new Row { Day = day, RunId = null, MatchId = 1, OptionCode = "LEGACY" });
        board.Rows.Add(new Row { Day = day, RunId = "20261117T114017-209f57", MatchId = 2, OptionCode = "FAIL9" });
        board.Rows.Add(new Row { Day = day, RunId = success, MatchId = 3, OptionCode = "OK1" });
        board.Runs.Add(new Run { Day = day, RunId = "20261117T114017-209f57", Status = "failed", Started = day.AddHours(11) });
        board.Runs.Add(new Run { Day = day, RunId = success, Status = "success", Started = day.AddHours(20) });

        var picks = await HttpGet(board, "/api/milk/picks?date=2026-11-17");
        var options = await HttpGet(board, "/api/milk/options?date=2026-11-17");
        Assert.Contains("OK1", picks);
        Assert.Contains(success, picks);
        Assert.DoesNotContain("LEGACY", picks);
        Assert.DoesNotContain("FAIL9", picks);
        Assert.Contains("OK1", options);
        Assert.DoesNotContain("LEGACY", options);
        Assert.DoesNotContain("FAIL9", options);
    }

    [Fact]
    public async Task One_Bad_Match_Publishes_The_Rest_MarketPct_Does_Not_Block()
    {
        var day = new DateTime(2026, 11, 17);
        var root = Path.Combine(Path.GetTempPath(), "aifb-chain-" + Guid.NewGuid().ToString("N"));
        var board = new Board();
        var build = new MilkBuildResult
        {
            Picks =
            {
                Pick(1, "BADPURE"),
                Pick(3, "BADUNIT"),
                Pick(2, "GOOD")
            },
            ProbSnapshots =
            {
                Snap(1, 80, 80, 80),
                Snap(3, 10, 10, 100),
                Snap(2, 100, 100, 103.5m)
            }
        };
        var svc = NewService(out var boom);
        svc.Clock = () => day.AddHours(11).AddMinutes(40);
        svc.GateProbe = AllowProbe(day.AddHours(11).AddMinutes(30));
        svc.SaveMilkSubstitute = (_, _) => Task.FromResult(ApplySave(board, day, "run-ok", build, root));

        var save = await svc.RecommendAllAndSaveAsync();
        Assert.True(save.Published);
        Assert.Equal(0, boom.Calls);
        Assert.Equal("run-ok", save.RunId);
        Assert.Equal(1, save.Written);
        Assert.Equal(2, save.Skipped);

        var note = MilkJobEndNote.Format(
            save.Published, save.RunId, save.Written, save.Voided, save.Skipped, save.Unused,
            "无", "jc 0", 0);
        Assert.Contains("RunId=run-ok", note);
        Assert.Contains("写入 1", note);
        Assert.Contains("跳过 2", note);
        Assert.Contains("不影响大奶", note);

        var official = File.ReadAllText(Directory.GetFiles(root, "official.json", SearchOption.AllDirectories).Single());
        Assert.Contains("GOOD", official);
        Assert.DoesNotContain("BADPURE", official);
        Assert.DoesNotContain("BADUNIT", official);

        var picks = await HttpGet(board, "/api/milk/picks?date=2026-11-17");
        var options = await HttpGet(board, "/api/milk/options?date=2026-11-17");
        Assert.Contains("GOOD", picks);
        Assert.DoesNotContain("BADPURE", picks);
        Assert.DoesNotContain("BADUNIT", options);
    }

    [Fact]
    public async Task Nothing_Left_Does_Not_Publish_Or_Clear_Previous_Success()
    {
        var day = new DateTime(2026, 11, 17);
        var root = Path.Combine(Path.GetTempPath(), "aifb-chain-" + Guid.NewGuid().ToString("N"));
        var board = new Board();
        board.Runs.Add(new Run { Day = day, RunId = "prev-ok", Status = "success", Started = day.AddHours(8) });
        board.Rows.Add(new Row { Day = day, RunId = "prev-ok", MatchId = 7, OptionCode = "KEEP" });
        var build = new MilkBuildResult
        {
            Picks = { Pick(1, "BAD1"), Pick(2, "BAD2") },
            ProbSnapshots = { Snap(1, 80, 80, 80), Snap(2, 10, 10, 100) }
        };
        var svc = NewService(out var boom);
        svc.SaveMilkSubstitute = (_, _) => Task.FromResult(ApplySave(board, day, "run-fail", build, root));

        var outcome = await svc.SaveMilkForFixtureAsync(null);
        Assert.False(outcome.Published);
        Assert.Equal(0, boom.Calls);
        Assert.Contains("本轮未刷新：单场隔离后没有可发布场次", outcome.Reason);

        var note = MilkJobEndNote.Format(
            false, outcome.RunId, outcome.Written, outcome.Voided, outcome.Skipped, outcome.Unused,
            outcome.Reason, "jc 0", 0);
        Assert.StartsWith("本轮未刷新", note);
        Assert.Contains("RunId=run-fail", note);
        Assert.Contains("未采用 2", note);

        var manifestPath = Directory.GetFiles(root, "manifest.json", SearchOption.AllDirectories).Single();
        var manifest = File.ReadAllText(manifestPath);
        Assert.Contains("未刷新", manifest);
        Assert.DoesNotContain("optionCode", manifest);
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(manifestPath)!, "official.json")));

        var picks = await HttpGet(board, "/api/milk/picks?date=2026-11-17");
        Assert.Contains("KEEP", picks);
        Assert.Contains("prev-ok", picks);
        Assert.DoesNotContain("BAD1", picks);
        Assert.DoesNotContain("BAD2", picks);
    }

    [Fact]
    public async Task Before_Open_Cross_Day_Alerts_And_Does_Not_Fetch()
    {
        var root = Path.Combine(Path.GetTempPath(), "aifb-chain-" + Guid.NewGuid().ToString("N"));
        var yesterday = new DateTime(2026, 11, 16, 20, 30, 19);
        var fetches = 0;
        var svc = NewService(out var boom);
        svc.Clock = () => new DateTime(2026, 11, 17, 8, 40, 0);
        svc.SnapshotRoot = root;
        svc.GateProbe = new MilkGateProbe
        {
            ReadCapture = _ => Task.FromResult<(DateTime?, bool, string?)>((yesterday, false, null)),
            FetchJc = _ => { fetches++; return Task.FromResult(BoardFetchResult.NoSale("jc=0")); },
            UpsertJc = (_, _) => throw new InvalidOperationException("开售前不得写 cap"),
            ReadSync = _ => Task.FromResult<(CardsSyncRec?, DateTime?, string?)>((null, null, null))
        };
        svc.SaveMilkSubstitute = (_, _) => throw new InvalidOperationException("不得保存");

        var save = await svc.RecommendAllAndSaveAsync();
        Assert.False(save.Published);
        Assert.Contains("本轮未刷新：开售前无竞彩批次", save.Message);
        Assert.Equal(0, fetches);
        Assert.Equal(0, boom.Calls);
        var manifest = File.ReadAllText(Directory.GetFiles(root, "manifest.json", SearchOption.AllDirectories).Single());
        Assert.Contains("未刷新", manifest);
        Assert.DoesNotContain("optionCode", manifest);
    }

    [Fact]
    public async Task After_Open_Recapture_Writes_Today_Or_Alerts_Without_Source_Site()
    {
        var yesterday = new DateTime(2026, 11, 16, 20, 30, 19);
        var writtenAt = new DateTime(2026, 11, 17, 9, 20, 0);
        DateTime? cap = yesterday;
        var complete = false;
        var fetches = 0;
        var upserts = 0;
        var svc = NewService(out var boom);
        svc.Clock = () => writtenAt;
        svc.GateProbe = new MilkGateProbe
        {
            ReadCapture = _ => Task.FromResult<(DateTime?, bool, string?)>((cap, complete, null)),
            FetchJc = _ =>
            {
                fetches++;
                return Task.FromResult(BoardFetchResult.Ok(new[]
                {
                    new BettingCardRecord { Board = "jc", MatchNo = "周二001" }
                }));
            },
            UpsertJc = (rows, _) =>
            {
                upserts += rows.Count;
                cap = writtenAt;
                complete = true;
                return Task.CompletedTask;
            },
            ReadSync = _ => Task.FromResult<(CardsSyncRec?, DateTime?, string?)>((
                new CardsSyncRec
                {
                    TaskName = "job:cards-daily",
                    FinishedAt = writtenAt,
                    RowsAffected = 1,
                    Message = "jc ok"
                },
                null,
                null))
        };
        var saved = false;
        svc.SaveMilkSubstitute = (_, _) =>
        {
            saved = true;
            return Task.FromResult(MilkSaveOutcome.Ok("run-recap", "已发布", writtenAt, 1).WithTally(1, 0, 0, 0));
        };

        var save = await svc.RecommendAllAndSaveAsync();
        Assert.True(save.Published);
        Assert.Equal(1, fetches);
        Assert.Equal(1, upserts);
        Assert.True(saved);
        Assert.Equal(0, boom.Calls);

        cap = yesterday;
        complete = false;
        fetches = 0;
        upserts = 0;
        saved = false;
        svc.GateProbe = new MilkGateProbe
        {
            ReadCapture = _ => Task.FromResult<(DateTime?, bool, string?)>((cap, complete, null)),
            FetchJc = _ =>
            {
                fetches++;
                return Task.FromResult(BoardFetchResult.NoSale("jc=0"));
            },
            UpsertJc = (_, _) => { upserts++; return Task.CompletedTask; },
            ReadSync = _ => Task.FromResult<(CardsSyncRec?, DateTime?, string?)>((null, null, null))
        };
        var blocked = await svc.RecommendAllAndSaveAsync();
        Assert.False(blocked.Published);
        Assert.Contains("本轮未刷新：开售后仍无当日竞彩批次", blocked.Message);
        Assert.Equal(1, fetches);
        Assert.Equal(0, upserts);
        Assert.False(saved);
        Assert.Equal(0, boom.Calls);
    }

    [Fact]
    public async Task Retry_Waits_Without_Sleeping_Then_Stops()
    {
        // 同槽自动重试依赖同进程的下一次 RecommendAllAndSaveAsync，或 */10 的 T-60
        // （Retry 时即使 stale=0 也进入保存）。进程重启会丢失 MilkSlotRetryStore。
        // 原 cron 40 8,11,16,20 单独不能保证这次重试。这里用时钟推进，不空等 20 分钟。
        var t0 = new DateTime(2026, 11, 17, 16, 40, 0);
        var now = t0;
        var saves = 0;
        var svc = NewService(out var boom);
        svc.Clock = () => now;
        svc.GateProbe = AllowProbe(t0);
        svc.SaveMilkSubstitute = (_, _) =>
        {
            saves++;
            return Task.FromResult(MilkSaveOutcome.Fail("核对失败", "run-f", "rewrite", 9).WithTally(9, 0, 0, 9));
        };

        var first = await svc.RecommendAllAndSaveAsync();
        Assert.Equal("milk-failed", first.Outcome);
        Assert.Equal(1, saves);

        now = t0.AddMinutes(10);
        var wait = await svc.RecommendAllAndSaveAsync();
        Assert.Equal("unrefreshed", wait.Outcome);
        Assert.Contains("尚未满 20 分钟", wait.Message);
        Assert.Equal(1, saves);

        now = t0.AddMinutes(20);
        var retry = await svc.RecommendAllAndSaveAsync();
        Assert.Equal("milk-failed", retry.Outcome);
        Assert.Equal(2, saves);

        now = t0.AddMinutes(30);
        var stop = await svc.RecommendAllAndSaveAsync();
        Assert.Equal("unrefreshed", stop.Outcome);
        Assert.Contains("已重试一次", stop.Message);
        Assert.Equal(2, saves);
        Assert.Equal(0, boom.Calls);
    }
}
