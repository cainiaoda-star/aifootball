using Microsoft.Data.SqlClient;

namespace AiFootBall.Data;

/// <summary>
/// 北单草稿专用库。开关关闭时票面只能写这里，禁止写生产 AiFootBall。
/// </summary>
public static class BdTicketDraftDb
{
    public const string DatabaseName = "AiFootBall_BdTicketDev";
    public const string ProductionDatabaseName = "AiFootBall";

    public static SqlConnectionFactory CreateFactory(string anyConnectionOnSameServer)
    {
        var b = new SqlConnectionStringBuilder(anyConnectionOnSameServer)
        {
            InitialCatalog = DatabaseName
        };
        return new SqlConnectionFactory(b.ConnectionString);
    }

    public static string CatalogOf(SqlConnectionFactory factory)
        => new SqlConnectionStringBuilder(factory.ConnectionString).InitialCatalog;

    public static bool IsDraftCatalog(string? catalog)
        => string.Equals(catalog, DatabaseName, StringComparison.OrdinalIgnoreCase);

    public static bool IsProductionCatalog(string? catalog)
        => string.Equals(catalog, ProductionDatabaseName, StringComparison.OrdinalIgnoreCase);

    /// <summary>开关关闭时拒绝指向生产库的写入口。</summary>
    public static void GuardWriteTarget(SqlConnectionFactory factory, bool switchEnabled)
    {
        var cat = CatalogOf(factory);
        if (!switchEnabled && IsProductionCatalog(cat))
            throw new InvalidOperationException(
                "北单出票开关关闭：草稿只能写入 " + DatabaseName + "，拒绝写入生产 " + ProductionDatabaseName);
        if (!switchEnabled && !IsDraftCatalog(cat))
            throw new InvalidOperationException(
                "北单出票开关关闭：草稿库必须是 " + DatabaseName + "，当前是 " + cat);
    }

    public static async Task EnsureDatabaseAndSchemaAsync(string anyConnectionOnSameServer, CancellationToken ct = default)
    {
        var master = new SqlConnectionStringBuilder(anyConnectionOnSameServer) { InitialCatalog = "master" };
        await using (var conn = new SqlConnection(master.ConnectionString))
        {
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
IF DB_ID(N'{DatabaseName}') IS NULL
    CREATE DATABASE [{DatabaseName}];";
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var factory = CreateFactory(anyConnectionOnSameServer);
        await using var db = await factory.OpenAsync(ct);
        await using var schema = db.CreateCommand();
        schema.CommandText = """
IF OBJECT_ID(N'dbo.TicketPlan', N'U') IS NULL
CREATE TABLE dbo.TicketPlan (
    TicketId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
    PlanDate date NOT NULL,
    Board varchar(10) NOT NULL,
    PassType nvarchar(50) NOT NULL,
    LegCount int NOT NULL,
    BetCount int NOT NULL,
    Multiple int NOT NULL CONSTRAINT DF_BdDraft_Multiple DEFAULT 1,
    BetAmount decimal(10,2) NOT NULL,
    HitProbability decimal(6,2) NULL,
    BackProbability decimal(6,2) NULL,
    ExpectedReturn decimal(8,4) NULL,
    Status varchar(20) NOT NULL CONSTRAINT DF_BdDraft_Status DEFAULT 'PENDING',
    HitLegCount int NULL,
    PrizeAmount decimal(12,2) NULL,
    SettledAt datetime2(0) NULL,
    CreatedAt datetime2(0) NOT NULL CONSTRAINT DF_BdDraft_CreatedAt DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_BdDraft_TicketPlan UNIQUE (PlanDate, Board, PassType)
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
    CONSTRAINT FK_BdDraft_Line FOREIGN KEY (TicketId) REFERENCES dbo.TicketPlan(TicketId)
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
    CapturedAt datetime2(0) NOT NULL CONSTRAINT DF_BdDraft_HistCap DEFAULT SYSDATETIME(),
    CONSTRAINT PK_BdDraft_Hist PRIMARY KEY (Expect, MatchNo)
);
-- 独立库保存证据：显式保存动作写入，供读回核对（不是出票）。
IF OBJECT_ID(N'dbo.BdTicketDraftEvidence', N'U') IS NULL
CREATE TABLE dbo.BdTicketDraftEvidence (
    EvidenceId bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TicketId bigint NOT NULL,
    PlanDate date NOT NULL,
    PassType nvarchar(50) NOT NULL,
    LegCount int NOT NULL,
    BetCount int NOT NULL,
    BetAmount decimal(10,2) NOT NULL,
    SavedAt datetime2(0) NOT NULL CONSTRAINT DF_BdDraft_EvAt DEFAULT SYSDATETIME(),
    Note nvarchar(200) NULL
);
""";
        await schema.ExecuteNonQueryAsync(ct);
    }
}
