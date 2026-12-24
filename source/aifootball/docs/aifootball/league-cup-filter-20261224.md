# 北单 / 竞彩联赛与杯赛推荐范围（league-cup-filter）

**文件编码：** UTF-8 无 BOM（首字节 `23 20`，即 `# `）。  
**撰写：** 2026-12-24（UTC+8），handover 修订版。

## 一、环境与版本

| 项 | 值 |
|---|---|
| 机器名 | WinSev25Data |
| 分支 | `cursor/spf-waiver-scheme-a-7008` |
| 基线 / 生产 DLL | `1a6c4514161504862bbc5be9f77f6e7e01db7643` |
| 代码 commit（**ZIP / handover**） | **`6b986ddeefd1628027a0785eca2d6cefaf9727f0`**（`6b986dd`） |
| Git 父提交 | `1e5abd22f0ca3fed0a7911907f37a494b93e2dd9`（docs）；功能链 `e2cea2e` → `f56e154`（单测）→ `6b986dd`（`display=all` 恢复） |
| 分支 | **`cursor/spf-waiver-scheme-a-7008`**（非 detached）【已确认】 |
| 基线 / 生产 DLL | `1a6c4514161504862bbc5be9f77f6e7e01db7643` |
| 文档 commit | `7b2436d` 等；**均不含于 ZIP** |

**未部署、未推送、未写库。** 生产运行仍为 **`1a6c451`**。生产库未做 DELETE/UPDATE/TRUNCATE，未改表结构。【已确认】

**作废候选包（勿交付）：** `aifootball-candidate-20261224-e2cea2e-league-cup-filter.zip`（SHA256 `4C6A0DAF…`，recommend `display=all` 误滤）；更早 publish-only `6B6A5B8A…`。【已确认】

### 中文源文件核验

`git show e2cea2e:source/aifootball/src/AiFootBall.Core/Models/RecommendationLeagueScope.cs` 含字面量 **`英超`** 等中文；**无** 字面量 `\uXXXX`。【已确认】（monorepo 根相对路径。）

## 二、冻结候选包

| 项 | 值 |
|---|---|
| ZIP | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-6b986dd-league-cup-filter.zip` |
| SHA256 | **`02BE2303C31998ACD3714BF2B55E0C36B6096A3A4116175B38005A19E55FBBED`** |
| 解压目录（绝对路径） | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-6b986dd-league-cup-filter` |
| ZIP 根级目录 | **`app`、`version`、`_probe`** |
| `version/COMMIT.txt` | `6b986ddeefd1628027a0785eca2d6cefaf9727f0` |
| `version/BUILD.txt` | `bd-handicap-zero-display 2026-12-23 parent=a424adf`（与 **1a6c451** / **6a8db96** 候选一致；**未**沿用 e2cea2e 临时改写）【已确认】 |

打包：只读复制 **`deploy-package`** 的 `app/`、`_probe/` → 在 **`6b986dd`** 上 `dotnet publish` → `app/api` 叠加四核 DLL + `Api.deps.json` + `runtimeconfig.json` + `wwwroot/*.html` → 删除 `appsettings.json`、`jobs.json`、`job-schedules.json`。【已确认】未修改 `deploy-package`。

四核 DLL `ProductVersion`（`app/api`，均为同一 hash）：

| DLL | ProductVersion |
|---|---|
| AiFootBall.Api.dll | `1.0.0+6b986ddeefd1628027a0785eca2d6cefaf9727f0` |
| AiFootBall.Core.dll | `1.0.0+6b986ddeefd1628027a0785eca2d6cefaf9727f0` |
| AiFootBall.Data.dll | `1.0.0+6b986ddeefd1628027a0785eca2d6cefaf9727f0` |
| AiFootBall.Sources.dll | `1.0.0+6b986ddeefd1628027a0785eca2d6cefaf9727f0` |

`app/api` 扁平文件数 **365**（与 6a8db96 参考包一致）。【已确认】

## 三、白名单（完整）

### 3.1 二十一联赛（`AllowedLeagueNames`，精确匹配，FbMatch 主写法）

