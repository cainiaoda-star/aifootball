# AiFootBall 自动同步到码云 - 执行历史

## 2026-11-05 19:21
- 结果：工作区无改动（git status --porcelain 为空），未提交未推送。
- 环境：origin = https://gitee.com/vegetable-birds/aifoot.git，分支 main，凭据已存 Windows 凭据管理器。

## 2026-11-06 12:03
- 结果：成功提交并推送。2 文件改动：src/AiFootBall.Api/Program.cs、src/AiFootBall.Api/wwwroot/index.html（+105/-6）。
- 提交：09111a0 "chore: 自动同步 2026-11-06 12:03"，推送 549dba8..09111a0 main -> main。

## 2026-11-07 12:02
- 结果：成功提交并推送。17 文件改动（+909/-52），主要是北单推荐/团队画像相关：新增 db/21_team_profile.sql、TeamProfile.cs；改 BettingModels/MilkPick*/BdSpfPick*/MilkPickEngine 等。
- 提交：3977067 "chore: 自动同步 2026-11-07 12:02"，推送 e929738..3977067 main -> main。

## 2026-11-08 12:02
- 结果：成功提交并推送。24 文件改动（+3401/-78），主要是半场平局/进球分布/价格背离模型：新增 GoalSample.cs、PriceDivergence.cs、TeamForm.cs、HalfDrawRepository.cs、GoalDistribution.cs、HalfDrawModel.cs + 4 个测试文件；改 MilkPickEngine、RecommendationService、TurnGuard、Program.cs、wwwroot/index.html 等。
- 提交：d7c3f1b "chore: 自动同步 2026-11-08 12:02"，推送 ac3deb8..d7c3f1b main -> main。

## 2026-11-09 12:00
- 结果：成功提交并推送。18 文件改动（+1322/-73），新增 3 文件：LeagueProbeStudy.cs、NoPickLeagues.cs、NoPickLeaguesTests.cs；改 Program.cs、SchedulerHostedService.cs、MilkPickEngine.cs、PaperTrade 相关、测试等。
- 提交：844c2e3 "chore: 自动同步 2026-11-09 12:00"，推送 6db41f8..844c2e3 main -> main。

## 2026-11-09 18:37
- 结果：工作区无改动（git status --porcelain 为空），未提交未推送。
- 环境：仓库根已上移为项目根；origin = gitee；branch main；工作树 clean，与 origin/main 一致。

## 2026-11-10 12:00
- 结果：成功提交并推送。5 文件改动（+113）：新增 .workbuddy/memory/2026-11-10.md、复盘/2026-11-09_竞彩复盘.md；改 3 个其他自动化 memory.md。
- 提交：119ff35 "chore: 自动同步 2026-11-10 12:00"，推送 6840388..119ff35 main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-11-11 12:00
- 结果：工作区无改动（git status --porcelain 为空），未提交未推送。
- 环境：仓库根=项目根；branch main；origin=gitee，工作树 clean 与 origin/main 一致；github 远端存在但未触碰。

## 2026-11-12 12:00
- 结果：成功提交并推送。4 文件改动（+138）：改 .workbuddy/memory/2026-11-12.md；新增 2 个其他自动化 memory.md、复盘/2026-11-11_竞彩复盘.md。
- 提交：8aa3519 "chore: 自动同步 2026-11-12 12:00"，推送 aceb2e7..8aa3519 main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-11-13 12:00
- 结果：成功提交并推送。2 文件改动（+91）：改其他自动化 memory.md、新增 复盘/2026-11-12_竞彩复盘.md。
- 提交：f22ddce "chore: 自动同步 2026-11-13 12:00"，推送 748c1d1..f22ddce main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-11-14 12:00
- 结果：成功提交并推送。1 文件改动（+108）：新增 复盘/2026-11-13_竞彩复盘.md。
- 提交：acabe23 "chore: 自动同步 2026-11-14 12:00"，推送 3f66b66..acabe23 main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-11-16 12:01
- 结果：成功提交并推送。374 文件改动（+94715/-17），主要是 fittrace 隔离库交接包 candidate/ticket 两套（源码+测试+db 脚本+部署脚本的 zip 与解压目录，延续既有 handoff 跟踪策略）；另含 .workbuddy/memory/2026-11-16.md、3 个其他自动化 memory.md、复盘 2 篇（11-15 部署方案/竞彩复盘）。
- 提交：a47488f "chore: 自动同步 2026-11-16 12:01"，推送 fa7aafd..a47488f main -> main。
- 无敏感文件（handoff 交接包仅含源码/测试/脚本/SHA256 校验，无 appsettings/secrets/db-credential）；仅推 origin（gitee），未触碰 github。

