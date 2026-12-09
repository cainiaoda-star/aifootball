/* 真实保存链验收用的合成库对象。
   只在已经核对过的专用库上执行。本文件不建库，也不切换数据库。
   不执行带固定库名的全量初始化脚本。已有表不重建、不删行。

   FbJcOddsHistory 在产品 db 脚本里没有建表语句。
   列名来自 JcOddsRepository.InsertPointsAsync。
   类型对齐产品里已经写明的同类列：
   MatchId bigint；MatchNo 用 FbOddsMove 的 nvarchar(32)；
   PlayType varchar(10)、OptionCode varchar(20)、Odds decimal(8,3)
   对齐 FbMilkProbSnapshot 的建表；OptionName nvarchar(32) 对齐 FbMilkPick。
   这不是上一轮测试临时加列的宽度。 */
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NULL
CREATE TABLE dbo.FbMatch
(
    MatchId       BIGINT        NOT NULL PRIMARY KEY,
    LeagueId      INT           NULL,
    LeagueName    NVARCHAR(60)  NULL,
    Season        NVARCHAR(20)  NULL,
    MatchTime     DATETIME2(0)  NOT NULL,
    HomeTeamId    INT           NULL,
    AwayTeamId    INT           NULL,
    HomeTeamName  NVARCHAR(60)  NULL,
    AwayTeamName  NVARCHAR(60)  NULL,
    HomeScore     TINYINT       NULL,
    AwayScore     TINYINT       NULL,
    HalfHomeScore TINYINT       NULL,
    HalfAwayScore TINYINT       NULL,
    Status        TINYINT       NOT NULL CONSTRAINT DF_SaveChain_FbMatch_Status DEFAULT 0,
    Handicap      DECIMAL(5,2)  NULL,
    ResultSpf     CHAR(1)       NULL,
    ResultHandicap CHAR(1)      NULL,
    TotalGoals    TINYINT       NULL,
    ScoreText     NVARCHAR(10)  NULL,
    Source        VARCHAR(20)   NOT NULL CONSTRAINT DF_SaveChain_FbMatch_Source DEFAULT '500',
    CreatedAt     DATETIME2(0)  NOT NULL CONSTRAINT DF_SaveChain_FbMatch_Created DEFAULT SYSDATETIME(),
    UpdatedAt     DATETIME2(0)  NULL
);
GO

IF OBJECT_ID(N'dbo.BettingCard', N'U') IS NULL
CREATE TABLE dbo.BettingCard
(
    CardId       BIGINT IDENTITY(1,1) PRIMARY KEY,
    Board        VARCHAR(10)   NOT NULL,
    Expect       NVARCHAR(20)  NULL,
    MatchNo      NVARCHAR(20)  NOT NULL,
    MatchId      BIGINT        NULL,
    LeagueName   NVARCHAR(100) NULL,
    HomeTeam     NVARCHAR(100) NULL,
    AwayTeam     NVARCHAR(100) NULL,
    MatchTime    DATETIME2(0)  NULL,
    Handicap     DECIMAL(6,2)  NULL,
    SpfHome      DECIMAL(8,3)  NULL,
    SpfDraw      DECIMAL(8,3)  NULL,
    SpfAway      DECIMAL(8,3)  NULL,
    IsSingle     BIT           NOT NULL CONSTRAINT DF_SaveChain_BettingCard_IsSingle DEFAULT 0,
    CapturedAt   DATETIME2(0)  NOT NULL CONSTRAINT DF_SaveChain_BettingCard_Captured DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_SaveChain_BettingCard UNIQUE (Board, Expect, MatchNo)
);
GO

IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NULL
CREATE TABLE dbo.FbJcOddsHistory
(
    Id          BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MatchId     BIGINT         NOT NULL,
    MatchNo     NVARCHAR(32)   NULL,
    PlayType    VARCHAR(10)    NOT NULL,
    OptionCode  VARCHAR(20)    NOT NULL,
    OptionName  NVARCHAR(32)   NOT NULL,
    Odds        DECIMAL(8,3)   NOT NULL,
    CapturedAt  DATETIME2(0)   NOT NULL
);
GO

