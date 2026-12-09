/* 只在专用测试库上、并且只为场景 D 安装。
   触发器在 FbMilkPick 的 INSERT 事务内部抛错，覆盖 MatchId 910000100–910000199。
   不提前返回失败。Armed=0 时不触发。不删除其他行。 */
CREATE OR ALTER TRIGGER dbo.TR_SaveChain_FbMilkPick_Fault
ON dbo.FbMilkPick
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1
        FROM inserted i
        WHERE i.MatchId BETWEEN 910000100 AND 910000199
          AND EXISTS (
              SELECT 1 FROM dbo.SaveChainFault f
              WHERE f.Target = N'FbMilkPick' AND f.Armed = 1))
    BEGIN
        THROW 50016, N'SaveChainFault: FbMilkPick 插入在保存事务内被测试故障触发器中止。', 1;
    END
END
GO
