-- 隔离库启动前置。只在已经由外部创建、并且通过 C# 核对过的新库上执行。
-- 本文件不创建数据库，也不切换数据库。生产启动清单不包含本文件。
-- 已关闭：AiFootBall、AiFootBall_FitTrace_Test、AiFootBall_Accept_20261119v2、
-- AiFootBall_Accept_20261120v3 至 v9。
-- AiFootBall_Accept_20261121v10 只是点名，未授权前不得创建。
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
    THROW 50021, N'isolate-base refuses a closed database', 1;
END
GO

IF OBJECT_ID(N'dbo.FbMatch', N'U') IS NULL
CREATE TABLE dbo.FbMatch
(
    MatchId        BIGINT        NOT NULL PRIMARY KEY,
    LeagueId       INT           NULL,
    LeagueName     NVARCHAR(60)  NULL,
    Season         NVARCHAR(20)  NULL,
    MatchTime      DATETIME2(0)  NOT NULL,
    HomeTeamId     INT           NULL,
    AwayTeamId     INT           NULL,
    HomeTeamName   NVARCHAR(60)  NULL,
    AwayTeamName   NVARCHAR(60)  NULL,
    HomeScore      TINYINT       NULL,
    AwayScore      TINYINT       NULL,
    HalfHomeScore  TINYINT       NULL,
    HalfAwayScore  TINYINT       NULL,
    Status         TINYINT       NOT NULL CONSTRAINT DF_FbMatch_Status DEFAULT 0,
    Handicap       DECIMAL(5,2)  NULL,
    ResultSpf      CHAR(1)       NULL,
    ResultHandicap CHAR(1)       NULL,
    TotalGoals     TINYINT       NULL,
    ScoreText      NVARCHAR(10)  NULL,
    Source         VARCHAR(20)   NOT NULL CONSTRAINT DF_FbMatch_Source DEFAULT '500',
    CreatedAt      DATETIME2(0)  NOT NULL CONSTRAINT DF_FbMatch_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt      DATETIME2(0)  NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FbMatch_Time' AND object_id = OBJECT_ID(N'dbo.FbMatch'))
    CREATE INDEX IX_FbMatch_Time ON dbo.FbMatch (MatchTime DESC, LeagueId);
GO

IF OBJECT_ID(N'dbo.Recommendation', N'U') IS NULL
CREATE TABLE dbo.Recommendation
(
    RecId        BIGINT IDENTITY(1,1) PRIMARY KEY,
    Board        VARCHAR(10)   NOT NULL,
    Expect       NVARCHAR(20)  NULL,
    MatchId      BIGINT        NULL,
    MatchNo      NVARCHAR(20)  NULL,
    HomeTeam     NVARCHAR(100) NULL,
    AwayTeam     NVARCHAR(100) NULL,
    MatchTime    DATETIME2(0)  NULL,
    RecResult    CHAR(1)       NULL,
    Confidence   DECIMAL(6,2)  NULL,
    SignalLevel  INT           NULL,
    IsCoverAll   BIT           NOT NULL CONSTRAINT DF_Recommendation_IsCoverAll DEFAULT 0,
    SignalDesc   NVARCHAR(500) NULL,
    Score1       NVARCHAR(10)  NULL,
    Score2       NVARCHAR(10)  NULL,
    Goals1       INT           NULL,
    Goals2       INT           NULL,
    RecHandicap  CHAR(1)       NULL,
    RecHalfFull  NVARCHAR(20)  NULL,
    ActualScore  NVARCHAR(10)  NULL,
    ActualGoals  INT           NULL,
    ActualResult CHAR(1)       NULL,
    Hit          BIT           NULL,
    RecDate      DATE          NOT NULL CONSTRAINT DF_Recommendation_RecDate DEFAULT CAST(SYSDATETIME() AS DATE),
    CreatedAt    DATETIME2(0)  NOT NULL CONSTRAINT DF_Recommendation_CreatedAt DEFAULT SYSDATETIME()
);
GO
