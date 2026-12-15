using System.Net.Http.Json;
using System.Text.Json;
using AiFootBall.Api;
using AiFootBall.Core.Models;
using AiFootBall.Core.Options;
using AiFootBall.Data;
using AiFootBall.Sources;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>独立库 HTTP 测串行，避免与 SavedRealHttp / SqlStore 并行清库打架。</summary>
[CollectionDefinition("BdTicketDevHttp")]
public class BdTicketDevHttpCollection { }

/// <summary>
/// 真实 POST /api/bd/ticket-draft/save + GET saved：经 <see cref="BdTicketDraftEndpoints.Map"/>，
/// 与 Program 同码。只连 AiFootBall_BdTicketDev；不启调度、不听 5088、不连生产库。
/// 第4节当日真实串关正路 vs 第5节夹具输入必须分开记录。
/// </summary>
[Collection("BdTicketDevHttp")]
public class BdTicketDraftSaveRealHttpTests : IAsyncLifetime
{
    public const long PreservedTicketId = 27;
    public const long PreservedEvidenceId = 3;
    private const long FixtureMatchBase = 880100;

    private SqlConnectionFactory? _factory;
    private WebApplication? _app;
    private RecommendationService? _rec;
    private BdSpfPickService? _picks;
    private string _reason = "";
    private string? _t27PlanDate;
    private string? _t27Status;
    private string? _t27Pass;
    private int _t27Legs;
    private string? _e3Note;
    private DateTime? _e3SavedAt;
    private const long Preserved2099TicketId = 260;
    private string? _t260PlanDate;
    private string? _t260Pass;
    private string? _t260Status;
    private int _t260Legs;

