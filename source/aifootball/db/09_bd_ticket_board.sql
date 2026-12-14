/*
  北单票面台账（Board=bd）— 2026-12-14 / 补完第 5 项

  ★ 本脚本不得在生产库 AiFootBall 执行于本次任务（部署另批审批）。
  ★ 开发/单测使用独立库 AiFootBall_BdTicketDev（见 BdTicketSqlStoreTests）。

  已证实：dbo.TicketPlan.Board 为 varchar(10)，UQ (PlanDate, Board, PassType)
  已支持 Board='bd'，无需强制 ALTER。代码路径：
    - BdTicketSqlStore → TicketRepository.UpsertAsync / GetAsync / MarkSettledAsync
    - 按票结算赛果来自 FbBdHistory（比分 + ResultSp），不联 FbMatch

  可选（部署审批后）：
  -- IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_TicketPlan_Board')
  --   ALTER TABLE dbo.TicketPlan WITH NOCHECK
  --   ADD CONSTRAINT CK_TicketPlan_Board CHECK (Board IN ('jc','bd','sfc'));
*/

PRINT N'09_bd_ticket_board.sql：无强制 DDL。Board=bd 复用 TicketPlan / TicketPlanLine；结算读 FbBdHistory。';
GO
