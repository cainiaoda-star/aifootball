# AiFootBall 代码自动同步到码云（Gitee）— 执行历史

## 2026-11-17 18:00 — 阻断（敏感信息，未提交未推送）
- 待提交改动：新增 `cursor-prediction-evidence-20261117/` 目录（+同名 zip，约 15MB，回放取证数据）+ 1 个其他自动化 memory.md 日志。
- 核查发现该证据目录内 11 个文件内嵌内网数据库连接串 `Data Source=tcp:192.168.1.222,1433;Initial Catalog=AiFootBall`（export-readonly.ps1 / export-samples-monthly.ps1 / export-score-diag-light.ps1 / export-sideinputs*.ps1 / 00-meta.txt / REPORT.txt / export-log.txt）。IP 首次引入仓库，HEAD 历史无此 IP。
- 属敏感信息（内网 IP+库名），虽未命中 .gitignore 预设排除项，但违反「严禁推送敏感文件」原则 → 按规则停下、取消暂存、不提交不推送。已如实报告，待用户决定是否忽略或加 .gitignore 排除。

## 2026-11-16 18:00
- 25 文件改动（+958 增 241 删）：Backtest 侧 DirectionStudy/LeagueProbeStudy/ScoreProbeStudy/WeightReplayStudy/Program；Core 新增 JcPlayDomain/LeagueCategory/MilkRunLedger/MilkSourceSlate/NoPickLeagues 模型；Sources 侧 MilkPickEngine/RecommendationService/SteadyPickEngine；测试组多文件 + 新增 MilkBandAndScoreTests.cs；1 个其他自动化 memory.md 日志。
- 提交 e3172ae 并成功推送到 origin main（a47488f..e3172ae）。未触碰 github 远端。无敏感文件。

