/* =============================================================
   15_jc_odds_index.sql
   竞彩赔率历史表的 MatchId 索引（2026-11-04；2026-11-10 起不再建重复索引）。

   执行器按 GO 把脚本拆成独立命令。RETURN 只结束当前这一批，挡不住下一批。
   静态 CREATE INDEX 会在编译该批时解析列；表在但缺列时，包在 IF 里也会失败。
   因此整段判断和建索引放在同一批，建索引只放在字符串里，列齐全才 EXEC。

   本文件不 CREATE TABLE，也不 ALTER TABLE ADD。隔离库由 19_isolate_chain.sql
   在本脚本之前建表或补列。这里缺列仍失败，不猜类型。

   键列与 INCLUDE 来自本脚本原索引：MatchId, PlayType, CapturedAt，
   以及 OptionCode, OptionName, Odds。
   ============================================================= */
SET NOCOUNT ON;
GO

DECLARE @obj int = OBJECT_ID(N'dbo.FbJcOddsHistory', N'U');
IF @obj IS NULL
BEGIN
    PRINT N'FbJcOddsHistory 不存在，整个竞彩历史索引迁移跳过，本批不建索引。';
END
ELSE
BEGIN
    DECLARE @missing nvarchar(200) = N'';
    IF COL_LENGTH(N'dbo.FbJcOddsHistory', N'MatchId') IS NULL SET @missing += N'MatchId,';
    IF COL_LENGTH(N'dbo.FbJcOddsHistory', N'PlayType') IS NULL SET @missing += N'PlayType,';
    IF COL_LENGTH(N'dbo.FbJcOddsHistory', N'CapturedAt') IS NULL SET @missing += N'CapturedAt,';
    IF COL_LENGTH(N'dbo.FbJcOddsHistory', N'OptionCode') IS NULL SET @missing += N'OptionCode,';
    IF COL_LENGTH(N'dbo.FbJcOddsHistory', N'OptionName') IS NULL SET @missing += N'OptionName,';
    IF COL_LENGTH(N'dbo.FbJcOddsHistory', N'Odds') IS NULL SET @missing += N'Odds,';

    IF @missing <> N''
    BEGIN
        DECLARE @msg nvarchar(500) =
            N'FbJcOddsHistory 已存在，但缺少索引 IX_JcOddsHistory_ByMatch 所需列：'
            + LEFT(@missing, LEN(@missing) - 1)
            + N'。启动迁移不猜测列类型、宽度、默认值，也不自动加列。请先完成该表的正式建表或已有迁移后再启动。';
        THROW 50015, @msg, 1;
    END

    IF NOT EXISTS (
        SELECT 1
        FROM sys.indexes i
        JOIN sys.index_columns ic
          ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1
        JOIN sys.columns c
          ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.object_id = @obj
          AND i.is_primary_key = 0
          AND i.type = 2
          AND c.name = N'MatchId')
    BEGIN
        EXEC(N'CREATE NONCLUSTERED INDEX IX_JcOddsHistory_ByMatch
            ON dbo.FbJcOddsHistory (MatchId, PlayType, CapturedAt DESC)
            INCLUDE (OptionCode, OptionName, Odds)
            WITH (ONLINE = OFF, FILLFACTOR = 90);');
    END
    ELSE
        PRINT N'已有以 MatchId 打头的非聚集索引，跳过，不重复建 IX_JcOddsHistory_ByMatch。';
END
GO