    public async Task InitializeAsync()
    {
        try
        {
            _factory = new SqlConnectionFactory(DevCs());
            await BdTicketDraftDb.EnsureDatabaseAndSchemaAsync(_factory.ConnectionString);
            Assert.Equal(BdTicketDraftDb.DatabaseName, BdTicketDraftDb.CatalogOf(_factory));
            await using (var conn = await _factory.OpenAsync())
            {
                var db = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn, "SELECT DB_NAME()");
                Assert.Equal(BdTicketDraftDb.DatabaseName, db);
                await EnsureScoreTablesAsync(conn);
                await SnapshotPreserveAsync(conn);
            }

            // TicketId=27 的 PlanDate 必须不是今天，否则禁止写入 POST
            if (_t27PlanDate == DateTime.Today.ToString("yyyy-MM-dd"))
                throw new InvalidOperationException("preserved TicketId=27 PlanDate is today; refuse write tests");

            await CleanupFixtureAsync();
        }
        catch (Exception ex)
        {
            _factory = null;
            _reason = ex.GetType().Name + ": " + ex.Message;
        }
    }

    public async Task DisposeAsync()
    {
        try { await CleanupFixtureAsync(); } catch { /* best-effort */ }
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }
    }

    private void RequireDb()
    {
        if (_factory is null)
            throw new InvalidOperationException("BdTicketDev unavailable: " + _reason);
        Assert.Equal(BdTicketDraftDb.DatabaseName, BdTicketDraftDb.CatalogOf(_factory));
    }

    private static string DevCs()
    {
        var prodPath = Path.Combine(
            @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\deploy-package\app\api",
            "appsettings.json");
        var json = File.ReadAllText(prodPath);
        var full = System.Text.RegularExpressions.Regex.Match(json,
            @"""AiFootBall""\s*:\s*""([^""]+)""").Groups[1].Value;
        return new SqlConnectionStringBuilder(full)
        {
            InitialCatalog = BdTicketDraftDb.DatabaseName
        }.ConnectionString;
    }

    private async Task SnapshotPreserveAsync(SqlConnection conn)
    {
        var t = await Dapper.SqlMapper.QuerySingleOrDefaultAsync(conn,
            "SELECT PlanDate, Board, PassType, Status, LegCount FROM dbo.TicketPlan WHERE TicketId=@id",
            new { id = PreservedTicketId });
        Assert.NotNull(t);
        _t27PlanDate = ((DateTime)t.PlanDate).ToString("yyyy-MM-dd");
        _t27Pass = (string)t.PassType;
        _t27Status = (string)t.Status;
        _t27Legs = (int)t.LegCount;

        var e = await Dapper.SqlMapper.QuerySingleOrDefaultAsync(conn,
            "SELECT TicketId, PlanDate, Note, SavedAt FROM dbo.BdTicketDraftEvidence WHERE EvidenceId=@id",
            new { id = PreservedEvidenceId });
        Assert.NotNull(e);
        Assert.Equal(PreservedTicketId, (long)e.TicketId);
        _e3Note = (string)e.Note;
        _e3SavedAt = (DateTime)e.SavedAt;

        var t260 = await Dapper.SqlMapper.QuerySingleOrDefaultAsync(conn,
            "SELECT PlanDate, PassType, Status, LegCount FROM dbo.TicketPlan WHERE TicketId=@id",
            new { id = Preserved2099TicketId });
        Assert.NotNull(t260);
        _t260PlanDate = ((DateTime)t260.PlanDate).ToString("yyyy-MM-dd");
        _t260Pass = (string)t260.PassType;
        _t260Status = (string)t260.Status;
        _t260Legs = (int)t260.LegCount;
        Assert.Equal("2099-03-01", _t260PlanDate);
        Assert.Equal("13串1", _t260Pass);
        Assert.Equal("PENDING", _t260Status);
        Assert.Equal(13, _t260Legs);
    }

    private async Task AssertPreserveUnchangedAsync()
    {
        await using var conn = await _factory!.OpenAsync();
        var t = await Dapper.SqlMapper.QuerySingleAsync(conn,
            "SELECT PlanDate, PassType, Status, LegCount FROM dbo.TicketPlan WHERE TicketId=@id",
            new { id = PreservedTicketId });
        Assert.Equal(_t27PlanDate, ((DateTime)t.PlanDate).ToString("yyyy-MM-dd"));
        Assert.Equal(_t27Pass, (string)t.PassType);
        Assert.Equal(_t27Status, (string)t.Status);
        Assert.Equal(_t27Legs, (int)t.LegCount);
        var e = await Dapper.SqlMapper.QuerySingleAsync(conn,
            "SELECT TicketId, Note, SavedAt FROM dbo.BdTicketDraftEvidence WHERE EvidenceId=@id",
            new { id = PreservedEvidenceId });
        Assert.Equal(PreservedTicketId, (long)e.TicketId);
        Assert.Equal(_e3Note, (string)e.Note);
        Assert.Equal(_e3SavedAt, (DateTime)e.SavedAt);

        var t260 = await Dapper.SqlMapper.QuerySingleAsync(conn,
            "SELECT PlanDate, PassType, Status, LegCount FROM dbo.TicketPlan WHERE TicketId=@id",
            new { id = Preserved2099TicketId });
        Assert.Equal(_t260PlanDate, ((DateTime)t260.PlanDate).ToString("yyyy-MM-dd"));
        Assert.Equal(_t260Pass, (string)t260.PassType);
        Assert.Equal(_t260Status, (string)t260.Status);
        Assert.Equal(_t260Legs, (int)t260.LegCount);
    }

    private static async Task EnsureScoreTablesAsync(SqlConnection conn)
    {
        await Dapper.SqlMapper.ExecuteAsync(conn, @"
IF OBJECT_ID(N'dbo.BettingCard', N'U') IS NULL
CREATE TABLE dbo.BettingCard (
  CardId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
  Board varchar(10) NOT NULL,
  Expect nvarchar(20) NULL,
  MatchNo nvarchar(20) NOT NULL,
  MatchId bigint NULL,
  LeagueName nvarchar(100) NULL,
  HomeTeam nvarchar(100) NULL,
  AwayTeam nvarchar(100) NULL,
  MatchTime datetime2(0) NULL,
  Handicap decimal(4,2) NULL,
  SpfHome decimal(8,3) NULL,
  SpfDraw decimal(8,3) NULL,
  SpfAway decimal(8,3) NULL,
  IsSingle bit NOT NULL CONSTRAINT DF_BdDev_CardSingle DEFAULT 0,
  CapturedAt datetime2(0) NOT NULL
);
IF OBJECT_ID(N'dbo.FbOdds', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbOdds', N'OddsId') IS NULL
  DROP TABLE dbo.FbOdds;
IF OBJECT_ID(N'dbo.FbOdds', N'U') IS NULL
CREATE TABLE dbo.FbOdds (
  OddsId bigint IDENTITY(1,1) NOT NULL,
  MatchId bigint NOT NULL,
  OddsType varchar(8) NOT NULL,
  CompanyId int NOT NULL,
  IsOpening bit NOT NULL,
  HomeWin decimal(8,3) NULL,
  Draw decimal(8,3) NULL,
  AwayWin decimal(8,3) NULL,
  TotalLine decimal(4,2) NULL,
  Handicap decimal(4,2) NULL,
  CapturedAt datetime2(0) NOT NULL,
  CONSTRAINT PK_BdDev_FbOdds PRIMARY KEY (OddsId)
);
IF OBJECT_ID(N'dbo.FbOddsHistory', N'U') IS NULL
CREATE TABLE dbo.FbOddsHistory (
  MatchId bigint NOT NULL,
  OddsType varchar(8) NOT NULL,
  CompanyId int NOT NULL,
  IsOpening bit NOT NULL,
  HomeWin decimal(8,3) NULL,
  Draw decimal(8,3) NULL,
  AwayWin decimal(8,3) NULL,
  CapturedAt datetime2(0) NOT NULL
);
IF OBJECT_ID(N'dbo.FbExchange', N'U') IS NULL
CREATE TABLE dbo.FbExchange (
  MatchId bigint NOT NULL,
  RatioHome decimal(8,3) NULL,
  RatioDraw decimal(8,3) NULL,
  RatioAway decimal(8,3) NULL,
  PnlIdxHome decimal(8,3) NULL,
  PnlIdxAway decimal(8,3) NULL,
  CapturedAt datetime2(0) NOT NULL
);
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NULL
CREATE TABLE dbo.FbMatch (
  MatchId bigint NOT NULL PRIMARY KEY,
  MatchTime datetime2(0) NULL,
  LeagueName nvarchar(100) NULL,
  HomeTeamName nvarchar(100) NULL,
  AwayTeamName nvarchar(100) NULL,
  HomeTeamId int NULL,
  AwayTeamId int NULL,
  HomeScore int NULL,
  AwayScore int NULL,
  HalfHomeScore int NULL,
  HalfAwayScore int NULL,
  ResultSpf char(1) NULL,
  Status int NULL
);
IF COL_LENGTH(N'dbo.FbMatch', N'ResultSpf') IS NULL ALTER TABLE dbo.FbMatch ADD ResultSpf char(1) NULL;
IF COL_LENGTH(N'dbo.FbMatch', N'HomeTeamId') IS NULL ALTER TABLE dbo.FbMatch ADD HomeTeamId int NULL;
IF COL_LENGTH(N'dbo.FbMatch', N'AwayTeamId') IS NULL ALTER TABLE dbo.FbMatch ADD AwayTeamId int NULL;
IF COL_LENGTH(N'dbo.FbMatch', N'HalfHomeScore') IS NULL ALTER TABLE dbo.FbMatch ADD HalfHomeScore int NULL;
IF COL_LENGTH(N'dbo.FbMatch', N'HalfAwayScore') IS NULL ALTER TABLE dbo.FbMatch ADD HalfAwayScore int NULL;");
    }

    private async Task CleanupFixtureAsync()
    {
        if (_factory is null) return;
        await using var conn = await _factory.OpenAsync();
        // 只清夹具 MatchId 段，以及「腿全在夹具 MatchId 段」的当日草稿/证据。
        // 不删当日源站真实保存票；不碰 TicketId=27 / EvidenceId=3 / TicketId=260 / VOID 行。
        await Dapper.SqlMapper.ExecuteAsync(conn, @"
DECLARE @fix TABLE (TicketId bigint PRIMARY KEY);
INSERT INTO @fix(TicketId)
SELECT DISTINCT p.TicketId
  FROM dbo.TicketPlan p
 WHERE p.PlanDate = CAST(GETDATE() AS date)
   AND p.TicketId <> @tid
   AND p.Status <> N'VOID'
   AND EXISTS (
         SELECT 1 FROM dbo.TicketPlanLine l
          WHERE l.TicketId = p.TicketId
            AND l.MatchId >= @lo AND l.MatchId < @hi)
   AND NOT EXISTS (
         SELECT 1 FROM dbo.TicketPlanLine l
          WHERE l.TicketId = p.TicketId
            AND (l.MatchId IS NULL OR l.MatchId < @lo OR l.MatchId >= @hi));

DELETE FROM dbo.BdTicketDraftEvidence
 WHERE EvidenceId <> @eid
   AND PlanDate = CAST(GETDATE() AS date)
   AND TicketId IN (SELECT TicketId FROM @fix);
DELETE FROM dbo.TicketPlanLine WHERE TicketId IN (SELECT TicketId FROM @fix);
DELETE FROM dbo.TicketPlan WHERE TicketId IN (SELECT TicketId FROM @fix);

DELETE FROM dbo.BettingCard WHERE MatchId >= @lo AND MatchId < @hi;
DELETE FROM dbo.FbOdds WHERE MatchId >= @lo AND MatchId < @hi;
DELETE FROM dbo.FbOddsHistory WHERE MatchId >= @lo AND MatchId < @hi;
DELETE FROM dbo.FbExchange WHERE MatchId >= @lo AND MatchId < @hi;
DELETE FROM dbo.FbMatch WHERE MatchId >= @lo AND MatchId < @hi;",
            new
            {
                eid = PreservedEvidenceId,
                tid = PreservedTicketId,
                lo = FixtureMatchBase,
                hi = FixtureMatchBase + 1000
            });
    }

    private async Task SeedCardsAsync(int count, bool withOdds = true)
    {
        await using var conn = await _factory!.OpenAsync();
        var cap = DateTime.Now;
        var kick = DateTime.Today.AddHours(20);
        if (kick <= DateTime.Now)
            kick = DateTime.Now.AddHours(3);
        for (var i = 0; i < count; i++)
        {
            var mid = FixtureMatchBase + i;
            var league = "测联" + (i / 3); // 每联赛最多 3
            await Dapper.SqlMapper.ExecuteAsync(conn, @"
INSERT INTO dbo.BettingCard(Board,Expect,MatchNo,MatchId,LeagueName,HomeTeam,AwayTeam,MatchTime,Handicap,SpfHome,SpfDraw,SpfAway,IsSingle,CapturedAt)
VALUES ('bd',@exp,@no,@mid,@lg,@h,@a,@mt,-0.50,1.85,3.40,4.20,0,@cap);",
                new
                {
                    exp = DateTime.Today.ToString("yyyyMMdd"),
                    no = (i + 1).ToString("000"),
                    mid,
                    lg = league,
                    h = "主" + mid,
                    a = "客" + mid,
                    mt = kick,
                    cap
                });
            // GetClosingEuAsync JOIN FbMatch：开赛前 CapturedAt 才认终盘
            await Dapper.SqlMapper.ExecuteAsync(conn, @"
IF EXISTS (SELECT 1 FROM dbo.FbMatch WHERE MatchId=@mid) DELETE FROM dbo.FbMatch WHERE MatchId=@mid;
INSERT INTO dbo.FbMatch(MatchId,MatchTime,LeagueName,HomeTeamName,AwayTeamName,Status)
VALUES (@mid,@mt,@lg,@h,@a,0);",
                new { mid, mt = kick, lg = league, h = "主" + mid, a = "客" + mid });
            if (withOdds)
            {
                var preKick = kick.AddHours(-2);
                await Dapper.SqlMapper.ExecuteAsync(conn, @"
INSERT INTO dbo.FbOdds(MatchId,OddsType,CompanyId,IsOpening,HomeWin,Draw,AwayWin,CapturedAt)
VALUES (@mid,'EU',0,1,1.90,3.50,4.00,@pre),
       (@mid,'EU',0,0,1.85,3.40,4.20,@pre);", new { mid, pre = preKick });
            }
        }
    }

    private Dictionary<long, BdMarketOdds> SpMap(int count, int? omitFrom = null)
    {
        var map = new Dictionary<long, BdMarketOdds>();
        for (var i = 0; i < count; i++)
        {
            if (omitFrom is int o && i >= o) continue;
            var mid = FixtureMatchBase + i;
            map[mid] = new BdMarketOdds { Home = 1.95m, Draw = 3.50m, Away = 3.80m };
        }
        return map;
    }

    /// <summary>
    /// 与生产 API 同源的抓取客户端：HttpClients.Create + 只读装载 BotGuard Cookie。
    /// 不启 TokenRefresher / ChromeBridge；不改 secrets 文件。
    /// </summary>
    private static (HttpClient Http, SourceHttpDiag Diag) CreateSourceHttpClient()
    {
        var cookiePath = ResolveCookiePath();
        var found = cookiePath is not null && File.Exists(cookiePath);
        var loaded = found ? BotGuard.LoadPersisted(cookiePath) : 0;
        var opt = new CollectorOptions(); // 默认值，与生产未绑定时一致
        var http = HttpClients.Create(opt);
        var uaDefault = string.IsNullOrEmpty(BotGuard.UserAgent);
        var diag = new SourceHttpDiag
        {
            CookiePath = cookiePath,
            CookieFound = found,
            CookieLoaded = loaded,
            UaIsDefault = uaDefault
        };
        Console.WriteLine(
            $"[AOR24-http] client=HttpClients.Create cookieFound={found} cookiePath={(cookiePath ?? "(none)")} " +
            $"cookieLoaded={loaded} uaDefault={uaDefault}");
        return (http, diag);
    }

    private static string? ResolveCookiePath()
    {
        var env = Environment.GetEnvironmentVariable("AIFOOTBALL_500_COOKIE");
        if (!string.IsNullOrWhiteSpace(env))
            return env.Trim();

        var root = @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104";
        foreach (var candidate in new[]
                 {
                     Path.Combine(root, "source", "aifootball", "secrets", "500-cookie.txt"),
                     Path.Combine(root, "deploy-package", "secrets", "500-cookie.txt")
                 })
        {
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private sealed class SourceHttpDiag
    {
        public string? CookiePath { get; init; }
        public bool CookieFound { get; init; }
        public int CookieLoaded { get; init; }
        public bool UaIsDefault { get; init; }
    }

    /// <param name="useSourceHttp">
    /// true：当日真实路径，BettingCardSource 用同源客户端（BdSpAsync 可打源站）。
    /// false（默认）：夹具路径，裸 HttpClient；夹具设了 BdSpSource 本就不打源站。
    /// </param>
    private async Task<HttpClient> StartHostAsync(Dictionary<long, BdMarketOdds>? spMap, bool useSourceHttp = false)
    {
        RequireDb();
        BdTicketSwitch.Disable();
        Assert.False(BdTicketSwitch.Enabled);

        HttpClient http;
        if (useSourceHttp)
            (http, _) = CreateSourceHttpClient();
        else
            http = new HttpClient(); // 夹具：BdSpSource 覆盖；不打源站
        var cards = new BettingCardSource(http);
        var repo = new BettingRepository(_factory!);
        var jc = new JcOddsRepository(_factory!);
        _rec = new RecommendationService(cards, repo, jc);
        if (spMap is not null)
            _rec.BdSpSource = _ => Task.FromResult(spMap);
        _picks = new BdSpfPickService(_rec, repo);

        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = "AiFootBall.BdTicketDraftSaveRealHttp",
            Args = Array.Empty<string>()
        });
        builder.WebHost.UseTestServer();
        // 故意不 Listen 5088、不加 HostedService/Scheduler
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        });
        builder.Services.AddSingleton(_factory!);
        builder.Services.AddSingleton(_rec);
        builder.Services.AddSingleton(_picks!);

        _app = builder.Build();
        // 与 Program 同一 Map：含真实 POST save + GET saved
        BdTicketDraftEndpoints.Map(_app);
        await _app.StartAsync();
        return _app.GetTestClient();
    }

    // ---------- 第4节：当日真实（无夹具 SP / 无生产数据）----------

    [Fact]
    public async Task Section4_Today_Real_BuildAsync_Save_Without_Fixture_Data()
    {
        RequireDb();
        await CleanupFixtureAsync();
        await ClearNonFixtureBdCardsAsync();
        // 不设 BdSpSource、不插 BettingCard → 独立库无当日串关正路
        var client = await StartHostAsync(spMap: null);
        var day = await _picks!.BuildAsync();
        var steady = day?.Steady.Count ?? 0;
        var usable = BdTicketBuilder.CountUsableLegs(day?.Steady);

        var post = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body = await post.Content.ReadAsStringAsync();
        Assert.True(post.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        var saved = doc.RootElement.GetProperty("saved").GetBoolean();
        // 独立库无卡片时通常 saved=false；若意外 true 也不得碰 27
        if (saved)
        {
            var tid = doc.RootElement.GetProperty("ticketId").GetInt64();
            Assert.NotEqual(PreservedTicketId, tid);
            Assert.Equal(BdTicketDraftDb.DatabaseName, doc.RootElement.GetProperty("database").GetString());
        }
        else
        {
            Assert.True(doc.RootElement.TryGetProperty("reason", out var reason));
            Assert.True(reason.GetString() is "no-steady-legs" or "no-usable-legs");
        }

        await AssertPreserveUnchangedAsync();
        // 空库：期望 saved=false；若意外有正路且 usable>=1 亦可成票（新口径）
        Assert.True(!saved || usable >= 1,
            $"Section4 note: saved={saved} steady={steady} usable={usable}");
    }

    /// <summary>
    /// 第3–4节：公开源站 trade.500.com 北单页评估 →（仅 Ok 时）只写 Board=bd 到独立库 →
    /// 不设 BdSpSource，真实 BuildAsync + POST save + GET。源站失败则不写库、记阻塞。
    /// </summary>
    [Fact]
    public async Task Section4_Today_Real_Source_Station_Fetch_Then_Save()
    {
        RequireDb();
        await CleanupFixtureAsync();

        await using (var conn = await _factory!.OpenAsync())
        {
            var db = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn, "SELECT DB_NAME()");
            Assert.Equal(BdTicketDraftDb.DatabaseName, db);
        }

        var beforeBd = await CountBdCardsAsync();
        var beforeNonBd = await CountNonBdCardsAsync();
        var fetchAt = DateTime.Now;
        var (http, httpDiag) = CreateSourceHttpClient();
        BoardFetchResult detailed;
        Dictionary<long, BdMarketOdds> spFetch;
        using (http)
        {
            var src = new BettingCardSource(http);
            // 评估阶段：Detailed / Spf 各最多 1 次，失败不重试
            detailed = await src.FetchBdDetailedAsync();
            try { spFetch = await src.FetchBdSpfAsync(); }
            catch { spFetch = new Dictionary<long, BdMarketOdds>(); }
        }

        var today = DateTime.Today;
        var cutoff = today.AddDays(1).AddHours(12);
        var now = DateTime.Now;
        var inWindow = detailed.Records.Count(c =>
            c.MatchTime is DateTime mt && mt >= today && mt < cutoff && mt > now);
        var withHcp = detailed.Records.Count(c => c.Handicap is not null);
        var withSpf = detailed.Records.Count(c =>
            c.SpfHome is not null && c.SpfDraw is not null && c.SpfAway is not null);
        var expects = string.Join(',', detailed.Records
            .Select(c => c.Expect)
            .Where(e => !string.IsNullOrEmpty(e))
            .Distinct(StringComparer.Ordinal));
        var times = detailed.Records.Where(c => c.MatchTime is not null).Select(c => c.MatchTime!.Value).ToList();
        DateTime? minT = times.Count > 0 ? times.Min() : null;
        DateTime? maxT = times.Count > 0 ? times.Max() : null;

        // 诊断行进 trx / 标准输出，供报告摘录（不是夹具通过）
        Console.WriteLine(
            $"[AOR24-source] at={fetchAt:yyyy-MM-dd HH:mm:ss} kind={detailed.Kind} count={detailed.Count} " +
            $"evidence={detailed.Evidence} expects={expects} inWindow={inWindow} withHcp={withHcp} " +
            $"withSpf={withSpf} sp={spFetch.Count} matchTime={minT:yyyy-MM-dd HH:mm}..{maxT:yyyy-MM-dd HH:mm} " +
            $"cookieFound={httpDiag.CookieFound} cookieLoaded={httpDiag.CookieLoaded} uaDefault={httpDiag.UaIsDefault}");

        DateTime? writtenCap = null;
        var wrote = false;
        var wroteRows = 0;
        if (detailed.Kind == CardFetchKind.Ok && detailed.Count > 0
            && detailed.Records.All(r => string.Equals(r.Board, Boards.Bd, StringComparison.OrdinalIgnoreCase)))
        {
            await using (var conn = await _factory!.OpenAsync())
            {
                var db = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn, "SELECT DB_NAME()");
                Assert.Equal(BdTicketDraftDb.DatabaseName, db);
            }
            var repo = new BettingRepository(_factory!);
            wroteRows = await repo.UpsertCardsAsync(detailed.Records);
            wrote = true;
            await using (var conn = await _factory!.OpenAsync())
            {
                writtenCap = await Dapper.SqlMapper.ExecuteScalarAsync<DateTime?>(conn,
                    "SELECT MAX(CapturedAt) FROM dbo.BettingCard WHERE Board='bd'");
                var afterBd = await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
                    "SELECT COUNT(*) FROM dbo.BettingCard WHERE Board='bd'");
                Console.WriteLine(
                    $"[AOR24-source] wrote=true beforeBd={beforeBd} afterBd={afterBd} upsertAffected={wroteRows} " +
                    $"capturedAt={writtenCap:yyyy-MM-dd HH:mm:ss} url=https://trade.500.com/bjdc/");
            }
        }
        else
        {
            Assert.Equal(beforeBd, await CountBdCardsAsync());
            Assert.Equal(beforeNonBd, await CountNonBdCardsAsync());
            Console.WriteLine(
                "[AOR24-source] wrote=false (fetch not Ok or empty); client=HttpClients.Create; no prod copy");
        }

        Assert.Equal(beforeNonBd, await CountNonBdCardsAsync()); // 绝不写 jc/sfc

        // 不设 BdSpSource：同源客户端上真实 BdSpAsync 自行抓 SP（失败会被吞；宿主内再各最多隐含 1 次）
        var client = await StartHostAsync(spMap: null, useSourceHttp: true);

        if (wrote && writtenCap is DateTime cap)
        {
            await using var conn = await _factory!.OpenAsync();
            var latest = await Dapper.SqlMapper.ExecuteScalarAsync<DateTime?>(conn,
                "SELECT MAX(CapturedAt) FROM dbo.BettingCard WHERE Board='bd'");
            Assert.Equal(cap, latest);
        }

        var day = await _picks!.BuildAsync();
        var steady = day?.Steady.Count ?? 0;
        var reverse = day?.Reverse.Count ?? 0;
        var usable = BdTicketBuilder.CountUsableLegs(day?.Steady);
        if (day?.Steady is { Count: > 0 } legs)
        {
            foreach (var p in legs)
            {
                Console.WriteLine(
                    $"[AOR24-steady] mid={p.MatchId} no={p.MatchNo} lg={p.LeagueName} " +
                    $"hcp={p.Handicap} side={p.Side} odds={p.HandicapOdds}");
            }
        }

        var post = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body = await post.Content.ReadAsStringAsync();
        Assert.True(post.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        var saved = doc.RootElement.GetProperty("saved").GetBoolean();
        Console.WriteLine(
            $"[AOR24-save] saved={saved} steady={steady} reverse={reverse} usable={usable} body={body}");

        long? savedTid = null;
        if (saved)
        {
            Assert.Equal(BdTicketDraftDb.DatabaseName, doc.RootElement.GetProperty("database").GetString());
            var tid = doc.RootElement.GetProperty("ticketId").GetInt64();
            savedTid = tid;
            Assert.True(tid > 0);
            Assert.NotEqual(PreservedTicketId, tid);
            Assert.NotEqual(Preserved2099TicketId, tid);
            var ticket = doc.RootElement.GetProperty("ticket");
            Assert.NotEqual("VOID", ticket.GetProperty("status").GetString(), StringComparer.OrdinalIgnoreCase);
            var pass = ticket.GetProperty("passType").GetString()!;
            var legCount = ticket.GetProperty("legCount").GetInt32();
            var bets = ticket.GetProperty("betCount").GetInt32();
            var amount = ticket.GetProperty("betAmount").GetDecimal();
            Assert.Equal(1, ticket.GetProperty("multiple").GetInt32());
            if (usable >= 15)
            {
                Assert.Equal("15串1#14串1#13串1", pass);
                Assert.Equal(15, legCount);
                Assert.Equal(121, bets);
                Assert.Equal(242m, amount);
            }
            else
            {
                Assert.True(usable is >= 1 and <= 14, "usable=" + usable);
                Assert.Equal($"{usable}串1", pass);
                Assert.Equal(usable, legCount);
                Assert.Equal(1, bets);
                Assert.Equal(2m, amount);
            }

            var byId = await client.GetAsync($"/api/bd/ticket-draft/saved?ticketId={tid}");
            var byIdBody = await byId.Content.ReadAsStringAsync();
            Assert.True(byId.IsSuccessStatusCode, byIdBody);
            var byDate = await client.GetAsync($"/api/bd/ticket-draft/saved?date={DateTime.Today:yyyy-MM-dd}");
            var byDateBody = await byDate.Content.ReadAsStringAsync();
            Assert.True(byDate.IsSuccessStatusCode, byDateBody);
            using var d3 = JsonDocument.Parse(byDateBody);
            Assert.Equal(tid, d3.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
            Assert.Equal(pass, d3.RootElement.GetProperty("ticket").GetProperty("passType").GetString());
            Assert.Equal("explicit-save-via-POST",
                d3.RootElement.GetProperty("evidence").GetProperty("note").GetString());
            Console.WriteLine(
                $"[AOR24-save] keepTicketId={tid} pass={pass} legs={legCount} bets={bets} amount={amount}");
        }
        else
        {
            Assert.True(doc.RootElement.TryGetProperty("reason", out var reason));
            var r = reason.GetString();
            Assert.True(r is "no-steady-legs" or "no-usable-legs", r);
            // 新口径：usable>=1 应能保存；若仍 false 记差异
            Assert.True(usable < 1,
                $"expected save when usable>=1; usable={usable} reason={r} wrote={wrote}");
        }

        await AssertPreserveUnchangedAsync();

        // 源站 BettingCard：按本次 CapturedAt + Board=bd 删除，避免遮住后续夹具 / 空路径用例。
        // 若 saved=true，票与证据行保留（CleanupFixtureAsync 不按夹具 MatchId 删它们）。
        if (wrote && writtenCap is DateTime wipeCap)
        {
            await using var conn = await _factory!.OpenAsync();
            var wiped = await Dapper.SqlMapper.ExecuteAsync(conn,
                @"DELETE FROM dbo.BettingCard
                   WHERE Board='bd' AND CapturedAt=@cap
                     AND (MatchId IS NULL OR MatchId < @lo OR MatchId >= @hi)",
                new { cap = wipeCap, lo = FixtureMatchBase, hi = FixtureMatchBase + 1000 });
            Console.WriteLine(
                $"[AOR24-source] wipedSourceCards={wiped} capturedAt={wipeCap:yyyy-MM-dd HH:mm:ss} " +
                $"keptTicket={(savedTid?.ToString() ?? "none")}");
        }
    }

    // ---------- 第5节：夹具 ----------

    [Fact]
    public async Task Section5a_Fixture_Save_Then_Get_Saved()
    {
        RequireDb();
        await CleanupFixtureAsync();
        await SeedCardsAsync(15);
        var client = await StartHostAsync(SpMap(15));

        var day = await _picks!.BuildAsync();
        Assert.NotNull(day);
        Assert.True(day!.Steady.Count >= 13, "fixture BuildAsync steady=" + day.Steady.Count);

        var post = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body = await post.Content.ReadAsStringAsync();
        Assert.True(post.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.True(doc.RootElement.GetProperty("saved").GetBoolean(), body);
        Assert.Equal(BdTicketDraftDb.DatabaseName, doc.RootElement.GetProperty("database").GetString());
        var tid = doc.RootElement.GetProperty("ticketId").GetInt64();
        Assert.True(tid > 0);
        Assert.NotEqual(PreservedTicketId, tid);
        var ticket = doc.RootElement.GetProperty("ticket");
        Assert.NotEqual("VOID", ticket.GetProperty("status").GetString(), StringComparer.OrdinalIgnoreCase);
        var pass = ticket.GetProperty("passType").GetString()!;
        var fixtureUsable = BdTicketBuilder.CountUsableLegs(day.Steady);
        Assert.Equal(BdTicketRules.PassTypeForLegCount(Math.Min(fixtureUsable, 15)), pass);
        Assert.True(ticket.GetProperty("legCount").GetInt32() >= 1);
        Assert.Equal(1, ticket.GetProperty("multiple").GetInt32());

        var byId = await client.GetAsync($"/api/bd/ticket-draft/saved?ticketId={tid}");
        var byIdBody = await byId.Content.ReadAsStringAsync();
        Assert.True(byId.IsSuccessStatusCode, byIdBody);
        using (var d2 = JsonDocument.Parse(byIdBody))
        {
            Assert.Equal(tid, d2.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
            Assert.NotEqual("VOID", d2.RootElement.GetProperty("ticket").GetProperty("status").GetString(),
                StringComparer.OrdinalIgnoreCase);
        }

        var today = DateTime.Today.ToString("yyyy-MM-dd");
        var byDate = await client.GetAsync($"/api/bd/ticket-draft/saved?date={today}");
        var byDateBody = await byDate.Content.ReadAsStringAsync();
        Assert.True(byDate.IsSuccessStatusCode, byDateBody);
        using (var d3 = JsonDocument.Parse(byDateBody))
        {
            Assert.Equal(tid, d3.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
            Assert.Equal(tid, d3.RootElement.GetProperty("evidence").GetProperty("ticketId").GetInt64());
            Assert.Equal("explicit-save-via-POST",
                d3.RootElement.GetProperty("evidence").GetProperty("note").GetString());
        }

        await using (var conn = await _factory!.OpenAsync())
        {
            var st = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn,
                "SELECT Status FROM dbo.TicketPlan WHERE TicketId=@id", new { id = tid });
            Assert.NotEqual("VOID", st, StringComparer.OrdinalIgnoreCase);
            var note = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn,
                "SELECT TOP 1 Note FROM dbo.BdTicketDraftEvidence WHERE TicketId=@id ORDER BY EvidenceId DESC",
                new { id = tid });
            Assert.Equal("explicit-save-via-POST", note);
        }

        await AssertPreserveUnchangedAsync();
    }

    [Fact]
    public async Task Section5b_Twelve_Saves_12Chuan1()
    {
        RequireDb();
        await CleanupFixtureAsync();
        // 2026-12-15：12 场可组票 → 保存 12串1，1 注 2 元，并可 GET 读回
        await SeedCardsAsync(12);
        var client = await StartHostAsync(SpMap(12));

        var post = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body = await post.Content.ReadAsStringAsync();
        Assert.True(post.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.True(doc.RootElement.GetProperty("saved").GetBoolean(), body);
        Assert.Equal(BdTicketDraftDb.DatabaseName, doc.RootElement.GetProperty("database").GetString());
        var tid = doc.RootElement.GetProperty("ticketId").GetInt64();
        Assert.NotEqual(PreservedTicketId, tid);
        Assert.NotEqual(Preserved2099TicketId, tid);
        var ticket = doc.RootElement.GetProperty("ticket");
        Assert.Equal("12串1", ticket.GetProperty("passType").GetString());
        Assert.Equal(12, ticket.GetProperty("legCount").GetInt32());
        Assert.Equal(1, ticket.GetProperty("betCount").GetInt32());
        Assert.Equal(1, ticket.GetProperty("multiple").GetInt32());
        Assert.Equal(2m, ticket.GetProperty("betAmount").GetDecimal());

        var byDate = await client.GetAsync($"/api/bd/ticket-draft/saved?date={DateTime.Today:yyyy-MM-dd}");
        var byDateBody = await byDate.Content.ReadAsStringAsync();
        Assert.True(byDate.IsSuccessStatusCode, byDateBody);
        using var d3 = JsonDocument.Parse(byDateBody);
        Assert.Equal(tid, d3.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
        Assert.Equal("12串1", d3.RootElement.GetProperty("ticket").GetProperty("passType").GetString());
        Assert.Equal("explicit-save-via-POST",
            d3.RootElement.GetProperty("evidence").GetProperty("note").GetString());
        await AssertPreserveUnchangedAsync();
    }

    [Fact]
    public async Task Section5b_BuildAsync_Null_NoSteady()
    {
        RequireDb();
        await CleanupFixtureAsync();
        // 空路径：清掉非夹具 Board=bd 卡片，避免源站批次遮住「无正路」断言
        await ClearNonFixtureBdCardsAsync();
        var client = await StartHostAsync(spMap: null);
        var beforePlans = await CountTodayPlansAsync();
        var post = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body = await post.Content.ReadAsStringAsync();
        Assert.True(post.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        Assert.False(doc.RootElement.GetProperty("saved").GetBoolean());
        Assert.Equal("no-steady-legs", doc.RootElement.GetProperty("reason").GetString());
        Assert.Equal(beforePlans, await CountTodayPlansAsync());
        await AssertPreserveUnchangedAsync();
    }

    [Fact]
    public async Task Section5c_Void_Then_Save_Restores_Pending_Same_Key()
    {
        RequireDb();
        await CleanupFixtureAsync();
        await SeedCardsAsync(15);
        var client = await StartHostAsync(SpMap(15));

        var post1 = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body1 = await post1.Content.ReadAsStringAsync();
        Assert.True(post1.IsSuccessStatusCode, body1);
        using var d1 = JsonDocument.Parse(body1);
        Assert.True(d1.RootElement.GetProperty("saved").GetBoolean(), body1);
        var tid = d1.RootElement.GetProperty("ticketId").GetInt64();
        Assert.NotEqual(PreservedTicketId, tid);

        await using (var conn = await _factory!.OpenAsync())
        {
            await Dapper.SqlMapper.ExecuteAsync(conn,
                "UPDATE dbo.TicketPlan SET Status='VOID', SettledAt=SYSDATETIME() WHERE TicketId=@id AND TicketId<>@p",
                new { id = tid, p = PreservedTicketId });
            var voidN = await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
                "SELECT COUNT(*) FROM dbo.TicketPlan WHERE TicketId=@id AND Status='VOID'", new { id = tid });
            Assert.Equal(1, voidN); // VOID 行仍在
        }

        var post2 = await client.PostAsync("/api/bd/ticket-draft/save", null);
        var body2 = await post2.Content.ReadAsStringAsync();
        Assert.True(post2.IsSuccessStatusCode, body2);
        using var d2 = JsonDocument.Parse(body2);
        Assert.True(d2.RootElement.GetProperty("saved").GetBoolean(), body2);
        var tid2 = d2.RootElement.GetProperty("ticketId").GetInt64();
        Assert.Equal(tid, tid2); // SQL 唯一键：同键恢复同一 TicketId
        Assert.Equal("PENDING", d2.RootElement.GetProperty("ticket").GetProperty("status").GetString());

        var get = await client.GetAsync($"/api/bd/ticket-draft/saved?date={DateTime.Today:yyyy-MM-dd}");
        var getBody = await get.Content.ReadAsStringAsync();
        using var dg = JsonDocument.Parse(getBody);
        Assert.Equal(tid, dg.RootElement.GetProperty("ticket").GetProperty("ticketId").GetInt64());
        Assert.NotEqual("VOID", dg.RootElement.GetProperty("ticket").GetProperty("status").GetString(),
            StringComparer.OrdinalIgnoreCase);

        await AssertPreserveUnchangedAsync();
    }

    [Fact]
    public async Task Section5e_Catalog_Is_BdTicketDev()
    {
        RequireDb();
        await using var conn = await _factory!.OpenAsync();
        var name = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn, "SELECT DB_NAME()");
        Assert.Equal("AiFootBall_BdTicketDev", name);
        Assert.Equal(BdTicketDraftDb.DatabaseName,
            new SqlConnectionStringBuilder(_factory.ConnectionString).InitialCatalog);
    }

    private async Task<int> CountTodayPlansAsync()
    {
        await using var conn = await _factory!.OpenAsync();
        return await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.TicketPlan WHERE PlanDate=CAST(GETDATE() AS date) AND TicketId<>@t",
            new { t = PreservedTicketId });
    }

    private async Task<int> CountTodayEvidenceAsync()
    {
        await using var conn = await _factory!.OpenAsync();
        return await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.BdTicketDraftEvidence WHERE PlanDate=CAST(GETDATE() AS date) AND EvidenceId<>@e",
            new { e = PreservedEvidenceId });
    }

    private async Task<int> CountBdCardsAsync()
    {
        await using var conn = await _factory!.OpenAsync();
        return await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.BettingCard WHERE Board='bd'");
    }

    private async Task<int> CountNonBdCardsAsync()
    {
        await using var conn = await _factory!.OpenAsync();
        return await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.BettingCard WHERE Board<>'bd'");
    }

    private async Task ClearNonFixtureBdCardsAsync()
    {
        await using var conn = await _factory!.OpenAsync();
        await Dapper.SqlMapper.ExecuteAsync(conn,
            @"DELETE FROM dbo.BettingCard
               WHERE Board='bd'
                 AND (MatchId IS NULL OR MatchId < @lo OR MatchId >= @hi)",
            new { lo = FixtureMatchBase, hi = FixtureMatchBase + 1000 });
    }
}
