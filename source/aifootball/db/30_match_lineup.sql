SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
/* 500.com 预计阵容 / 首发 / 替补 / 伤停阵容（来自 odds.500.com/fenxi/shuju-{MatchId}.shtml #shuju-lineup）。
   纯新增只读留痕表，不改动任何正式推荐权重；用于攒样本评估轮换与伤停对命中率的影响。 */
IF OBJECT_ID(N'dbo.FbMatchLineup', N'U') IS NULL
CREATE TABLE dbo.FbMatchLineup
(
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FbMatchLineup PRIMARY KEY,
    MatchId     BIGINT         NOT NULL,
    Side        CHAR(1)        NOT NULL,   -- H=主队 A=客队
    Role        NVARCHAR(16)   NOT NULL,   -- starter / sub / missing
    PlayerId    INT            NULL,       -- data-player-id
    PlayerName  NVARCHAR(80)   NOT NULL,
    ShirtNo     NVARCHAR(16)   NULL,
    Position    NVARCHAR(32)   NULL,
    Reason      NVARCHAR(120)  NULL,       -- 伤停/停赛原因（missing 行）
    Formation   NVARCHAR(32)   NULL,
    CapturedAt  DATETIME2(0)   NOT NULL CONSTRAINT DF_FbMatchLineup_CapturedAt DEFAULT (SYSDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FbMatchLineup_MatchId_Side_Role' AND object_id = OBJECT_ID(N'dbo.FbMatchLineup'))
    CREATE INDEX IX_FbMatchLineup_MatchId_Side_Role ON dbo.FbMatchLineup (MatchId, Side, Role);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FbMatchLineup_PlayerId_CapturedAt' AND object_id = OBJECT_ID(N'dbo.FbMatchLineup'))
    CREATE INDEX IX_FbMatchLineup_PlayerId_CapturedAt ON dbo.FbMatchLineup (PlayerId, CapturedAt) WHERE PlayerId IS NOT NULL;
GO
