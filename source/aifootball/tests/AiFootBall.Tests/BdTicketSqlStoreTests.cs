using System.Data;
using AiFootBall.Core.Models;
using AiFootBall.Data;
using Microsoft.Data.SqlClient;
using Xunit;

namespace AiFootBall.Tests;

/// <summary>
/// 北单票真写库测试：独立库 AiFootBall_BdTicketDev（不是生产 AiFootBall，也不是内存替身）。
/// </summary>
[Collection("BdTicketDevHttp")]
public class BdTicketSqlStoreTests : IAsyncLifetime
{
    public const string TestDatabase = "AiFootBall_BdTicketDev";
    private SqlConnectionFactory? _factory;
    private string _reason = "";

    public async Task InitializeAsync()
    {
        try
        {
            var master = BuildCs("master");
            await using (var conn = new SqlConnection(master))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = $@"
IF DB_ID(N'{TestDatabase}') IS NULL
    CREATE DATABASE [{TestDatabase}];";
                await cmd.ExecuteNonQueryAsync();
            }

            _factory = new SqlConnectionFactory(BuildCs(TestDatabase));
            await using var db = await _factory.OpenAsync();
            await EnsureSchemaAsync(db);
            // 只清 2099 测试数据；保留交付证据 TicketId=27 / EvidenceId=3，
            // 以及冻结夹具 TicketId=260（2099-03-01 13串1）与 FbBdHistory MatchId=9901 两行。
            await Exec(db, @"
IF OBJECT_ID(N'dbo.BdTicketDraftEvidence', N'U') IS NOT NULL
  DELETE FROM dbo.BdTicketDraftEvidence WHERE PlanDate >= '2099-01-01' AND TicketId <> 260;
DELETE FROM dbo.TicketPlanLine WHERE TicketId IN (
  SELECT TicketId FROM dbo.TicketPlan WHERE PlanDate >= '2099-01-01' AND TicketId <> 260);
DELETE FROM dbo.TicketPlan WHERE PlanDate >= '2099-01-01' AND TicketId <> 260;
DELETE FROM dbo.FbBdHistory
 WHERE (Expect >= 209900 OR (EndTime IS NOT NULL AND CAST(EndTime AS date) >= '2099-01-01'))
   AND NOT (MatchId = 9901 AND Expect IN (209920, 209921));");
        }
        catch (Exception ex)
        {
            _factory = null;
            _reason = ex.GetType().Name + ": " + ex.Message;
        }
    }