## 2026-11-15 12:00
- 结果：成功提交并推送。13 文件改动（+1595/-2）：新增 MilkSourceSlate.cs 源码改动 + MilkSourceSlateTests.cs、4 个 .trx 测试结果、.workbuddy/memory/2026-11-15.md、复盘 3 篇（11-14 竞彩复盘、11-15 策略只读盘点、11-15 部署执行）。
- 提交：5109ccc "chore: 自动同步 2026-11-15 12:00"，推送 54d4d74..5109ccc main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-11-17 12:00
- 结果：成功提交并推送。5 文件改动（+136）：新增 .workbuddy/memory/2026-11-17.md、复盘/2026-11-16_竞彩复盘.md；改 3 个其他自动化 memory.md。
- 提交：3e80ea0 "chore: 自动同步 2026-11-17 12:00"，推送 8717fdf..3e80ea0 main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-12-09 12:24
- 结果：成功提交并推送。5 文件改动（+134）：新增 .workbuddy/memory/2026-12-09.md、复盘/2026-12-08_竞彩复盘.md；改 3 个其他自动化 memory.md。
- 提交：b47d028 "chore: 自动同步 2026-12-09 12:24"，推送 99b6818..b47d028 main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-12-10 12:00
- 结果：成功提交并推送。5 文件改动（+110）：新增 .workbuddy/memory/2026-12-10.md、复盘/2026-12-09_竞彩复盘.md；改 3 个其他自动化 memory.md。
- 提交：ecc4e1c "chore: 自动同步 2026-12-10 12:00"，推送 0196d05..ecc4e1c main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-12-11 12:00
- 结果：成功提交并推送。5 文件改动（+114）：新增 .workbuddy/memory/2026-12-11.md、复盘/2026-12-10_竞彩复盘.md；改 3 个其他自动化 memory.md。
- 提交：3f5f6ee "chore: 自动同步 2026-12-11 12:00"，推送 00abc3c..3f5f6ee main -> main。
- 无敏感文件；仅推 origin（gitee），未触碰 github。

## 2026-12-18 20:36
- 结果：成功提交并推送（部分同步，3 文件）。新增 .workbuddy/memory/2026-12-18.md、复盘/2026-12-17_竞彩复盘.md；改 86818076 自动化 memory.md。
- 提交：9d58a3c "chore: 自动同步 2026-12-18 20:36"，推送 280ba09..9d58a3c main -> main。
- ★ 重要异常（首次出现，下次须注意）：
  1. HEAD 当时不在 main，而在 cursor/hit-refresh-timeout-fix-c614 分支。首次 `git add -A`+commit 误落到该 cursor 分支（f6a4d87），已 `git reset --soft f962c71` 撤销，再切回 main 重做，cursor 分支未受影响、未推 origin/cursor。
  2. 新增未跟踪文件 source/aifootball/tools/HitProbe/Program.cs 内硬编码了生产 SQL `sa` 密码（`Password=<REDACTED>`，与 tools/db-credential.ps1、appsettings.json 同一密码）。按"严禁推送敏感文件"已排除 HitProbe 两个文件（csproj+Program.cs），本次未提交。该密码其实早已存在于历史（206fb54/4d50e17/e2f3c2b 家机 setup 提交），但新文件不应再扩散。
  3. 切回 main 后暴露一批未跟踪部署/测试产物目录（release-backups/、release-candidates/ 含 10MB zip、source/aifootball/TestResults/*.trx、_split_program_endpoints.mjs/.py 等），均未提交。这些类似 deploy-package/db-backup 应进 .gitignore。
- 仅推 origin（gitee）；github/main 未触碰（仍 280ba09）。

## 2026-12-31 09:49
- 结果：**中止，未提交未推送**（敏感文件风险阻断）。
- 环境：HEAD 不在 main，而在 `fix/algo-recommend-audit-20261226` 分支（领先 main 78 提交）。main 与 origin/main 一致（5a02f5d），main 本身无待推内容。
- 阻断原因：工作区出现大量未跟踪目录，其中 `deploy-backups/`（47505 文件）内含 appsettings.json（含 SQL 密码）+ 大量 *.log；另有 release-backups/(9527)、release-candidates/(6589)、4 个 `_wt-*-readonly/`（约 12000 文件）、source/aifootball/_probe/ 部分文件、TestResults/*.trx、publish/、NspfProbe/ 等。这些目录均不在根 .gitignore 排除列表内（deploy-backups/release-backups/release-candidates 类似已有的 deploy-package/db-backup 属生产产物），一旦 `git add -A` 会把密码与日志推上码云。
- 结论：符合「若 git status 出现敏感路径先停下报告不提交」。根 .gitignore 未覆盖 deploy-backups/release-backups/release-candidates/_wt-*-readonly/，建议补进 .gitignore（下次手工确认后处理）。仅推 origin（gitee）原则不变；未触碰 github。

## 2026-12-31 12:00
- 结果：**中止，未提交未推送**（敏感文件 + 分支异常 + 大量未跟踪产物，与 09:49 阻断同源，无改善）。
- 环境：HEAD 仍不在 main，而在 `fix/algo-recommend-audit-20261226`（领先 main 78 提交）；main 与 origin/main 一致（5a02f5d，0/0 无待推内容）。
- 阻断原因（三重）：
  1. HEAD 在错误分支，`git add -A`+commit 会误落到 fix 分支而非 main。
  2. 敏感风险：`source/aifootball/_probe/`（根 .gitignore `_probe/` 可挡）、`source/aifootball/tools/NspfProbe/`（**不在排除列表**，探测脚本，历史上 HitProbe/Program.cs 曾硬编码 sa 密码）；deploy-backups 内含大量被 `**/appsettings.json` 忽略的密码文件。
  3. 未跟踪产物目录（不在 .gitignore 排除内，`git add -A` 会全卷入）：deploy-backups/ 47505、release-backups/ 9527、release-candidates/ 6589、_wt-*-readonly/ 11906、source/aifootball/publish/ 680、NspfProbe 编译产物、多个 TestResults/*.trx、_split_program_endpoints.* 等零散脚本。
- 结论：符合「若 git status 出现敏感路径先停下报告不提交」。根 .gitignore 未覆盖 deploy-backups/release-backups/release-candidates/_wt-*-readonly/NspfProbe/publish，建议补进 .gitignore（下次手工确认后处理）。仅推 origin（gitee）原则不变；未触碰 github。
