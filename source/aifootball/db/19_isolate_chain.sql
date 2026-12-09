-- 隔离链结构升级。只在已经授权的新库上执行。
-- 不创建数据库，不切换数据库，不进入生产启动清单。
-- 已有精简表只补缺列。表不存在才建表。重复执行不改已有列。
-- v2 至 v9 已关闭，本脚本拒绝它们。v10 只是点名，未授权前不得创建。
-- 本文件不进入生产启动清单。

IF DB_NAME() IN (
    N'AiFootBall',
    N'AiFootBall_FitTrace_Test',
    N'AiFootBall_Accept_20261119v2',
    N'AiFootBall_Accept_20261120v3',
    N'AiFootBall_Accept_20261120v4',
    N'AiFootBall_Accept_20261120v5',
    N'AiFootBall_Accept_20261120v6',
    N'AiFootBall_Accept_20261120v7',
    N'AiFootBall_Accept_20261120v8',
    N'AiFootBall_Accept_20261120v9')
BEGIN
    THROW 50022, N'isolate-chain refuses a closed database', 1;
END
GO

IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NULL
CREATE TABLE dbo.FbMilkRun
(
    RunId        nvarchar(64)  NOT NULL CONSTRAINT PK_FbMilkRun PRIMARY KEY,
    Status       varchar(16)   NULL,
    RunDate      date          NULL,
    StartedAt    datetime2     NULL,
    RawMatches   int           NULL,
    SalesDates   nvarchar(200) NULL,
    InputCount   int           NULL,
    SnapshotRows int           NULL,
    GateRows     int           NULL,
    PickRows     int           NULL,
    BoardMode    varchar(12)   NULL,
    Note         nvarchar(400) NULL,
    VersionTag   nvarchar(160) NULL,
    PublishedAt  datetime2     NULL,
    FailReason   nvarchar(300) NULL,
    CreatedAt    datetime2     NULL
);
GO

IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'RunDate') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD RunDate date NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'StartedAt') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD StartedAt datetime2 NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'RawMatches') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD RawMatches int NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'SalesDates') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD SalesDates nvarchar(200) NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'InputCount') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD InputCount int NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'SnapshotRows') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD SnapshotRows int NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'GateRows') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD GateRows int NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'PickRows') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD PickRows int NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'BoardMode') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD BoardMode varchar(12) NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'Note') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD Note nvarchar(400) NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'VersionTag') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD VersionTag nvarchar(160) NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'Status') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD Status varchar(16) NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'PublishedAt') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD PublishedAt datetime2 NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'FailReason') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD FailReason nvarchar(300) NULL;
IF OBJECT_ID(N'dbo.FbMilkRun', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkRun', N'CreatedAt') IS NULL
    ALTER TABLE dbo.FbMilkRun ADD CreatedAt datetime2 NULL;
GO

IF OBJECT_ID(N'dbo.FbMilkRunDate', N'U') IS NULL
CREATE TABLE dbo.FbMilkRunDate
(
    RunId     nvarchar(64) NOT NULL,
    SalesDate date         NOT NULL,
    PickCount int          NOT NULL CONSTRAINT DF_FbMilkRunDate_Pick DEFAULT(0),
    CreatedAt datetime2    NOT NULL CONSTRAINT DF_FbMilkRunDate_Created DEFAULT(SYSDATETIME()),
    CONSTRAINT PK_FbMilkRunDate PRIMARY KEY (RunId, SalesDate)
);
GO

IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NULL
CREATE TABLE dbo.FbMilkPick
(
    PickId               bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FbMilkPick PRIMARY KEY,
    PickDate             date            NOT NULL,
    MatchId              bigint          NOT NULL,
    MatchNo              nvarchar(16)    NOT NULL,
    LeagueName           nvarchar(64)    NULL,
    HomeTeam             nvarchar(64)    NULL,
    AwayTeam             nvarchar(64)    NULL,
    MatchTime            datetime2       NULL,
    PlayType             varchar(8)      NOT NULL,
    OptionCode           varchar(16)     NOT NULL,
    OptionName           nvarchar(32)    NOT NULL,
    Odds                 decimal(8,2)    NOT NULL,
    ModelProbability     decimal(6,2)    NULL,
    Ev                   decimal(8,3)    NULL,
    ActualScore          varchar(8)      NULL,
    ActualHalfScore      varchar(8)      NULL,
    ActualGoals          int             NULL,
    Hit                  bit             NULL,
    SettledAt            datetime2       NULL,
    CreatedAt            datetime2       NOT NULL CONSTRAINT DF_FbMilkPick_CreatedAt DEFAULT SYSDATETIME(),
    CounterHigh          bit             NOT NULL CONSTRAINT DF_FbMilkPick_CounterHigh DEFAULT(0),
    BaselineProbability  decimal(6,2)    NULL,
    BaselineEv           decimal(8,3)    NULL,
    ModelLowConfidence   bit             NOT NULL CONSTRAINT DF_FbMilkPick_LowConf DEFAULT(0),
    ModelOverconfident   bit             NOT NULL CONSTRAINT DF_FbMilkPick_OverConf DEFAULT(0),
    DivergenceTag        nvarchar(16)    NULL,
    DivergenceNote       nvarchar(400)   NULL,
    ModelVsMarketRatio   decimal(8,4)    NULL,
    HalfDrawRefined      bit             NOT NULL CONSTRAINT DF_FbMilkPick_HalfDrawRefined DEFAULT(0),
    FatigueTag           nvarchar(60)    NULL,
    HomePriceRich        bit             NOT NULL CONSTRAINT DF_FbMilkPick_HomePriceRich DEFAULT(0),
    ModelPctPure         decimal(6,2)    NULL,
    AlertSeverity        nvarchar(8)     NULL,
    AlertReason          nvarchar(400)   NULL,
    Voided               bit             NOT NULL CONSTRAINT DF_FbMilkPick_Voided DEFAULT(0),
    VoidedAt             datetime2       NULL,
    Handicap             decimal(6,2)    NULL,
    ModelVersion         nvarchar(160)   NULL,
    RunId                nvarchar(40)    NULL
);
GO

IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'CounterHigh') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD CounterHigh bit NOT NULL CONSTRAINT DF_FbMilkPick_CounterHigh DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'BaselineProbability') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD BaselineProbability decimal(6,2) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'BaselineEv') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD BaselineEv decimal(8,3) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ModelLowConfidence') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ModelLowConfidence bit NOT NULL CONSTRAINT DF_FbMilkPick_LowConf DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ModelOverconfident') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ModelOverconfident bit NOT NULL CONSTRAINT DF_FbMilkPick_OverConf DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'DivergenceTag') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD DivergenceTag nvarchar(16) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'DivergenceNote') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD DivergenceNote nvarchar(400) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ModelVsMarketRatio') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ModelVsMarketRatio decimal(8,4) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'HalfDrawRefined') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD HalfDrawRefined bit NOT NULL CONSTRAINT DF_FbMilkPick_HalfDrawRefined DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'FatigueTag') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD FatigueTag nvarchar(60) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'HomePriceRich') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD HomePriceRich bit NOT NULL CONSTRAINT DF_FbMilkPick_HomePriceRich DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ModelPctPure') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ModelPctPure decimal(6,2) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'AlertSeverity') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD AlertSeverity nvarchar(8) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'AlertReason') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD AlertReason nvarchar(400) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'Voided') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD Voided bit NOT NULL CONSTRAINT DF_FbMilkPick_Voided DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'VoidedAt') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD VoidedAt datetime2 NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'Handicap') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD Handicap decimal(6,2) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ModelVersion') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ModelVersion nvarchar(160) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'RunId') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD RunId nvarchar(40) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ActualScore') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ActualScore varchar(8) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ActualHalfScore') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ActualHalfScore varchar(8) NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'ActualGoals') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD ActualGoals int NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'Hit') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD Hit bit NULL;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMilkPick', N'SettledAt') IS NULL
    ALTER TABLE dbo.FbMilkPick ADD SettledAt datetime2 NULL;