    public async Task DisposeAsync()
    {
        if (_factory is null) return;
        try
        {
            await using var db = await _factory.OpenAsync();
            // 套件结束后只留冻结夹具 260 / 9901 历史；清掉本类写入的其它 2099 残留。
            await Exec(db, @"
IF OBJECT_ID(N'dbo.BdTicketDraftEvidence', N'U') IS NOT NULL
  DELETE FROM dbo.BdTicketDraftEvidence WHERE PlanDate >= '2099-01-01' AND TicketId <> 260;
DELETE FROM dbo.TicketPlanLine WHERE TicketId IN (
  SELECT TicketId FROM dbo.TicketPlan WHERE PlanDate >= '2099-01-01' AND TicketId <> 260);
DELETE FROM dbo.TicketPlan WHERE PlanDate >= '2099-01-01' AND TicketId <> 260;
DELETE FROM dbo.FbBdHistory
 WHERE (Expect >= 209900 OR (EndTime IS NOT NULL AND CAST(EndTime AS date) >= '2099-01-01'))
   AND NOT (MatchId = 9901 AND Expect IN (209920, 209921));");
        }
        catch { /* best-effort */ }
    }

    private static string BuildCs(string database)
    {
        // 与本机生产同实例、不同库名；不读写 AiFootBall。
        var prodPath = Path.Combine(
            @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\deploy-package\app\api",
            "appsettings.json");
        var json = File.ReadAllText(prodPath);
        // 粗解析 Initial Catalog / Database=
        var m = System.Text.RegularExpressions.Regex.Match(json,
            @"Server=([^;]+);Database=[^;]+;(.+)""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success)
            throw new InvalidOperationException("cannot parse connection string template");
        var server = m.Groups[1].Value;
        var rest = m.Groups[2].Value.TrimEnd('"');
        // rest starts after Database=...; so includes User Id=...
        // Rebuild from full AiFootBall string more safely:
        var full = System.Text.RegularExpressions.Regex.Match(json,
            @"""AiFootBall""\s*:\s*""([^""]+)""").Groups[1].Value;
        var csb = new SqlConnectionStringBuilder(full) { InitialCatalog = database };
        return csb.ConnectionString;
    }

    private static async Task EnsureSchemaAsync(SqlConnection conn)
    {
        await Exec(conn, @"
IF OBJECT_ID(N'dbo.TicketPlan', N'U') IS NULL
CREATE TABLE dbo.TicketPlan (
    TicketId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
    PlanDate date NOT NULL,
    Board varchar(10) NOT NULL,
    PassType nvarchar(50) NOT NULL,
    LegCount int NOT NULL,
    BetCount int NOT NULL,
    Multiple int NOT NULL CONSTRAINT DF_BdDev_Multiple DEFAULT 1,
    BetAmount decimal(10,2) NOT NULL,
    HitProbability decimal(6,2) NULL,
    BackProbability decimal(6,2) NULL,
    ExpectedReturn decimal(8,4) NULL,
    Status varchar(20) NOT NULL CONSTRAINT DF_BdDev_Status DEFAULT 'PENDING',
    HitLegCount int NULL,
    PrizeAmount decimal(12,2) NULL,
    SettledAt datetime2(0) NULL,
    CreatedAt datetime2(0) NOT NULL CONSTRAINT DF_BdDev_CreatedAt DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_BdDev_TicketPlan UNIQUE (PlanDate, Board, PassType)
);
IF OBJECT_ID(N'dbo.TicketPlanLine', N'U') IS NULL
CREATE TABLE dbo.TicketPlanLine (
    LineId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TicketId bigint NOT NULL,
    Seq int NOT NULL,
    MatchId bigint NULL,
    MatchNo nvarchar(20) NULL,
    HomeTeam nvarchar(100) NULL,
    AwayTeam nvarchar(100) NULL,
    PickOption nvarchar(50) NULL,
    Odds decimal(8,3) NULL,
    LegProbability decimal(6,2) NULL,
    Handicap decimal(4,2) NULL,
    PickSide char(1) NULL,
    ModelProbability decimal(6,2) NULL,
    MarketProbability decimal(6,2) NULL,
    PlayType varchar(8) NULL,
    PickCode varchar(16) NULL,
    LineHit bit NULL,
    CONSTRAINT FK_BdDev_Line FOREIGN KEY (TicketId) REFERENCES dbo.TicketPlan(TicketId)
);
IF OBJECT_ID(N'dbo.FbBdHistory', N'U') IS NULL
CREATE TABLE dbo.FbBdHistory (
    Expect int NOT NULL,
    MatchNo int NOT NULL,
    MatchId bigint NULL,
    LeagueName nvarchar(50) NULL,
    EndTime datetime2(0) NULL,
    HomeTeam nvarchar(60) NULL,
    AwayTeam nvarchar(60) NULL,
    Handicap decimal(4,2) NULL,
    AvgHome decimal(8,2) NULL,
    AvgDraw decimal(8,2) NULL,
    AvgAway decimal(8,2) NULL,
    AsianHand nvarchar(20) NULL,
    HomeScore tinyint NULL,
    AwayScore tinyint NULL,
    ResultCode char(1) NULL,
    ResultSp decimal(10,2) NULL,
    CapturedAt datetime2(0) NOT NULL CONSTRAINT DF_BdDev_HistCap DEFAULT SYSDATETIME(),
    CONSTRAINT PK_BdDev_Hist PRIMARY KEY (Expect, MatchNo)
);
IF OBJECT_ID(N'dbo.BdTicketDraftEvidence', N'U') IS NULL
CREATE TABLE dbo.BdTicketDraftEvidence (
    EvidenceId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TicketId bigint NOT NULL,
    PlanDate date NOT NULL,
    PassType nvarchar(50) NOT NULL,
    LegCount int NOT NULL,
    BetCount int NOT NULL,
    BetAmount decimal(10,2) NOT NULL,
    SavedAt datetime2(0) NOT NULL CONSTRAINT DF_BdDev_EvAt DEFAULT SYSDATETIME(),
    Note nvarchar(200) NULL
);");
    }

    private static async Task Exec(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private void RequireDb()
    {
        if (_factory is null)
            throw new InvalidOperationException("BdTicketDev DB unavailable: " + _reason);
        Assert.Equal(TestDatabase, BdTicketDraftDb.CatalogOf(_factory));
        Assert.Equal("AiFootBall_BdTicketDev",
            new SqlConnectionStringBuilder(_factory.ConnectionString).InitialCatalog);
    }

    /// <summary>
    /// 与 <c>PurchaseSettleMath.Tax</c> 同规则（单注税前 &gt;10000 扣 20%）。
    /// 只修测试期望，不改生产扣税逻辑。
    /// </summary>
    private static decimal AfterTax(decimal preTax) =>
        preTax > 10000m
            ? Math.Round(preTax * 0.8m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(preTax, 2, MidpointRounding.AwayFromZero);

    [Fact]
    public void AfterTax_Locks_20480_To_16384()
    {
        // 防止以后再写税前期望：2*2.5*2^12=20480 → 税后 16384
        Assert.Equal(16384.00m, AfterTax(20480m));
        Assert.Equal(10000m, AfterTax(10000m)); // 边界：须严格大于 10000 才扣税
        Assert.Equal(8000.01m, AfterTax(10000.0125m)); // MidpointRounding.AwayFromZero 路径抽检
    }

    private static BdSpfPick Steady(long id, char side, decimal hcp, decimal odds)
        => new()
        {
            MatchId = id,
            MatchNo = id.ToString(),
            HomeTeam = "H" + id,
            AwayTeam = "A" + id,
            Handicap = hcp,
            HandicapSide = side,
            HandicapSideName = side == '3' ? "让胜" : side == '1' ? "让平" : "让负",
            HandicapOdds = odds,
            HandicapProbability = 45m,
            Kind = "steady"
        };

    /// <summary>13 腿出 13串1（历史命名 SixSteady）；primary 为第 1 腿，其余用 primary*1000+i 占位。</summary>
    private static BdSpfPick[] SixSteady(long primaryId, char side = '3', decimal hcp = -1m, decimal odds = 2.0m)
        => TicketLegs(primaryId, 13, side, hcp, odds);

    private static BdSpfPick[] TicketLegs(long primaryId, int count, char side = '3', decimal hcp = -1m, decimal odds = 2.0m)
    {
        var list = new List<BdSpfPick> { Steady(primaryId, side, hcp, odds) };
        for (var i = 1; i < count; i++)
            list.Add(Steady(primaryId * 1000 + i, '3', -1m, 2.05m));
        return list.ToArray();
    }

    private static string FillerHitSql(long primaryId, DateTime day, int expectBase)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 1; i <= 12; i++)
        {
            var id = primaryId * 1000 + i;
            sb.Append($@"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES ({expectBase + i},{i},{id},N'H{id}',N'A{id}','{day:yyyy-MM-dd}',-1,3,0,'3',2.00);");
        }
        return sb.ToString();
    }

    [Fact]
    public async Task Sql_Upsert_ReadBack_BoardIsBd()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 1, 2);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9001, '3', -1m, 2.10m), day)!;
        Assert.Equal(Boards.Bd, draft.Board);