英超、英冠、德甲、德乙、法甲、法乙、意甲、意乙、西甲、西乙、荷甲、荷乙、瑞典超、巴甲、挪超、葡超、比甲、苏超、丹超、瑞士超、奥甲

### 3.2 推荐别名（`LeagueAliases`，在 `LeagueNames.Resolve` 之后）

| 别名 | 规范名 |
|---|---|
| 巴西甲 | 巴甲 |
| 瑞超 | 瑞典超 |

### 3.3 十一项五大联赛杯赛（`AllowedBigFiveCupNames`）

英联杯、英足总杯、社区盾、德国杯、德超杯、法国杯、法超杯、西班牙杯、西超杯、意杯、意超杯

### 3.4 竞彩 → 模型/白名单对齐（`LeagueNames.Map`，推荐判断前 `Resolve`）

韩职→K1联赛、日乙→日职乙、瑞超→瑞典超、美职足→美职联、芬兰超级联赛→芬超、亚冠→亚冠杯、亚洲冠军乙级联赛→亚冠联2、**英联赛杯→英联杯**、**国王杯→西班牙杯**、**意大利杯→意杯**、日联赛杯→日联杯

说明：前三项与韩/日/瑞等**不在** 21 联赛推荐名单；映射服务于模型分键，`IsAllowed` 仍按规范名与白名单精确匹配。杯赛侧 `英联赛杯` 映射后命中 `英联杯` 白名单。【已确认】

### 3.5 空联赛名

`IsAllowed` 对 `null` / `""` / 空白 → **false**；`IsBlockedForRecommendation` → **true**。精选 `BoardCuratedDisplay.FilterMilk` 记 `reasonCode=league`。【已确认】

**落库 vs 展示：**

- **北单** `BdSpfPickService.BuildAsync`：范围外（含空名）**不生成**，不会写入 `FbBdSpfPick`。【已确认】
- **稳胆** `SteadyPickEngine`：范围外（含空名）入 `Excluded`/`Skipped`，不进 `built.Picks`。【已确认】
- **竞彩大奶** `MilkPickEngine` 漏斗仍不按联赛预滤；`SaveDayAsync` 理论上可写入引擎产出行（含历史库中范围外行）。【已确认】**对外推荐出口**均已按范围过滤（见 3.6），空名**不可作为推荐展示**。【已确认】

单测：`Blocked_EmptyLeagueNameForRecommendation`。【已确认】

### 3.6 推荐出口审计（提示词 §3.6）

| 出口 | 处置 | 说明 |
|---|---|---|
| `GET /api/recommend*`（`display=curated` 默认） | **已过滤** | 精选读落库榜 / `FilterMilkPicks`；`milkTicket` 仅用 `WhereInRecommendationScope(build.Picks)` |
| `GET /api/recommend*`（`display=all`） | **候选全量可见** | `ResolveMilkPicksForDisplay` 返回完整 **`build.Picks`**（`6b986dd`）；`milkTicket` 仍仅范围内注 |
| `GET /api/milk/picks`（默认即 `display=all`） | **已过滤** | **推荐台账**（`FbMilkPick`）；读库后按联赛范围滤，再可选 curated |
| `GET /api/milk/picks?display=curated` | **已过滤** | 精选层含联赛规则 |
| `GET /api/milk/voided` | **已过滤** | 撤榜展示 |
| `GET /api/daily-follow` | **已过滤** | GET 读库后滤 |
| `POST /api/daily-follow/build` | **已过滤** | `DailyFollowService` 分组前滤 |
| `GET /api/bd/spf-picks` | **已过滤** | `GetDayAsync` 最新轮后 steady/reverse 范围滤；curated 再跑 `FilterBdSteady` |
| `GET /api/steady/picks` | **已过滤** | `SteadyPickDay.Picks` 范围滤 |
| `POST /api/steady/preview` 的 `picks` | **已过滤** | `candidates` / `excluded` 保留引擎诊断 |
| `GET /api/milk/gate/backtest` 的 `board` | **已过滤** | 回测板面 |
| `GET /api/milk/counter-candidates` | **未改** | 引擎「未入选」候选判定，非推荐榜 |
| `GET /api/milk/today` | **未改** | 受注场观察候选 |
| `showRows`（recommend 响应） | **未改** | 注释口径为「不出注」展示，非可下注推荐 |
| `GET /api/milk/gate` | **未改** | 闸台账元数据 |
| `GET /api/bd/spf-record`、`GET /api/steady/record` | **未改** | 历史战绩逐注，含范围外旧数据 |
| `GET /api/milk/paper*` | **未改** | 空跑冻结账，非 live 推荐榜 |
| `MilkPickEngine` 漏斗 / `SaveDayAsync` | **未改** | 内部落库与校准；对外由 API/精选/生成层挡住 |