/* 空表。命中率拟合的查询会读它们；没有这些表时拟合会抛错并变成空模型。
   大奶赔率不写这里。 */
IF OBJECT_ID(N'dbo.FbOdds', N'U') IS NULL
CREATE TABLE dbo.FbOdds
(
    OddsId     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MatchId    BIGINT        NOT NULL,
    OddsType   VARCHAR(8)    NOT NULL,
    CompanyId  INT           NOT NULL,
    IsOpening  BIT           NOT NULL,
    HomeWin    DECIMAL(8,3)  NULL,
    Draw       DECIMAL(8,3)  NULL,
    AwayWin    DECIMAL(8,3)  NULL,
    Handicap   DECIMAL(6,2)  NULL
);
GO

IF OBJECT_ID(N'dbo.FbExchange', N'U') IS NULL
CREATE TABLE dbo.FbExchange
(
    ExchangeId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    MatchId    BIGINT        NOT NULL,
    RatioHome  DECIMAL(8,3)  NULL,
    RatioDraw  DECIMAL(8,3)  NULL,
    RatioAway  DECIMAL(8,3)  NULL,
    CapturedAt DATETIME2(0)  NOT NULL
);
GO

/* 列与 db\01_schema.sql 的 dbo.Recommendation 相同。
   01 含建库和 USE，prepare 不执行 01。
   启动脚本 03 的去重和唯一索引直接引用 MatchNo、RecDate，自己不 ADD 这两列。
   06 直接引用 ActualScore、ActualGoals、ActualResult，自己也不 ADD。
   表已经存在则不重建、不补列、不删行。缺列由后面的元数据契约非零退出。 */
IF OBJECT_ID(N'dbo.Recommendation', N'U') IS NULL
CREATE TABLE dbo.Recommendation
(
    RecId        BIGINT IDENTITY(1,1) PRIMARY KEY,
    Board        VARCHAR(10)  NOT NULL,
    Expect       NVARCHAR(20) NULL,
    MatchId      BIGINT       NULL,
    MatchNo      NVARCHAR(20) NULL,
    HomeTeam     NVARCHAR(100) NULL,
    AwayTeam     NVARCHAR(100) NULL,
    MatchTime    DATETIME2(0)  NULL,
    RecResult    CHAR(1)      NULL,
    Confidence   DECIMAL(6,2) NULL,
    SignalLevel  INT          NULL,
    IsCoverAll   BIT          NOT NULL CONSTRAINT DF_Recommendation_IsCoverAll DEFAULT 0,
    SignalDesc   NVARCHAR(500) NULL,
    Score1       NVARCHAR(10) NULL,
    Score2       NVARCHAR(10) NULL,
    Goals1       INT          NULL,
    Goals2       INT          NULL,
    RecHandicap  CHAR(1)      NULL,
    RecHalfFull  NVARCHAR(20) NULL,
    ActualScore  NVARCHAR(10) NULL,
    ActualGoals  INT          NULL,
    ActualResult CHAR(1)      NULL,
    Hit          BIT          NULL,
    RecDate      DATE         NOT NULL CONSTRAINT DF_Recommendation_RecDate DEFAULT CAST(SYSDATETIME() AS DATE),
    CreatedAt    DATETIME2(0)  NOT NULL CONSTRAINT DF_Recommendation_CreatedAt DEFAULT SYSDATETIME()
);
GO

IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NULL
CREATE TABLE dbo.FbMilkRun
(
    RunId        nvarchar(40)  NOT NULL CONSTRAINT PK_SaveChain_FbMilkRun PRIMARY KEY,
    RunDate      date          NOT NULL,
    StartedAt    datetime2     NOT NULL,
    RawMatches   int           NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Raw DEFAULT(0),
    SalesDates   nvarchar(200) NULL,
    InputCount   int           NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_In DEFAULT(0),
    SnapshotRows int           NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Snap DEFAULT(0),
    GateRows     int           NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Gate DEFAULT(0),
    PickRows     int           NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Pick DEFAULT(0),
    BoardMode    varchar(12)   NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Mode DEFAULT('skip'),
    Note         nvarchar(400) NULL,
    VersionTag   nvarchar(160) NULL,
    Status       varchar(12)   NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Status DEFAULT('running'),
    PublishedAt  datetime2     NULL,
    FailReason   nvarchar(300) NULL,
    ModelFitInstanceId bigint  NULL,
    CreatedAt    datetime2     NOT NULL CONSTRAINT DF_SaveChain_FbMilkRun_Created DEFAULT(SYSDATETIME())
);
GO

