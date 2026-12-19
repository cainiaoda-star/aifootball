# Writes db/25_lotto_d3_*.sql as UTF-8 without BOM.
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "db"

SCHEMA_SQL = r"""-- 福彩3D / 排列三 五行组号域（可重复执行）
-- 依赖 dbo.LotteryType、dbo.LotteryDraw（人工 01_schema 已建时才有 FK）
IF OBJECT_ID(N'dbo.LotteryType', N'U') IS NULL
    RETURN;
GO

IF OBJECT_ID(N'dbo.LottoD3WuxingDigitMap', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3WuxingDigitMap
    (
        WuxingCode CHAR(1)     NOT NULL PRIMARY KEY,
        DigitsCsv  VARCHAR(10) NOT NULL
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3ModeArchDict', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3ModeArchDict
    (
        DictKind    VARCHAR(16)   NOT NULL,
        Code        VARCHAR(16)   NOT NULL,
        NameZh      NVARCHAR(32)  NOT NULL,
        FormulaHint NVARCHAR(120) NULL,
        CONSTRAINT PK_LottoD3ModeArchDict PRIMARY KEY (DictKind, Code)
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3IssueCalendar', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3IssueCalendar
    (
        LotteryId    INT           NOT NULL,
        Issue        VARCHAR(20)   NOT NULL,
        DrawDate     DATE          NOT NULL,
        SolarDay     TINYINT       NOT NULL,
        DayWuxing    CHAR(1)       NOT NULL,
        Gan          NCHAR(1)      NOT NULL,
        Zhi          NCHAR(1)      NOT NULL,
        GanWuxing    CHAR(1)       NOT NULL,
        ZhiWuxing    CHAR(1)       NOT NULL,
        DayWuxing1   CHAR(1)       NOT NULL,
        DayWuxing2   CHAR(1)       NOT NULL,
        DayWuxing3   CHAR(1)       NOT NULL,
        MetaJson     NVARCHAR(500) NULL,
        CONSTRAINT PK_LottoD3IssueCalendar PRIMARY KEY (LotteryId, Issue),
        CONSTRAINT FK_LottoD3Cal_Type FOREIGN KEY (LotteryId) REFERENCES dbo.LotteryType(LotteryId)
    );
    CREATE INDEX IX_LottoD3Cal_DrawDate ON dbo.LottoD3IssueCalendar (DrawDate);
END
GO

IF OBJECT_ID(N'dbo.LottoD3DrawExt', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3DrawExt
    (
        LotteryId         INT          NOT NULL,
        Issue             VARCHAR(20)  NOT NULL,
        FormCode          VARCHAR(10)  NOT NULL,
        WuxingArchCode    VARCHAR(10)  NOT NULL,
        WxH               CHAR(1)      NOT NULL,
        WxT               CHAR(1)      NOT NULL,
        WxU               CHAR(1)      NOT NULL,
        SumValue          TINYINT      NOT NULL,
        SumTail           TINYINT      NOT NULL,
        Span              TINYINT      NOT NULL,
        OddCount          TINYINT      NOT NULL,
        BigCount          TINYINT      NOT NULL,
        Road0             TINYINT      NOT NULL,
        Road1             TINYINT      NOT NULL,
        Road2             TINYINT      NOT NULL,
        AdjustModeCode    VARCHAR(16)  NULL,
        MicroAdjCode      VARCHAR(16)  NOT NULL CONSTRAINT DF_LottoD3DrawExt_Micro DEFAULT ('NONE'),
        DrawWuxingZh      NVARCHAR(3)  NULL,
        DrawForm          NVARCHAR(4)  NULL,
        DayCoreWuxing     CHAR(1)      NULL,
        CoreRelPath       NVARCHAR(32) NULL,
        GanZhiRel         NVARCHAR(8)  NULL,
        CONSTRAINT PK_LottoD3DrawExt PRIMARY KEY (LotteryId, Issue),
        CONSTRAINT FK_LottoD3DrawExt_Draw FOREIGN KEY (LotteryId, Issue)
            REFERENCES dbo.LotteryDraw (LotteryId, Issue) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3TrialDraw', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3TrialDraw
    (
        LotteryId     INT          NOT NULL,
        Issue         VARCHAR(20)  NOT NULL,
        TrialNumbers  VARCHAR(11)  NOT NULL,
        TrialType     VARCHAR(10)  NULL,
        Source        VARCHAR(20)  NULL,
        CONSTRAINT PK_LottoD3TrialDraw PRIMARY KEY (LotteryId, Issue),
        CONSTRAINT FK_LottoD3Trial_Draw FOREIGN KEY (LotteryId, Issue)
            REFERENCES dbo.LotteryDraw (LotteryId, Issue) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3AnalysisRun', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3AnalysisRun
    (
        RunId           BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        LotteryCode     NVARCHAR(16)  NOT NULL,
        LotteryId       INT           NOT NULL,
        TargetIssue     NVARCHAR(32)  NOT NULL,
        BasedOnIssue    NVARCHAR(32)  NULL,
        RunVersion      INT           NOT NULL CONSTRAINT DF_LottoD3Run_Version DEFAULT (1),
        Status          VARCHAR(20)   NOT NULL CONSTRAINT DF_LottoD3Run_Status DEFAULT ('DRAFT'),
        MethodCode      VARCHAR(32)   NOT NULL CONSTRAINT DF_LottoD3Run_Method DEFAULT ('WUXING_PDF_V1'),
        RecDate         DATE          NOT NULL,
        PublishedRecId  BIGINT        NULL,
        Note            NVARCHAR(500) NULL,
        CreatedAt       DATETIME2(0)  NOT NULL CONSTRAINT DF_LottoD3Run_Created DEFAULT (SYSDATETIME()),
        CONSTRAINT UQ_LottoD3AnalysisRun_CodeIssueVersion UNIQUE (LotteryCode, TargetIssue, RunVersion),
        CONSTRAINT FK_LottoD3Run_Type FOREIGN KEY (LotteryId) REFERENCES dbo.LotteryType(LotteryId)
    );
    CREATE INDEX IX_LottoD3Run_CodeDate ON dbo.LottoD3AnalysisRun (LotteryCode, RecDate DESC);
END
GO

IF OBJECT_ID(N'dbo.LottoD3ArchDecision', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3ArchDecision
    (
        RunId              BIGINT        NOT NULL PRIMARY KEY,
        ArchCode           VARCHAR(10)   NOT NULL,
        RecentSingleCount  TINYINT       NOT NULL CONSTRAINT DF_LottoD3Arch_Single DEFAULT (0),
        RecentPairCount    TINYINT       NOT NULL CONSTRAINT DF_LottoD3Arch_Pair DEFAULT (0),
        Reason             NVARCHAR(300) NULL,
        CONSTRAINT FK_LottoD3Arch_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3CoreWuxing', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3CoreWuxing
    (
        RunId             BIGINT        NOT NULL PRIMARY KEY,
        CoreWuxing        CHAR(1)       NOT NULL,
        InfluenceWuxing   CHAR(1)       NOT NULL,
        ChainSlot0        CHAR(1)       NOT NULL,
        ChainSlot1        CHAR(1)       NOT NULL,
        ChainSlot2        CHAR(1)       NOT NULL,
        ChainSlot3        CHAR(1)       NOT NULL,
        ChainSlot4        CHAR(1)       NOT NULL,
        Reason            NVARCHAR(500) NULL,
        CONSTRAINT FK_LottoD3Core_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3AdjustDecision', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3AdjustDecision
    (
        RunId              BIGINT        NOT NULL PRIMARY KEY,
        ModeCode           VARCHAR(16)   NOT NULL,
        RecentModeTrail    VARCHAR(80)   NULL,
        TargetChainIndex   TINYINT       NULL,
        Reason             NVARCHAR(300) NULL,
        CONSTRAINT FK_LottoD3Adjust_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3WuxingConfig', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3WuxingConfig
    (
        ConfigId     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RunId        BIGINT       NOT NULL,
        RankNo       INT          NOT NULL,
        WxH          CHAR(1)      NULL,
        WxT          CHAR(1)      NULL,
        WxU          CHAR(1)      NULL,
        WxSlot1      CHAR(1)      NULL,
        WxSlot2      CHAR(1)      NULL,
        WxSlot3      CHAR(1)      NULL,
        FormulaRef   VARCHAR(32)  NULL,
        IsSelected   BIT          NOT NULL CONSTRAINT DF_LottoD3WxCfg_Selected DEFAULT (1),
        CONSTRAINT FK_LottoD3WxCfg_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3DigitPool', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3DigitPool
    (
        PoolId             BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RunId              BIGINT        NOT NULL,
        PoolKind           VARCHAR(16)   NOT NULL,
        DigitsCsv          VARCHAR(32)   NOT NULL,
        DanDigitsCsv       VARCHAR(16)   NULL,
        TuoDigitsCsv       VARCHAR(32)   NULL,
        ExpectedBetCount   INT           NULL,
        CONSTRAINT FK_LottoD3Pool_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3PermutePattern', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3PermutePattern
    (
        PermuteId   BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RunId       BIGINT       NOT NULL,
        RankNo      INT          NOT NULL,
        SlotOrder   CHAR(5)      NOT NULL,
        Basis       VARCHAR(20)  NULL,
        CONSTRAINT FK_LottoD3Perm_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3Candidate', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3Candidate
    (
        CandidateId      BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RunId            BIGINT        NOT NULL,
        PlayType         NVARCHAR(32)  NOT NULL,
        DigitH           TINYINT       NOT NULL,
        DigitT           TINYINT       NOT NULL,
        DigitU           TINYINT       NOT NULL,
        NumberKey        CHAR(3)       NOT NULL,
        GroupKey         CHAR(3)       NOT NULL,
        SourcePoolId     BIGINT        NULL,
        PermuteId        BIGINT        NULL,
        Score            DECIMAL(8,2) NOT NULL CONSTRAINT DF_LottoD3Cand_Score DEFAULT (0),
        IsPrimaryDirect  BIT           NOT NULL CONSTRAINT DF_LottoD3Cand_Primary DEFAULT (0),
        SignalDesc       NVARCHAR(300) NULL,
        CONSTRAINT UQ_LottoD3Candidate_RunPlayKey UNIQUE (RunId, PlayType, NumberKey),
        CONSTRAINT FK_LottoD3Cand_Run FOREIGN KEY (RunId) REFERENCES dbo.LottoD3AnalysisRun(RunId) ON DELETE CASCADE
    );
    CREATE INDEX IX_LottoD3Cand_Score ON dbo.LottoD3Candidate (RunId, Score DESC);
END
GO

IF OBJECT_ID(N'dbo.LottoD3FilterProfile', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3FilterProfile
    (
        ProfileId         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Name              NVARCHAR(50)  NOT NULL,
        KillDigitsCsv     VARCHAR(32)   NULL,
        SumTailAllowCsv   VARCHAR(32)   NULL,
        SumMin            TINYINT       NULL,
        SumMax            TINYINT       NULL,
        SpanMin           TINYINT       NULL,
        SpanMax           TINYINT       NULL,
        OddCountAllow     VARCHAR(10)   NULL,
        BigCountAllow     VARCHAR(10)   NULL,
        RoadPattern       VARCHAR(20)   NULL,
        IsActive          BIT           NOT NULL CONSTRAINT DF_LottoD3Filter_Active DEFAULT (1)
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3FilterResult', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3FilterResult
    (
        CandidateId BIGINT NOT NULL PRIMARY KEY,
        ProfileId   INT    NOT NULL,
        Passed      BIT    NOT NULL,
        FailReason  VARCHAR(50) NULL,
        MetricsJson NVARCHAR(200) NULL,
        CONSTRAINT FK_LottoD3FilterRes_Cand FOREIGN KEY (CandidateId) REFERENCES dbo.LottoD3Candidate(CandidateId) ON DELETE CASCADE,
        CONSTRAINT FK_LottoD3FilterRes_Prof FOREIGN KEY (ProfileId) REFERENCES dbo.LottoD3FilterProfile(ProfileId)
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3TicketDraft', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3TicketDraft
    (
        DraftId         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        RunId           BIGINT        NULL,
        LotteryCode     NVARCHAR(16)  NOT NULL,
        TargetIssue     NVARCHAR(32)  NOT NULL,
        Title           NVARCHAR(100) NULL,
        Status          VARCHAR(20)   NOT NULL CONSTRAINT DF_LottoD3Draft_Status DEFAULT ('EDITING'),
        TotalBetCount   INT           NOT NULL CONSTRAINT DF_LottoD3Draft_Bets DEFAULT (0),
        TotalAmount     DECIMAL(10,2) NOT NULL CONSTRAINT DF_LottoD3Draft_Amt DEFAULT (0),
        CreatedAt       DATETIME2(0)  NOT NULL CONSTRAINT DF_LottoD3Draft_Created DEFAULT (SYSDATETIME()),
        UpdatedAt       DATETIME2(0)  NOT NULL CONSTRAINT DF_LottoD3Draft_Updated DEFAULT (SYSDATETIME())
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3TicketDraftBet', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3TicketDraftBet
    (
        BetId        BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DraftId      BIGINT        NOT NULL,
        Seq          INT           NOT NULL,
        PlayType     NVARCHAR(32)  NOT NULL,
        NumberCsv    NVARCHAR(64)  NOT NULL,
        DanCsv       NVARCHAR(64)  NULL,
        TuoCsv       NVARCHAR(64)  NULL,
        Multiple     INT           NOT NULL CONSTRAINT DF_LottoD3Bet_Mult DEFAULT (1),
        BetCount     INT           NOT NULL CONSTRAINT DF_LottoD3Bet_Count DEFAULT (1),
        Amount       DECIMAL(10,2) NOT NULL CONSTRAINT DF_LottoD3Bet_Amt DEFAULT (2),
        CandidateId  BIGINT        NULL,
        CONSTRAINT FK_LottoD3Bet_Draft FOREIGN KEY (DraftId) REFERENCES dbo.LottoD3TicketDraft(DraftId) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3TicketDraftExpand', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3TicketDraftExpand
    (
        ExpandId      BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DraftId       BIGINT        NOT NULL,
        BetId         BIGINT        NOT NULL,
        LotteryCode   NVARCHAR(16)  NOT NULL,
        TargetIssue   NVARCHAR(32)  NOT NULL,
        PlayType      NVARCHAR(32)  NOT NULL,
        DigitH        TINYINT       NOT NULL,
        DigitT        TINYINT       NOT NULL,
        DigitU        TINYINT       NOT NULL,
        Multiple      INT           NOT NULL CONSTRAINT DF_LottoD3Exp_Mult DEFAULT (1),
        Amount        DECIMAL(10,2) NOT NULL CONSTRAINT DF_LottoD3Exp_Amt DEFAULT (2),
        UserTicketId  BIGINT        NULL,
        CONSTRAINT FK_LottoD3Exp_Draft FOREIGN KEY (DraftId) REFERENCES dbo.LottoD3TicketDraft(DraftId) ON DELETE CASCADE,
        CONSTRAINT FK_LottoD3Exp_Bet FOREIGN KEY (BetId) REFERENCES dbo.LottoD3TicketDraftBet(BetId)
    );
    CREATE INDEX IX_LottoD3Exp_Issue ON dbo.LottoD3TicketDraftExpand (LotteryCode, TargetIssue);
END
GO

IF OBJECT_ID(N'dbo.LottoD3Settlement', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3Settlement
    (
        SettlementId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        LotteryId    INT          NOT NULL,
        Issue        VARCHAR(20)  NOT NULL,
        RefType      VARCHAR(20)  NOT NULL,
        RefId        BIGINT       NOT NULL,
        PlayType     NVARCHAR(32) NOT NULL,
        HitStatus    VARCHAR(20)  NOT NULL,
        PrizeLevel   TINYINT      NULL,
        PrizeAmount  DECIMAL(12,2) NULL,
        SettledAt    DATETIME2(0) NOT NULL CONSTRAINT DF_LottoD3Settle_At DEFAULT (SYSDATETIME()),
        CONSTRAINT UQ_LottoD3Settlement_Ref UNIQUE (RefType, RefId, LotteryId, Issue),
        CONSTRAINT FK_LottoD3Settle_Draw FOREIGN KEY (LotteryId, Issue)
            REFERENCES dbo.LotteryDraw (LotteryId, Issue)
    );
END
GO

IF OBJECT_ID(N'dbo.LottoD3FormulaBacktest', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LottoD3FormulaBacktest
    (
        BacktestId    BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        LotteryId     INT          NOT NULL,
        Issue         VARCHAR(20)  NOT NULL,
        RunId         BIGINT       NULL,
        PredictArch   VARCHAR(10)  NULL,
        ActualArch    VARCHAR(10)  NULL,
        PredictMode   VARCHAR(16)  NULL,
        ActualMode    VARCHAR(16)  NULL,
        WxConfigHit   BIT          NULL,
        DirectHit     BIT          NULL,
        GroupHit      BIT          NULL,
        DetailJson    NVARCHAR(1000) NULL,
        CONSTRAINT FK_LottoD3Bt_Draw FOREIGN KEY (LotteryId, Issue)
            REFERENCES dbo.LotteryDraw (LotteryId, Issue) ON DELETE CASCADE
    );
END
GO
"""