        var id = await store.UpsertAsync(draft);
        Assert.True(id > 0);
        var got = await store.GetAsync(id);
        Assert.NotNull(got);
        Assert.Equal(Boards.Bd, got!.Board);
        Assert.Equal("13串1", got.PassType);
        Assert.Equal(13, got.LegCount);
        Assert.Equal(1, got.BetCount);
        Assert.Equal(2m, got.BetAmount);
        Assert.Equal("PENDING", got.Status);
        Assert.Equal(13, got.Legs.Count);

        var again = await store.UpsertAsync(draft);
        Assert.Equal(id, again);
    }

    [Fact]
    public async Task Sql_Settle_ByTicket_Uses_ResultSp_And_Keeps_Pending_When_Missing()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 1, 3);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9101), day)!;
        var id = await store.UpsertAsync(draft);

        // 缺赛果 → PENDING
        var n0 = await store.SettlePendingAsync(day);
        Assert.Equal(0, n0);
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);

        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209901,1,9101,N'H9101',N'A9101','2099-01-03',-1,3,0,'3',2.50);"
                + FillerHitSql(9101, day, 20990100));
        }

        var n1 = await store.SettlePendingAsync(day);
        Assert.Equal(1, n1);
        var after = await store.GetAsync(id);
        Assert.NotNull(after);
        Assert.Equal("WON", after!.Status);
        Assert.Equal(13, after.HitLegCount);
        // 13串1 全中：税前 2*2.5*2^12=20480 → 税后 16384（单注>10000 扣 20%）
        var expected = 2m * 2.50m;
        for (var i = 0; i < 12; i++) expected *= 2.00m;
        Assert.Equal(AfterTax(expected), after.PrizeAmount);
        Assert.All(after.Legs, l => Assert.True(l.LineHit));

        // 已结算重复 Upsert 不覆盖
        draft.BetAmount = 99m;
        var id2 = await store.UpsertAsync(draft);
        Assert.Equal(id, id2);
        Assert.Equal(2m, (await store.GetAsync(id))!.BetAmount);
    }

    [Fact]
    public async Task Sql_Miss_Settles_Lost_Without_ResultSp_On_Missed_Leg()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 1, 4);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9201), day)!;
        var id = await store.UpsertAsync(draft);

        await using (var conn = await _factory!.OpenAsync())
        {
            // 第一腿走盘（让平）→ 押让胜未中；可不给 ResultSp
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209902,1,9201,N'H9201',N'A9201','2099-01-04',-1,2,1,'1',NULL);"
                + FillerHitSql(9201, day, 20990200));
        }

        Assert.Equal(1, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("LOST", after!.Status);
        Assert.Equal(0m, after.PrizeAmount);
    }

    [Fact]
    public void Acceptance_Floor_Still_200()
        => Assert.Equal(200, BdTicketAcceptance.MinDualProbSettledSamples);

    /// <summary>无期号窗口三道锁测 — 锁 1：下界偏移固定 0。</summary>
    [Fact]
    public void SettleScope_Lock1_OffsetFrom_Is_Zero()
        => Assert.Equal(0, BdTicketSettleScope.NoExpectDateOffsetFrom);

    /// <summary>无期号窗口三道锁测 — 锁 2：上界偏移固定 1。</summary>
    [Fact]
    public void SettleScope_Lock2_OffsetTo_Is_One()
        => Assert.Equal(1, BdTicketSettleScope.NoExpectDateOffsetTo);

    /// <summary>无期号窗口三道锁测 — 锁 3：窗口=PlanDate～+1，排除 -1 与 +2。</summary>
    [Fact]
    public void SettleScope_Lock3_Window_Is_PlanDate_Through_PlusOne_Only()
    {
        var day = new DateTime(2099, 6, 1);
        Assert.Equal(day, BdTicketSettleScope.DateFrom(day));
        Assert.Equal(day.AddDays(1), BdTicketSettleScope.DateTo(day));
        Assert.True(BdTicketSettleScope.DateFrom(day) > day.AddDays(-1));
        Assert.True(BdTicketSettleScope.DateTo(day) < day.AddDays(2));
        Assert.Equal(1, (BdTicketSettleScope.DateTo(day) - BdTicketSettleScope.DateFrom(day)).Days);
    }

    [Fact]
    public async Task SwitchOff_Refuses_Write_To_Production_Catalog()
    {
        // 用生产库名构造工厂；开关关闭时应直接拒绝，不落库。
        var prodPath = Path.Combine(
            @"D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\deploy-package\app\api",
            "appsettings.json");
        var json = File.ReadAllText(prodPath);
        var full = System.Text.RegularExpressions.Regex.Match(json,
            @"""AiFootBall""\s*:\s*""([^""]+)""").Groups[1].Value;
        var factory = new SqlConnectionFactory(full); // InitialCatalog=AiFootBall
        Assert.True(BdTicketDraftDb.IsProductionCatalog(BdTicketDraftDb.CatalogOf(factory)));

        BdTicketSwitch.Disable();
        var store = new BdTicketSqlStore(factory);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9301, '3', -1m, 2.1m), new DateTime(2099, 2, 1))!;
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpsertAsync(draft));
    }

    [Fact]
    public async Task TeamFallback_NonUnique_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 2, 10);
        // 无 MatchId，迫使走队名兜底
        var legs = SixSteady(9401);
        legs[0].MatchId = 0;
        legs[0].HomeTeam = "同名主队";
        legs[0].AwayTeam = "同名客队";
        var draft = BdTicketBuilder.BuildFromSteady(legs, day)!;
        draft.Legs[0].MatchId = null;
        var id = await store.UpsertAsync(draft);

        await using (var conn = await _factory!.OpenAsync())
        {
            // 同一日期窗内两条完场 → 不唯一
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209910,1,NULL,N'同名主队',N'同名客队','2099-02-10',-1,2,0,'3',2.1);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209910,2,NULL,N'同名主队',N'同名客队','2099-02-10',-1,1,0,'3',2.2);");
        }

        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task TeamFallback_Unique_By_Expect_Settles()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 2, 11);
        var legs = SixSteady(9501);
        legs[0].HomeTeam = "独一主队";
        legs[0].AwayTeam = "独一客队";
        var draft = BdTicketBuilder.BuildFromSteady(legs, day)!;
        // MatchId 有史无分 → 引出唯一 expectHint，再队名+期号唯一命中
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209911,1,9501,N'独一主队',N'独一客队','2099-02-11',-1,NULL,NULL,NULL,NULL);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209911,2,NULL,N'独一主队',N'独一客队','2099-02-11',-1,3,0,'3',2.40);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209912,3,NULL,N'独一主队',N'独一客队','2099-03-01',-1,1,0,'3',9.90);"
                + FillerHitSql(9501, day, 20991100));
        }
        var id = await store.UpsertAsync(draft);
        Assert.Equal(1, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("WON", after!.Status);
        var prize9501 = 2m * 2.40m;
        for (var i = 0; i < 12; i++) prize9501 *= 2.00m;
        Assert.Equal(AfterTax(prize9501), after.PrizeAmount);
    }

    [Fact]
    public async Task MatchId_NonUnique_Scored_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 2, 12);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9601), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209913,1,9601,N'H9601',N'A9601','2099-02-12',-1,3,0,'3',2.1);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209914,1,9601,N'H9601',N'A9601','2099-02-12',-1,2,0,'3',2.2);");
        }
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task Explicit_Save_Writes_Evidence_In_DevDb()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 2, 13);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9701, '3', -1m, 2.1m), day)!;
        var id = await store.UpsertAsync(draft);
        await store.WriteDraftEvidenceAsync(id, draft, "unit-explicit-save");
        var ev = await store.GetLatestDraftEvidenceAsync(day);
        Assert.NotNull(ev);
        var read = await store.GetAsync(id);
        Assert.Equal(Boards.Bd, read!.Board);
        Assert.Equal("PENDING", read.Status);
    }

    /// <summary>2026-12-15：6串1 独立库保存—结算—读回（新口径 N&lt;13）。</summary>
    [Fact]
    public async Task Sql_Settle_6Chuan1_All_Hit_Won()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 2, 15);
        var draft = BdTicketBuilder.BuildFromSteady(TicketLegs(9710, 6, '3', -1m, 2.10m), day)!;
        Assert.Equal("6串1", draft.PassType);
        Assert.Equal(1, draft.BetCount);
        Assert.Equal(2m, draft.BetAmount);
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209916,1,9710,N'H9710',N'A9710','2099-02-15',-1,3,0,'3',2.10);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209916,2,9710001,N'H9710001',N'A9710001','2099-02-15',-1,3,0,'3',2.00);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209916,3,9710002,N'H9710002',N'A9710002','2099-02-15',-1,3,0,'3',2.00);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209916,4,9710003,N'H9710003',N'A9710003','2099-02-15',-1,3,0,'3',2.00);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209916,5,9710004,N'H9710004',N'A9710004','2099-02-15',-1,3,0,'3',2.00);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209916,6,9710005,N'H9710005',N'A9710005','2099-02-15',-1,3,0,'3',2.00);");
        }
        Assert.Equal(1, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("WON", after!.Status);
        Assert.Equal(6, after.HitLegCount);
        // 税前 2*2.1*2^5 = 134.4 < 10000 → 不扣税
        var expected = 2m * 2.10m;
        for (var i = 0; i < 5; i++) expected *= 2.00m;
        Assert.Equal(expected, after.PrizeAmount);
    }

    [Fact]
    public async Task NoExpect_DateFallback_Excludes_Previous_Day()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 2, 14);
        var legs9801 = SixSteady(9801);
        legs9801[0].HomeTeam = "日期主队";
        legs9801[0].AwayTeam = "日期客队";
        var draft = BdTicketBuilder.BuildFromSteady(legs9801, day)!;
        draft.Legs[0].MatchId = null;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            // 仅前一天有完场 → 收紧后不应命中
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209915,1,NULL,N'日期主队',N'日期客队','2099-02-13',-1,3,0,'3',2.5);");
        }
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task MatchId_MultiExpect_Outside_DateWindow_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        // 不用 2099-03-01 / MatchId=9901：那是冻结夹具 TicketId=260 与 FbBdHistory 残留键。
        var day = new DateTime(2099, 3, 3);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9911), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            // 同一 MatchId 跨两期；完场都在窗口外 → 日期路径 0 行 → PENDING
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209930,1,9911,N'H9911',N'A9911','2099-01-01',-1,3,0,'3',2.1);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209931,1,9911,N'H9911',N'A9911','2099-06-01',-1,2,0,'3',2.2);");
        }
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task MatchId_MultiExpect_Unique_In_DateWindow_Settles()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 3, 2);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9902), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209922,1,9902,N'H9902',N'A9902','2099-01-01',-1,1,0,'3',9.9);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209923,1,9902,N'H9902',N'A9902','2099-03-02',-1,3,0,'3',2.30);"
                + FillerHitSql(9902, day, 20992300));
        }
        Assert.Equal(1, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("WON", after!.Status);
        var prize9902 = 2m * 2.30m;
        for (var i = 0; i < 12; i++) prize9902 *= 2.00m;
        Assert.Equal(AfterTax(prize9902), after.PrizeAmount);
    }

    [Fact]
    public async Task MatchId_GlobalUniqueExpect_Outside_TicketWindow_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 3, 5);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(9903), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            // 全局仅一期号且完场，但 EndTime 在本票窗口外 → 必须 PENDING（再限本票日期）
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209924,1,9903,N'H9903',N'A9903','2099-01-10',-1,3,0,'3',2.15);");
        }
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task NoExpect_DateWindow_Excludes_DayPlus2()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 3, 6);
        var legs9802 = SixSteady(9802);
        legs9802[0].HomeTeam = "加两天主队";
        legs9802[0].AwayTeam = "加两天客队";
        var draft = BdTicketBuilder.BuildFromSteady(legs9802, day)!;
        draft.Legs[0].MatchId = null;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209925,1,NULL,N'加两天主队',N'加两天客队','2099-03-08',-1,3,0,'3',2.5);");
        }
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task Preserved_Evidence_Ticket27_EvidenceId3_Still_Present()
    {
        RequireDb();
        await using var conn = await _factory!.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT COUNT(*) FROM dbo.TicketPlan WHERE TicketId=27;
SELECT COUNT(*) FROM dbo.BdTicketDraftEvidence WHERE EvidenceId=3 AND TicketId=27;";
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        Assert.Equal(1, r.GetInt32(0));
        Assert.True(await r.NextResultAsync());
        Assert.True(await r.ReadAsync());
        Assert.Equal(1, r.GetInt32(0));
    }

    /// <summary>无期号行为：仅次日完场且唯一 → 可结算。</summary>
    [Fact]
    public async Task NoExpect_NextDayOnly_Unique_Settles()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 4, 1);
        var legs9810 = SixSteady(9810);
        legs9810[0].HomeTeam = "次日主队";
        legs9810[0].AwayTeam = "次日客队";
        var draft = BdTicketBuilder.BuildFromSteady(legs9810, day)!;
        draft.Legs[0].MatchId = null;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209930,1,NULL,N'次日主队',N'次日客队','2099-04-02',-1,3,0,'3',2.60);"
                + FillerHitSql(9810, day.AddDays(1), 20993000));
        }
        Assert.Equal(1, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("WON", after!.Status);
        var prize9810 = 2m * 2.60m;
        for (var i = 0; i < 12; i++) prize9810 *= 2.00m;
        Assert.Equal(AfterTax(prize9810), after.PrizeAmount);
    }

    /// <summary>无期号行为：当天与次日各一条同名完场 → PENDING。</summary>
    [Fact]
    public async Task NoExpect_SameDayAndNextDay_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 4, 3);
        var legs9811 = SixSteady(9811);
        legs9811[0].HomeTeam = "两日主队";
        legs9811[0].AwayTeam = "两日客队";
        var draft = BdTicketBuilder.BuildFromSteady(legs9811, day)!;
        draft.Legs[0].MatchId = null;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209931,1,NULL,N'两日主队',N'两日客队','2099-04-03',-1,3,0,'3',2.1);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209931,2,NULL,N'两日主队',N'两日客队','2099-04-04',-1,2,0,'3',2.2);");
        }
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    /// <summary>队名+期号：窗口外同期同名完场不得结算。</summary>
    [Fact]
    public async Task TeamFallback_Expect_OutsideWindow_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 4, 10);
        var legs9820 = SixSteady(9820);
        legs9820[0].HomeTeam = "期窗外主";
        legs9820[0].AwayTeam = "期窗外客";
        var draft = BdTicketBuilder.BuildFromSteady(legs9820, day)!;
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209940,1,9820,N'期窗外主',N'期窗外客','2099-04-10',-1,NULL,NULL,NULL,NULL);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209940,2,NULL,N'期窗外主',N'期窗外客','2099-03-01',-1,3,0,'3',2.50);");
        }
        var id = await store.UpsertAsync(draft);
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    /// <summary>队名+期号：窗口内恰好 1 条可结算。</summary>
    [Fact]
    public async Task TeamFallback_Expect_InsideWindow_Unique_Settles()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 4, 11);
        var legs9821 = SixSteady(9821);
        legs9821[0].HomeTeam = "期内主";
        legs9821[0].AwayTeam = "期内客";
        var draft = BdTicketBuilder.BuildFromSteady(legs9821, day)!;
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209941,1,9821,N'期内主',N'期内客','2099-04-11',-1,NULL,NULL,NULL,NULL);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209941,2,NULL,N'期内主',N'期内客','2099-04-11',-1,2,0,'3',2.35);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209941,3,NULL,N'期内主',N'期内客','2099-03-01',-1,1,0,'3',9.99);"
                + FillerHitSql(9821, day, 20994100));
        }
        var id = await store.UpsertAsync(draft);
        Assert.Equal(1, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("WON", after!.Status);
        var prize9821 = 2m * 2.35m;
        for (var i = 0; i < 12; i++) prize9821 *= 2.00m;
        Assert.Equal(AfterTax(prize9821), after.PrizeAmount);
    }

    /// <summary>队名+期号：窗口内同名完场不是恰好 1 条 → PENDING。</summary>
    [Fact]
    public async Task TeamFallback_Expect_InsideWindow_NonUnique_Keeps_Pending()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 4, 12);
        var legs9822 = SixSteady(9822);
        legs9822[0].HomeTeam = "期多主";
        legs9822[0].AwayTeam = "期多客";
        var draft = BdTicketBuilder.BuildFromSteady(legs9822, day)!;
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, @"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209942,1,9822,N'期多主',N'期多客','2099-04-12',-1,NULL,NULL,NULL,NULL);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209942,2,NULL,N'期多主',N'期多客','2099-04-12',-1,3,0,'3',2.1);
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES (209942,3,NULL,N'期多主',N'期多客','2099-04-13',-1,2,0,'3',2.2);");
        }
        var id = await store.UpsertAsync(draft);
        Assert.Equal(0, await store.SettlePendingAsync(day));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);
    }

    [Fact]
    public async Task Sql_GetByKey_Skips_Void_Only_Same_Pass()
    {
        RequireDb();
        Assert.Equal(TestDatabase, BdTicketDraftDb.CatalogOf(_factory!));
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 1);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(96001), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, $"UPDATE dbo.TicketPlan SET Status='VOID', SettledAt=SYSDATETIME() WHERE TicketId={id}");
        }
        Assert.Null(await store.GetByKeyAsync(day, draft.PassType));
        await using (var conn = await _factory!.OpenAsync())
        {
            var n = await Dapper.SqlMapper.ExecuteScalarAsync<int>(conn,
                "SELECT COUNT(*) FROM dbo.TicketPlan WHERE TicketId=@id AND Status='VOID'", new { id });
            Assert.Equal(1, n); // VOID 审计行保留，禁止 DELETE
        }
    }

    [Fact]
    public async Task Sql_Void_Then_Same_Pass_Upsert_Restores_Pending()
    {
        // SQL 唯一键 (PlanDate,Board,PassType)：VOID 后再同键 Upsert → 恢复 PENDING（与内存新插一行不同）
        RequireDb();
        Assert.Equal("AiFootBall_BdTicketDev", new SqlConnectionStringBuilder(_factory!.ConnectionString).InitialCatalog);
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 2);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(96002), day)!;
        var id1 = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, $"UPDATE dbo.TicketPlan SET Status='VOID', SettledAt=SYSDATETIME() WHERE TicketId={id1}");
        Assert.Null(await store.GetByKeyAsync(day, draft.PassType));

        var id2 = await store.UpsertAsync(draft);
        Assert.Equal(id1, id2); // 同键复用行
        var got = await store.GetByKeyAsync(day, draft.PassType);
        Assert.NotNull(got);
        Assert.Equal("PENDING", got!.Status);
        Assert.Equal(id1, got.TicketId);
    }

    [Fact]
    public async Task Sql_GetByKey_Rejects_Lowercase_Void_Under_CI()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 6, 3);
        var draft = BdTicketBuilder.BuildFromSteady(SixSteady(96003), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
        {
            await Exec(conn, $"UPDATE dbo.TicketPlan SET Status='void' WHERE TicketId={id}");
            var collation = await Dapper.SqlMapper.ExecuteScalarAsync<string>(conn,
                "SELECT collation_name FROM sys.columns WHERE object_id=OBJECT_ID('dbo.TicketPlan') AND name='Status'");
            // 记录排序规则；CI 下 <> 'VOID' 应挡住 void
            Assert.False(string.IsNullOrEmpty(collation));
        }
        Assert.Null(await store.GetByKeyAsync(day, draft.PassType));
        Assert.Null(BdTicketSavedRead.PreferUsable(await store.GetAsync(id)));
    }

    // ---------- 2026-12-15：各 N串1 SQL 保存—结算—读回（2099-08 起；primaryId≥9720）----------

    private static string HitLegsSql(long primaryId, DateTime day, int expect, int n, decimal resultSp, bool nullSp = false)
    {
        var sb = new System.Text.StringBuilder();
        var spSql = nullSp ? "NULL" : resultSp.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 0; i < n; i++)
        {
            var mid = i == 0 ? primaryId : primaryId * 1000 + i;
            sb.Append($@"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES ({expect},{i + 1},{mid},N'H{mid}',N'A{mid}','{day:yyyy-MM-dd}',-1,3,0,'3',{spSql});");
        }
        return sb.ToString();
    }

    private static string MissFirstHitRestSql(long primaryId, DateTime day, int expect, int n, decimal resultSp)
    {
        var sb = new System.Text.StringBuilder();
        // 第一腿走盘（让平）→ 押让胜未中；其余全中
        sb.Append($@"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES ({expect},1,{primaryId},N'H{primaryId}',N'A{primaryId}','{day:yyyy-MM-dd}',-1,2,1,'1',NULL);");
        for (var i = 1; i < n; i++)
        {
            var mid = primaryId * 1000 + i;
            sb.Append($@"
INSERT INTO dbo.FbBdHistory(Expect,MatchNo,MatchId,HomeTeam,AwayTeam,EndTime,Handicap,HomeScore,AwayScore,ResultCode,ResultSp)
VALUES ({expect},{i + 1},{mid},N'H{mid}',N'A{mid}','{day:yyyy-MM-dd}',-1,3,0,'3',{resultSp.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
        }
        return sb.ToString();
    }

    private static decimal ExpectedNChuan1Prize(int n, decimal eachSp)
    {
        var pre = 2m;
        for (var i = 0; i < n; i++) pre *= eachSp;
        return AfterTax(pre);
    }

    /// <summary>
    /// N串1：保存/读回/缺赛果 PENDING/全中具体奖金/一腿未中 LOST。
    /// HandicapOdds=2.05，ResultSp=2.00，断言按 ResultSp。
    /// </summary>
    [Theory]
    [InlineData(1, 2099, 8, 1, 2099, 8, 2, 9720L, 9721L, 20998101, 20998102)]
    [InlineData(2, 2099, 8, 3, 2099, 8, 4, 9722L, 9723L, 20998103, 20998104)]
    [InlineData(3, 2099, 8, 5, 2099, 8, 6, 9724L, 9725L, 20998105, 20998106)]
    [InlineData(4, 2099, 8, 7, 2099, 8, 8, 9726L, 9727L, 20998107, 20998108)]
    [InlineData(5, 2099, 8, 9, 2099, 8, 10, 9728L, 9729L, 20998109, 20998110)]
    [InlineData(7, 2099, 8, 11, 2099, 8, 12, 9730L, 9731L, 20998111, 20998112)]
    [InlineData(8, 2099, 8, 13, 2099, 8, 14, 9732L, 9733L, 20998113, 20998114)]
    [InlineData(9, 2099, 8, 15, 2099, 8, 16, 9734L, 9735L, 20998115, 20998116)]
    [InlineData(10, 2099, 8, 17, 2099, 8, 18, 9736L, 9737L, 20998117, 20998118)]
    [InlineData(11, 2099, 8, 19, 2099, 8, 20, 9738L, 9739L, 20998119, 20998120)]
    [InlineData(12, 2099, 8, 21, 2099, 8, 22, 9740L, 9741L, 20998121, 20998122)]
    [InlineData(14, 2099, 8, 23, 2099, 8, 24, 9742L, 9743L, 20998123, 20998124)]
    public async Task Sql_NChuan1_Save_Read_Settle_Won_And_Lost(
        int n, int wy, int wm, int wd, int my, int mm, int md,
        long winPrimary, long missPrimary, int winExpect, int missExpect)
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var winDay = new DateTime(wy, wm, wd);
        var missDay = new DateTime(my, mm, md);
        const decimal resultSp = 2.00m;
        const decimal recommendOdds = 2.05m; // 与 ResultSp 刻意不同
        var expectedPrize = ExpectedNChuan1Prize(n, resultSp);

        var draft = BdTicketBuilder.BuildFromSteady(TicketLegs(winPrimary, n, '3', -1m, recommendOdds), winDay)!;
        Assert.Equal($"{n}串1", draft.PassType);
        Assert.Equal(n, draft.LegCount);
        Assert.Equal(1, draft.BetCount);
        Assert.Equal(1, draft.Multiple);
        Assert.Equal(2m, draft.BetAmount);
        Assert.All(draft.Legs, l => Assert.Equal(recommendOdds, l.Odds));

        var id = await store.UpsertAsync(draft);
        Assert.True(id > 0);
        Assert.Equal(id, await store.UpsertAsync(draft));

        var pending = await store.GetAsync(id);
        Assert.NotNull(pending);
        Assert.Equal(Boards.Bd, pending!.Board);
        Assert.Equal($"{n}串1", pending.PassType);
        Assert.Equal(n, pending.LegCount);
        Assert.Equal(1, pending.BetCount);
        Assert.Equal(2m, pending.BetAmount);
        Assert.Equal("PENDING", pending.Status);
        Assert.Equal(n, pending.Legs.Count);

        Assert.Equal(0, await store.SettlePendingAsync(winDay));
        Assert.Equal("PENDING", (await store.GetAsync(id))!.Status);

        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, HitLegsSql(winPrimary, winDay, winExpect, n, resultSp));

        Assert.Equal(1, await store.SettlePendingAsync(winDay));
        var won = await store.GetAsync(id);
        Assert.Equal("WON", won!.Status);
        Assert.Equal(n, won.HitLegCount);
        Assert.Equal(expectedPrize, won.PrizeAmount);
        Assert.Equal(n, won.Legs.Count);
        Assert.All(won.Legs, l => Assert.True(l.LineHit == true));

        // 未中：另日另 primary
        var missDraft = BdTicketBuilder.BuildFromSteady(TicketLegs(missPrimary, n, '3', -1m, recommendOdds), missDay)!;
        var missId = await store.UpsertAsync(missDraft);
        Assert.NotEqual(id, missId);
        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, MissFirstHitRestSql(missPrimary, missDay, missExpect, n, resultSp));
        Assert.Equal(1, await store.SettlePendingAsync(missDay));
        var lost = await store.GetAsync(missId);
        Assert.Equal("LOST", lost!.Status);
        Assert.Equal(0m, lost.PrizeAmount);
    }

    [Theory]
    [InlineData(1, 2099, 8, 25, 9750L, 20998150)]
    [InlineData(14, 2099, 8, 26, 9751L, 20998151)]
    public async Task Sql_NChuan1_Hit_Missing_ResultSp_Keeps_Pending(int n, int y, int m, int d, long primary, int expect)
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(y, m, d);
        var draft = BdTicketBuilder.BuildFromSteady(TicketLegs(primary, n, '3', -1m, 2.05m), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, HitLegsSql(primary, day, expect, n, 2.00m, nullSp: true));
        Assert.Equal(0, await store.SettlePendingAsync(day));
        var after = await store.GetAsync(id);
        Assert.Equal("PENDING", after!.Status);
        Assert.Null(after.PrizeAmount);
    }

    [Fact]
    public async Task Sql_1Chuan1_Tax_Boundary_Equals_10000_No_Tax()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 8, 27);
        var draft = BdTicketBuilder.BuildFromSteady(TicketLegs(9752, 1, '3', -1m, 2.05m), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, HitLegsSql(9752, day, 20998152, 1, 5000.00m));
        Assert.Equal(1, await store.SettlePendingAsync(day));
        // 税前 2*5000=10000，不扣税
        Assert.Equal(10000.00m, (await store.GetAsync(id))!.PrizeAmount);
    }

    [Fact]
    public async Task Sql_1Chuan1_Tax_Boundary_Over_10000_Deducts_20pct()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 8, 28);
        var draft = BdTicketBuilder.BuildFromSteady(TicketLegs(9753, 1, '3', -1m, 2.05m), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, HitLegsSql(9753, day, 20998153, 1, 5000.01m));
        Assert.Equal(1, await store.SettlePendingAsync(day));
        // 税前 10000.02 → 税后 8000.016 → AwayFromZero 2 位 = 8000.02
        Assert.Equal(8000.02m, (await store.GetAsync(id))!.PrizeAmount);
    }

    [Fact]
    public async Task Sql_1Chuan1_Settled_Upsert_Does_Not_Overwrite()
    {
        RequireDb();
        var store = new BdTicketSqlStore(_factory!);
        var day = new DateTime(2099, 8, 29);
        var draft = BdTicketBuilder.BuildFromSteady(TicketLegs(9754, 1, '3', -1m, 2.05m), day)!;
        var id = await store.UpsertAsync(draft);
        await using (var conn = await _factory!.OpenAsync())
            await Exec(conn, HitLegsSql(9754, day, 20998154, 1, 2.00m));
        Assert.Equal(1, await store.SettlePendingAsync(day));
        var settled = await store.GetAsync(id);
        Assert.Equal("WON", settled!.Status);
        Assert.Equal(4.00m, settled.PrizeAmount);

        draft.BetAmount = 99m;
        Assert.Equal(id, await store.UpsertAsync(draft));
        var again = await store.GetAsync(id);
        Assert.Equal("WON", again!.Status);
        Assert.Equal(4.00m, again.PrizeAmount);
        Assert.NotEqual(99m, again.BetAmount);
    }
}