IF OBJECT_ID(N'dbo.FbMilkRunDate', N'U') IS NULL
CREATE TABLE dbo.FbMilkRunDate
(
    RunId     nvarchar(40) NOT NULL,
    SalesDate date         NOT NULL,
    PickCount int          NOT NULL CONSTRAINT DF_SaveChain_FbMilkRunDate_Pick DEFAULT(0),
    CreatedAt datetime2    NOT NULL CONSTRAINT DF_SaveChain_FbMilkRunDate_Created DEFAULT(SYSDATETIME()),
    CONSTRAINT PK_SaveChain_FbMilkRunDate PRIMARY KEY (RunId, SalesDate)
);
GO

IF OBJECT_ID(N'dbo.FbMilkInput', N'U') IS NULL
CREATE TABLE dbo.FbMilkInput
(
    Id             bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SaveChain_FbMilkInput PRIMARY KEY,
    InputDate      date           NOT NULL,
    MatchId        bigint         NOT NULL,
    MatchNo        nvarchar(32)   NULL,
    LeagueName     nvarchar(128)  NULL,
    HomeTeam       nvarchar(128)  NULL,
    AwayTeam       nvarchar(128)  NULL,
    MatchTime      datetime2      NULL,
    VersionTag     nvarchar(160)  NULL,
    RunId          nvarchar(40)   NULL,
    ResolvedLeague nvarchar(128)  NULL,
    TotalLine      decimal(8,2)   NULL,
    LambdaHome     float          NULL,
    LambdaAway     float          NULL,
    CreatedAt      datetime2      NOT NULL CONSTRAINT DF_SaveChain_FbMilkInput_Created DEFAULT(SYSDATETIME())
);
GO

-- 产品 EnsureColumns 对这张表做 ALTER。表不存在时 COL_LENGTH 也是 NULL，ALTER 会报 4902，
-- 注单一步都写不进去。仓库 db 脚本里没有这张表的建表语句。
-- 列按 SaveTurnAlerts 的插入清单，以及产品补上的 PickId、PlayType、OptionCode、
-- SignalCode、LastSeenAt、ClearedAt。已有表不重建、不删行。
IF OBJECT_ID(N'dbo.FbTurnAlert', N'U') IS NULL
CREATE TABLE dbo.FbTurnAlert
(
    AlertId      bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SaveChain_FbTurnAlert PRIMARY KEY,
    AlertDate    date          NOT NULL,
    MatchId      bigint        NOT NULL,
    MatchNo      nvarchar(32)  NULL,
    LeagueName   nvarchar(128) NULL,
    HomeTeam     nvarchar(128) NULL,
    AwayTeam     nvarchar(128) NULL,
    MatchTime    datetime2     NULL,
    PickOption   nvarchar(64)  NULL,
    Reason       nvarchar(400) NULL,
    Severity     varchar(8)    NULL,
    ScoreDiagTag nvarchar(80)  NULL,
    ExpGdOpen    decimal(8,3)  NULL,
    ExpGdNow     decimal(8,3)  NULL,
    ExpGdMove    decimal(8,3)  NULL,
    CreatedAt    datetime2     NULL,
    PickId       bigint        NULL,
    PlayType     varchar(10)   NULL,
    OptionCode   varchar(20)   NULL,
    SignalCode   nvarchar(80)  NULL,
    LastSeenAt   datetime2     NULL,
    ClearedAt    datetime2     NULL
);
GO

IF OBJECT_ID(N'dbo.SaveChainFault', N'U') IS NULL
CREATE TABLE dbo.SaveChainFault
(
    Target nvarchar(40) NOT NULL CONSTRAINT PK_SaveChainFault PRIMARY KEY,
    Armed  bit          NOT NULL
);
GO
