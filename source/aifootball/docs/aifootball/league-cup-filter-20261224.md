# 北单 / 竞彩联赛与杯赛推荐范围（league-cup-filter）

## 一、环境与版本

| 项 | 值 |
|---|---|
| 机器名 | WinSev25Data |
| 分支 | `cursor/spf-waiver-scheme-a-7008` |
| 父提交 | `1a6c4514161504862bbc5be9f77f6e7e01db7643` |
| 新 commit（全长） | `6a8db960ca67686f6d138dbe322cee76bb972418` |

开工前复核：开发 HEAD 与生产四核心 DLL 的 ProductVersion 均为 **`1a6c451`**。【已确认】

**未部署、未推送。** 生产运行仍为 **`1a6c4514161504862bbc5be9f77f6e7e01db7643`**。生产库未做 DELETE/UPDATE/TRUNCATE，未改表结构。【已确认】

## 二、冻结候选包

| 项 | 值 |
|---|---|
| ZIP 完整路径 | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-6a8db96-league-cup-filter.zip` |
| SHA256 | `571F9F108AAF25390F15FFF3D3FDD26B6CF5CC957AD7B0289F815C43F09FFD97` |
| 解压目录完整路径 | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-6a8db96-league-cup-filter` |

ZIP 根目录为 `app/`、`version/`、`_probe/`。`app/api` 已排除 `appsettings.json`、`jobs.json`、`job-schedules.json`。【已确认】

### 四个核心 DLL 的 ProductVersion

| DLL | ProductVersion |
|---|---|
| AiFootBall.Api.dll | `1.0.0+6a8db960ca67686f6d138dbe322cee76bb972418` |
| AiFootBall.Core.dll | `1.0.0+6a8db960ca67686f6d138dbe322cee76bb972418` |
| AiFootBall.Data.dll | `1.0.0+6a8db960ca67686f6d138dbe322cee76bb972418` |
| AiFootBall.Sources.dll | `1.0.0+6a8db960ca67686f6d138dbe322cee76bb972418` |

`version/COMMIT.txt`：`6a8db960ca67686f6d138dbe322cee76bb972418`【已确认】

## 三、规则实现摘要

### 3.1 统一范围判断 `RecommendationLeagueScope`

- **21 联赛**：精确匹配 FbMatch 主写法（含 `巴甲`、`瑞典超` 等）；竞彩别名经 `LeagueNames.Resolve` 后再经 `LeagueAliases`（`巴西甲`→`巴甲`、`瑞超`→`瑞典超`）。
- **11 大五大杯赛**：`英联杯、英足总杯、社区盾、德国杯、德超杯、法国杯、法超杯、西班牙杯、西超杯、意杯、意超杯`；竞彩 `英联赛杯`→`英联杯`（`LeagueNames`）、`国王杯`→`西班牙杯`、`意大利杯`→`意杯`。
- **不用子串白名单**；`苏超` 与 `苏冠` 等靠精确名区分。
- **联赛名为空**：精选层不挡（与旧版 `IsCuratedLeagueBlocked` 对空名行为一致）；生成层北单场次通常带联赛名。

### 3.2 英超夏 / 英超夏季赛

【已确认】只读库：`FbMatch` 中 `英超夏` 6 场、`英超夏季赛` 1 场；样本为季前热身（如 2025-08 曼联对埃弗顿、2026-07 利物浦对桑德兰），**不是**常规「英超」联赛表写法。

**判定：不推荐**（不在 21 联赛精确名单，也不在大五大杯赛名单）。【已确认】

### 3.3 接入点

| 位置 | 作用 |
|---|---|
| `RecommendationLeagueScope.cs` | 白名单与别名源 |
| `BoardCuratedDisplay.IsCuratedLeagueBlocked` | 北单/竞彩精选共用 |
| `BdSpfPickService.BuildAsync` | 北单生成时排除范围外，不落库 |
| `BdSpfPickRepository.GetDayAsync` | 按 `CreatedAt` 取当日最新一整轮 |
| `BdSpfPickLatestRound.cs` | 最新轮过滤（可单测） |
| `LeagueNames.cs` | 新增国王杯/意大利杯映射（模型对齐） |

**竞彩漏斗**：`MilkPickEngine` 入漏斗仍不按联赛预滤；**对外推荐**经精选 / 默认 curated 展示路径过滤。【推断】与任务「对外不能出现名单外」一致；`display=all` 的 `/api/milk/picks` 仍返回引擎全量候选，**不作推荐榜**。【已确认】源码行为未改坏 `PublishedRunSql` 逻辑。

### 3.4 北单最新一轮

- **识别**：同一 `PickDate` 下全体 `steady`/`reverse` 行共享同一 job 写入时刻；`CreatedAt` 相同即同一轮。【已确认】复检报告与 `SaveDayAsync` 行为。
- **读取**：`GetDayAsync` 在映射前对行集执行 `MAX(CreatedAt)` 过滤。【已确认】
- **库实证**（只读）：`PickDate=2026-12-19` steady 两批 `11:40:08`（1 行）与 `20:40:17`（10 行）；修改后逻辑应只保留晚批。【已确认】
- **结构变更**：**不需要**；表上已有 `CreatedAt`（`EnsureTableAsync`）。【已确认】

## 四、改动文件清单（相对 `source/aifootball`）

见第三节表；单测见 `RecommendationLeagueScopeTests`、`BdSpfPickLatestRoundTests`，并调整 `BoardCuratedDisplayTests`、`LeagueNamesTests`、精选相关测试联赛名。

未改：`MilkPickEngine` 漏斗、T=1.25、结算、出票开关、`aifootball-spf-lessons` / `aifootball-aleague` 中的阈值与技能常量。【已确认】

## 五、无库单测

```text
dotnet test tests/AiFootBall.Tests/AiFootBall.Tests.csproj -c Release --filter "FullyQualifiedName!~FitTraceDbTests"
```

| 结果 | 数量 |
|---|---:|
| 通过 | **1688** |
| 失败 | **3** |
| 总计 | **1691** |

相对基线（1625 / 3 / 1628）：新增用例均通过；失败仍为原 3 条：

1. `JcOddsIndexStartupTests.Startup_List_Has_No_Return_Then_Later_Batch`
2. `MilkPickTests.Goals_OddsAndProbabilityFloors_BothApply`
3. `JingcaiOfficialPathTests.Selector_keeps_the_first_tie_and_skips_non_positive_ev`

## 六、已确认 / 推断 / 未测

| 分类 | 说明 |
|---|---|
| **已确认** | 基线 HEAD/生产 DLL `1a6c451`；本 commit `6a8db96`、父 `1a6c451`；ZIP/SHA256/解压目录；四 DLL ProductVersion；`CreatedAt` 最新轮无需改表；2026-12-19 两轮只读实证；英超夏名称样本；未部署/未推送/生产库未改 |
| **推断** | SQL2025Test 隔离环境复验通过后，生产按候选包换 DLL 即可生效；`display=all` 仍可见漏斗全量候选 |
| **未测** | SQL2025Test 上 HTTP 端到端、重新生成北单/竞彩推荐任务、跟单 `daily-follow` 是否需同步过滤；**无库单测不得写成真实验收** |

## 七、待 SQL2025Test 复验

候选包已冻结，待在隔离库与进程上验证：北单/竞彩精选不再出现希腊杯/苏冠等；荷乙/意乙可进精选；2026-12-19 读榜不混入早轮已结算行。