GO

IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.indexes i
               WHERE i.object_id = OBJECT_ID(N'dbo.FbMilkPick') AND i.name = N'UX_FbMilkPick'
                 AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic
                                 JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                                 WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                                   AND ic.key_ordinal > 0 AND c.name = N'RunId'))
    DROP INDEX UX_FbMilkPick ON dbo.FbMilkPick;
IF OBJECT_ID(N'dbo.FbMilkPick', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.FbMilkPick') AND name = N'UX_FbMilkPick_Run')
    CREATE UNIQUE INDEX UX_FbMilkPick_Run
        ON dbo.FbMilkPick (PickDate, RunId, MatchId, PlayType, OptionCode);
GO

IF OBJECT_ID(N'dbo.FbTurnAlert', N'U') IS NULL
CREATE TABLE dbo.FbTurnAlert
(
    AlertId      bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FbTurnAlert PRIMARY KEY,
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

IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'LeagueName') IS NULL
    ALTER TABLE dbo.FbMatch ADD LeagueName nvarchar(60) NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'MatchTime') IS NULL
    ALTER TABLE dbo.FbMatch ADD MatchTime datetime2 NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'HomeTeamName') IS NULL
    ALTER TABLE dbo.FbMatch ADD HomeTeamName nvarchar(60) NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'AwayTeamName') IS NULL
    ALTER TABLE dbo.FbMatch ADD AwayTeamName nvarchar(60) NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'HomeScore') IS NULL
    ALTER TABLE dbo.FbMatch ADD HomeScore tinyint NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'AwayScore') IS NULL
    ALTER TABLE dbo.FbMatch ADD AwayScore tinyint NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'Status') IS NULL
    ALTER TABLE dbo.FbMatch ADD Status tinyint NOT NULL CONSTRAINT DF_FbMatch_Status_Chain DEFAULT(0);
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'Handicap') IS NULL
    ALTER TABLE dbo.FbMatch ADD Handicap decimal(5,2) NULL;
IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbMatch', N'ResultSpf') IS NULL
    ALTER TABLE dbo.FbMatch ADD ResultSpf char(1) NULL;
GO

-- 读榜现价。15_jc_odds_index.sql 在表不存在时只跳过索引，不建表。
-- 这里在它之前把表备齐。没有采样行时读榜返回已保存的注，CurrentOdds 留空，不插入假历史。
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NULL
CREATE TABLE dbo.FbJcOddsHistory
(
    Id         bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FbJcOddsHistory PRIMARY KEY,
    MatchId    bigint        NOT NULL,
    MatchNo    nvarchar(32)  NULL,
    PlayType   varchar(10)   NOT NULL,
    OptionCode varchar(20)   NOT NULL,
    OptionName nvarchar(32)  NULL,
    Odds       decimal(8,3)  NULL,
    CapturedAt datetime2     NOT NULL
);
GO

IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'MatchId') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD MatchId bigint NULL;
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'MatchNo') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD MatchNo nvarchar(32) NULL;
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'PlayType') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD PlayType varchar(10) NULL;
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'OptionCode') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD OptionCode varchar(20) NULL;
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'OptionName') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD OptionName nvarchar(32) NULL;
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'Odds') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD Odds decimal(8,3) NULL;
IF OBJECT_ID(N'dbo.FbJcOddsHistory', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.FbJcOddsHistory', N'CapturedAt') IS NULL
    ALTER TABLE dbo.FbJcOddsHistory ADD CapturedAt datetime2 NULL;
GO
