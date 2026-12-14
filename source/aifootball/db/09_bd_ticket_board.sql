/*
  北单票面台账（Board=bd）说明脚本 — 2026-12-14

  ★ 本脚本不得在生产库执行于本次开发任务。表结构变更属生产库变更，留给部署审批。

  现状（已证实，只读核对）：
  - dbo.TicketPlan.Board 为 varchar(10)，已有 jc 行；可存 'bd'，无需加列。
  - 唯一键 UQ_TicketPlan (PlanDate, Board, PassType) 已按 Board 隔离竞彩/北单。
  - dbo.TicketPlanLine 已含 PickSide / Handicap / Odds / ModelProbability / MarketProbability。

  因此本次「落库支持 Board=bd」不强制 ALTER。若部署时希望加文档性检查，可选用：
*/

-- 可选：拒绝未知 Board（部署审批后再考虑执行）
-- IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_TicketPlan_Board')
--   ALTER TABLE dbo.TicketPlan WITH NOCHECK
--   ADD CONSTRAINT CK_TicketPlan_Board CHECK (Board IN ('jc','bd','sfc'));
-- GO

PRINT N'09_bd_ticket_board.sql：无强制 DDL。Board=bd 复用现有 TicketPlan / TicketPlanLine。';
GO