### 3.6.1 `display=all` 与 `6b986dd` 范围

- **`6b986dd` 仅改一处**：`ResolveMilkPicksForDisplayAsync` 在 `display=all` 时恢复 `build.Picks.ToList()`；**未删除** `milkTicket` / `milk/picks` / 北单 / 跟单等推荐出口的 `RecommendationLeagueScope` 过滤。【已确认】
- **`/api/recommend?display=all`**：**候选视图**（当场引擎漏斗），须保持可见 — **本 ZIP 已满足**。
- **`/api/milk/picks` 默认**：**推荐榜**（读库），联赛范围滤 **保留**。

### 3.7 北单 `GetDayAsync` 最新 `CreatedAt` 轮

`BdSpfPickLatestRound.KeepLatestCreatedAtRound` + `BdSpfPickRepository.GetDayAsync`；`BdSpfPickRow.CreatedAt` 由 `BdSpfPickRowDisplay` 承接。【已确认】无需 DDL。【已确认】

**只读库实证**（`tools/sqlrun.ps1`，`dbo.FbBdSpfPick`，`Kind=steady`）：

| PickDate | Distinct CreatedAt | 行数 | 同轮 CreatedAt 是否一致 |
|---|---:|---:|---|
| 2026-12-19 | 2 | 11 | 是：轮1 全体 `2026-12-19 11:40:08`（1 行）；轮2 全体 `2026-12-19 20:40:17`（10 行） |
| 2026-12-23 | 1 | 6 | 是：全体 `2026-12-23 20:40:20`（**单轮**） |

列类型 `datetime2(0)`，库内无毫秒位；同轮行间 `CreatedAt` 完全相同。【已确认】

**运行中进程** `GET /api/bd/spf-picks` 新 `GetDay` 路径：**未测**（未部署候选 DLL）。【未测】

### 3.8 英超夏 / 英超夏季赛

`FbMatch` 有 `英超夏`、`英超夏季赛` 样本；**不在** 21 联赛与 11 杯赛名单 → **不推荐**。【已确认】

## 四、改动文件清单（相对 `source/aifootball`）

| 文件 | 用途 |
|---|---|
| `src/AiFootBall.Core/Models/RecommendationLeagueScope.cs` | 21 联赛 + 11 杯赛白名单、别名、`IsAllowed` / `WhereInRecommendationScope`；空名拒绝 |
| `src/AiFootBall.Core/Models/BdSpfPickLatestRound.cs` | 按 `MAX(CreatedAt)` 保留最新一轮北单行 |
| `src/AiFootBall.Core/Models/BoardCuratedDisplay.cs` | 精选联赛挡板改调 `RecommendationLeagueScope` |
| `src/AiFootBall.Core/Models/LeagueNames.cs` | 国王杯/意大利杯等竞彩名映射 |
| `src/AiFootBall.Data/BdSpfPickRepository.cs` | `GetDayAsync` 最新轮过滤 |
| `src/AiFootBall.Data/BdSpfPickRowDisplay.cs` | 读库行 DTO（含 `CreatedAt`）→ `BdSpfPick` / 展示映射，**不写库** |
| `src/AiFootBall.Sources/BdSpfPickService.cs` | 生成时排除范围外联赛 |
| `src/AiFootBall.Sources/DailyFollowService.cs` | 跟单构建前范围过滤 |
| `src/AiFootBall.Sources/SteadyPickEngine.cs` | 稳胆候选前范围过滤 |
| `src/AiFootBall.Api/Program.cs` | 各推荐 GET/预览出口范围过滤（§3.6） |
| `tests/.../RecommendationLeagueScopeTests.cs` | 白名单、杯赛、别名、空名、精选联动 |
| `tests/.../BdSpfPickLatestRoundTests.cs` | 双轮丢弃早批、单轮保留 |
| `tests/.../BoardCuratedDisplayTests.cs` | 精选联赛规则（英超等） |
| `tests/.../LeagueNamesTests.cs` | 国王杯/意大利杯映射 |
| `tests/.../SpfJqCapDecoupleTests.cs`、`SpfWaiverSchemeATests.cs` | 联赛名改为白名单内写法 |