SEED_SQL = r"""-- 福彩3D / 排列三 字典种子（可重复执行）
IF OBJECT_ID(N'dbo.LottoD3WuxingDigitMap', N'U') IS NULL
    RETURN;
GO

MERGE dbo.LottoD3WuxingDigitMap AS t
USING (VALUES
    ('W', '1,6'),
    ('F', '2,7'),
    ('M', '3,8'),
    ('G', '4,9'),
    ('T', '5,0')
) AS s (WuxingCode, DigitsCsv)
    ON t.WuxingCode = s.WuxingCode
WHEN MATCHED THEN UPDATE SET DigitsCsv = s.DigitsCsv
WHEN NOT MATCHED THEN INSERT (WuxingCode, DigitsCsv) VALUES (s.WuxingCode, s.DigitsCsv);
GO

IF OBJECT_ID(N'dbo.LottoD3ModeArchDict', N'U') IS NULL
    RETURN;
GO

MERGE dbo.LottoD3ModeArchDict AS t
USING (VALUES
    ('ARCH', 'SINGLE', N'单一出号', N'三位五行互异'),
    ('ARCH', 'PAIR', N'属性相同', N'两位五行相同'),
    ('ARCH', 'TRIPLE', N'三同', N'三位五行相同'),
    ('MODE', 'DIRECT_CTRL', N'直接克制', N'典型 A-C-D'),
    ('MODE', 'SHENG_KE', N'生克', N'木火金 / E-A-C'),
    ('MODE', 'FULL_OUT', N'完整出号', N'链前段直接出号'),
    ('MODE', 'BALANCE', N'制衡', N'克制链 0/4 位保护核心')
) AS s (DictKind, Code, NameZh, FormulaHint)
    ON t.DictKind = s.DictKind AND t.Code = s.Code
WHEN MATCHED THEN UPDATE SET NameZh = s.NameZh, FormulaHint = s.FormulaHint
WHEN NOT MATCHED THEN INSERT (DictKind, Code, NameZh, FormulaHint) VALUES (s.DictKind, s.Code, s.NameZh, s.FormulaHint);
GO

IF OBJECT_ID(N'dbo.LottoD3FilterProfile', N'U') IS NULL
    RETURN;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.LottoD3FilterProfile WHERE Name = N'默认稳健')
BEGIN
    INSERT INTO dbo.LottoD3FilterProfile (Name, SumMin, SumMax, SpanMin, SpanMax, IsActive)
    VALUES (N'默认稳健', 6, 21, 2, 8, 1);
END
GO
"""

if __name__ == "__main__":
    (ROOT / "25_lotto_d3_schema.sql").write_text(SCHEMA_SQL.strip() + "\n", encoding="utf-8")
    (ROOT / "25_lotto_d3_seed.sql").write_text(SEED_SQL.strip() + "\n", encoding="utf-8")
    print("wrote", ROOT / "25_lotto_d3_schema.sql", ROOT / "25_lotto_d3_seed.sql")