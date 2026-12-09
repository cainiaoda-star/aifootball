-- 大奶同一出榜槽的核对重试。可重复执行。
-- 只建在当前连接已经打开的库。不切换库，不新建库。
-- 权威状态在这张表。进程内字典不再作为生产权威。
IF OBJECT_ID(N'dbo.FbMilkRetryTask', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FbMilkRetryTask
    (
        TaskId        bigint         IDENTITY(1,1) NOT NULL CONSTRAINT PK_FbMilkRetryTask PRIMARY KEY,
        SalesDate     date           NOT NULL,
        SlotAt        datetime2(0)   NOT NULL,
        SourceRunId   nvarchar(40)   NULL,
        FailedAt      datetime2(0)   NOT NULL,
        NotBefore     datetime2(0)   NOT NULL,
        AttemptCount  int            NOT NULL CONSTRAINT DF_FbMilkRetryTask_Attempt DEFAULT (0),
        ReclaimCount  int            NOT NULL CONSTRAINT DF_FbMilkRetryTask_Reclaim DEFAULT (0),
        Status        varchar(16)    NOT NULL,
        Owner         nvarchar(128)  NULL,
        LeaseUntil    datetime2(0)   NULL,
        ResultRunId   nvarchar(40)   NULL,
        ResultNote    nvarchar(400)  NULL,
        FinishedAt    datetime2(0)   NULL,
        CreatedAt     datetime2(0)   NOT NULL CONSTRAINT DF_FbMilkRetryTask_Created DEFAULT (SYSDATETIME())
    );
END

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_FbMilkRetryTask_Slot' AND object_id = OBJECT_ID(N'dbo.FbMilkRetryTask'))
    CREATE UNIQUE INDEX UX_FbMilkRetryTask_Slot ON dbo.FbMilkRetryTask (SalesDate, SlotAt);

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_FbMilkRetryTask_Due' AND object_id = OBJECT_ID(N'dbo.FbMilkRetryTask'))
    CREATE INDEX IX_FbMilkRetryTask_Due ON dbo.FbMilkRetryTask (Status, NotBefore);
