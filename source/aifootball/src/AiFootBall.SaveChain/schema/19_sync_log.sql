/* 只给隔离验收库。列与 db\01_schema.sql 里的 dbo.SyncLog 相同。
   人工部署脚本会 CREATE DATABASE / USE 固定库名，prepare 不执行那个文件。
   api-board 用 TaskName LIKE N'job:%' 和 StartedAt 证明测试进程没有写作业行。
   本文件不建库、不切换库。 */
IF OBJECT_ID(N'dbo.SyncLog', N'U') IS NULL
CREATE TABLE dbo.SyncLog
(
    LogId        BIGINT IDENTITY(1,1) PRIMARY KEY,
    TaskName     NVARCHAR(100)  NOT NULL,
    Source       NVARCHAR(100)  NULL,
    StartedAt    DATETIME2(0)   NOT NULL CONSTRAINT DF_SyncLog_StartedAt DEFAULT SYSDATETIME(),
    FinishedAt   DATETIME2(0)   NULL,
    Status       VARCHAR(10)    NOT NULL CONSTRAINT DF_SyncLog_Status DEFAULT 'RUNNING',
    RowsAffected INT            NULL,
    Message      NVARCHAR(1000) NULL
);
GO