## 2026-11-15 18:00
- 32 文件改动（+7474 增 43 删）：新增 FitTrace/MilkModelFitStore 模型与存储、sql/pending 的 milk_model_fit、FitTrace 测试组及 TestResults/*.trx、6 篇复盘文档；修改 Program.cs（Api/Collector）、LeagueNames/TeamAliases/MilkDirectionGate/ScorelineModel 等模型与 RecommendationService、MilkPickEngine 等源码。
- 提交 dcbfb2b 并成功推送到 origin main（5109ccc..dcbfb2b）。未触碰 github 远端。无敏感文件。

## 2026-11-14 18:00
- 8 文件改动（+1452 增 1 删）：3 个已修改（.workbuddy/memory 日志与 MEMORY.md、OPS-DATA-CHANGES.md）+ 5 个新增复盘文档（cards-daily 缺跑调查/方案、最小修复方案、部署申请/执行 44c17ba）。
- 提交 d2d6d95 并成功推送到 origin main（acabe23..d2d6d95）。未触碰 github 远端。

## 2026-11-13 18:00
- git add -A 后 git status --porcelain 为空，无改动，按规则跳过提交与推送，任务正常结束。

## 2026-11-12 18:00
- 3 文件改动（+22 增）：均为其他自动化的 memory.md 执行日志（4f02baa2/898e023f/dd78cf0b），内容为审计取证结论，无敏感信息。
- 提交 f799efb 并成功推送到 origin main（8aa3519..f799efb）。未触碰 github 远端。

## 2026-11-11 18:00
- git add -A 后 git status --porcelain 为空，无改动，按规则跳过提交与推送，任务正常结束。

## 2026-11-10 18:00
- 16 文件改动（651 增 43 删），含 Api/Collector 新增 jobs.json、PaperTrade/PaperTradeMath 模型、多个 Repository 与 Sources 服务、deploy-api.ps1、Program.cs。
- 提交 5e578c0 并成功推送到 origin main（2029b71..5e578c0）。未触碰 github 远端。

## 2026-11-09 18:38
- git add -A 后 git status --porcelain 为空，无改动，按规则跳过提交与推送，任务正常结束。

## 2026-11-09 18:15
- git add -A 后 git status --porcelain 为空，无改动，按规则跳过提交与推送，任务正常结束。

## 2026-11-09 18:00
- 19 文件改动（3015 增 4 删），新增方向研究 DirectionStudy、稳胆 SteadyStudy/SteadyPick/SteadyPickEngine、北单结算 BdSpfSettlement，以及三组测试（BdSpfPriceGate/Settlement、SteadyPick）。
- 提交 ab09cb2 并成功推送到 main（844c2e3..ab09cb2）。

## 2026-11-08 18:01
- 48 文件改动（6176 增 324 删），含新增 HalfTimeQuality/LeagueNames/PaperTrade/PaperTradeMath/TeamAliases/TeamStanding/OptionBaseline/StandingService 等模型与回测研究类，以及多组测试。
- 提交 2e2380b 并成功推送到 main（d7c3f1b..2e2380b）。

## 2026-11-07 18:00
- 4 个文件改动：AuthService.cs、wwwroot/index.html、BettingCardSource.cs、RecommendationSelection.cs（87 增 5 删）。
- 提交 ddffdc4 并成功推送到 main（3977067..ddffdc4）。

## 2026-11-06 18:00
- 工作目录：source/aifootball，origin 指向 gitee.com/vegetable-birds/aifoot.git（分支 main）。
- git add -A 后 git status --porcelain 为空，无改动，按规则跳过提交与推送，任务正常结束。

## 2026-12-09 12:14 — 阻断（内部生产库 IP，未提交未推送）
- 待提交改动：103 文件（大量 Milk 模型/仓储/SaveChain 新项目/测试组/db 脚本/evidence、fixtures、复盘、memory 日志）。
- 分支异常：仓库当前 checkout 在 `cursor/2026-11-21-wait400-first-deploy`（与 main 同指 a992f6a），已切回 main 处理。
- 敏感核查阻断：3 个文件内嵌内部生产库 IP `192.168.117.128` / `192.168.41.128`：
  - tests/.../FitTraceDbTests.cs（`IsDocumentedProductionTarget` 明写"documented production targets"，含 `Server=192.168.117.128,1433;Database=AiFootBall_FitTrace_Test`）
  - tests/.../FitTraceTests.cs（`Server=192.168.117.128,1433` 等连接串）
  - tools/IsolatedAcceptance/Program.cs（多处 host.Contains("192.168.117.128") 等）
  - 另 10.1.2.3 / 10.9.9.9 为脱敏测试占位符，无害。
- 与 11-17 同类（那次是 192.168.1.222）→ 违反「严禁推送敏感文件」，已取消暂存、不提交不推送。待用户决定：加 .gitignore 排除，或脱敏后重试。

## 2026-12-09 18:00 — 成功
- 1 文件改动（+5）：仅 `.workbuddy/memory/automations/dd78cf0b.../memory.md` 执行日志，纯文本无敏感信息。
- 上轮 12:14 阻断的敏感文件（FitTraceDbTests.cs / FitTraceTests.cs / IsolatedAcceptance/Program.cs 内嵌 192.168.117.128 等内网 IP）本轮已不在待提交列表，用户已处理。
- 提交 234c5ff 并成功推送 origin main（b47d028..234c5ff）。未触碰 github 远端。无敏感文件。

## 2026-12-10 18:00 — 成功
- 1 文件改动（+5）：仅 `.workbuddy/memory/automations/dd78cf0b.../memory.md` 执行日志，纯文本无敏感信息。
- 提交 a7c1fc1 并成功推送 origin main（ecc4e1c..a7c1fc1）。未触碰 github 远端。无敏感文件。

## 2026-12-18 20:40 — 阻断（SQL 密码 + 认证会话 token，未提交未推送）
- 待提交改动：约 430+ 文件，新增 `release-backups/`（deploy-1dbbfdf / deploy-package-api-pre / predeploy-inspect）、`release-candidates/aifootball-candidate-20261217-1dbbfdf/`（发布候选 zip + 解包）、`source/aifootball/TestResults/*.trx`、`source/aifootball/tools/HitProbe/`、`evidence/milk-official` 等。
- 敏感核查阻断，确认 3 个文件含敏感信息：
  - `release-backups/deploy-1dbbfdf-20261217-151551/appsettings.json.pre` → SQL 连接串 `Password=<REDACTED>`
  - `release-backups/deploy-package-api-pre-1dbbfdf-20261217-151709/appsettings.json.bak-223555` → 同 SQL 密码
  - `release-backups/deploy-package-api-pre-1dbbfdf-20261217-151709/data/auth-sessions.json` → admin 认证会话 token（`3a0922a4...`）
- 根因：`.gitignore` 的 `**/appsettings.json` 只精确匹配文件名，`.pre` / `.bak-223555` 后缀变体 + `data/auth-sessions.json` 均未被排除，被 `git add -A` 暂存。
- 已 `git reset` 取消暂存、不提交不推送。待用户决定：加 .gitignore 排除 `release-backups/`、`release-candidates/`（整目录为本地部署/发布产物），或脱敏后重试。
- 注：`appsettings.Development.json`（仅 Logging）、`appsettings.example.json`（YOUR_PASSWORD 占位）、jobs*.json 均无敏感信息，无需处理。