**handover 代码线：** `6a8db96` → **`e2cea2e`**（空名、API 推荐出口滤）→ **`f56e154`**（单测桩联赛名，仅 tests）→ **`6b986dd`**（recommend `display=all` 候选恢复）。

未改：`MilkPickEngine` 漏斗常量、T=1.25、结算、出票开关、spf-lessons / aleague 技能阈值。【已确认】

## 五、无库单测

```text
dotnet test tests/AiFootBall.Tests/AiFootBall.Tests.csproj -c Release --filter "FullyQualifiedName!~FitTraceDb"
```

在 commit **`6b986dd`** 上执行（`FullyQualifiedName!~FitTraceDb`）：

| 结果 | 数量 |
|---|---:|
| 通过 | **1691** |
| 失败 | **3** |
| 总计 | **1694** |

失败 **3 条与基线相同**（非联赛范围回归）：

1. `JcOddsIndexStartupTests.Startup_List_Has_No_Return_Then_Later_Batch`
2. `MilkPickTests.Goals_OddsAndProbabilityFloors_BothApply`
3. `JingcaiOfficialPathTests.Selector_keeps_the_first_tie_and_skips_non_positive_ev`

说明：`SpfJqCapDecoupleTests` 已为测试桩补 `LeagueName=英超`（commit `f56e154`，仅单测，DLL 与 ZIP 不变）。【已确认】

### 单测断言摘要

| 测试类 | 断言要点 |
|---|---|
| `RecommendationLeagueScopeTests` | 21 联赛、`巴西甲/瑞超` 别名、杯赛+`英联赛杯/国王杯/意大利杯`、希腊超/澳超等挡、`苏超`≠`苏冠`、**空名挡**、`FilterMilk`/`FilterBd` 荷乙意乙 |
| `BdSpfPickLatestRoundTests` | 2026-12-19 早轮丢弃、单轮不变 |
| `BoardCuratedDisplayTests` | 精选 max、联赛挡与范围内放行 |
| `LeagueNamesTests` | 国王杯→西班牙杯、意大利杯→意杯 |

## 六、已确认 / 推断 / 未测

| 分类 | 说明 |
|---|---|
| **已确认** | 生产 DLL `1a6c451`；handover 代码 **`6b986ddeefd1628027a0785eca2d6cefaf9727f0`**；ZIP SHA256 **`02BE2303C31998ACD3714BF2B55E0C36B6096A3A4116175B38005A19E55FBBED`**；中文源非 `\u` 转义；空名不通过 `IsAllowed`；只读 SQL 两轮/单轮 `CreatedAt`；未部署/未推送/未写库；DDL 不需要 |
| **推断** | 候选 DLL 替换生产后 §3.6 出口与北单读榜与单测一致；库内旧范围外行仍存但不再从推荐 API 露出 |
| **未测** | 运行中 API 进程上 `GET /api/bd/spf-picks` 端到端；SQL2025Test 隔离环境 HTTP；重新跑生成作业 |

## 七、待隔离环境复验

候选包就绪：希腊杯/苏冠等不出现在推荐出口；荷乙/意乙可进精选；2026-12-19 读榜仅 `20:40:17` 轮。