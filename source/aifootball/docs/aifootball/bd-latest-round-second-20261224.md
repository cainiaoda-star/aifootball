# 北单最新一轮 CreatedAt 跨秒修复（bd-latest-round-second）

**编码：** UTF-8 无 BOM（首字节 `23 20`）。**日期：** 2026-12-24（UTC+8）。

## 一、环境与边界

| 项 | 值 |
|---|---|
| 机器名 | WinSev25Data |
| 分支 | `cursor/spf-waiver-scheme-a-7008` |
| 基线候选 | `6b986ddeefd1628027a0785eca2d6cefaf9727f0` |
| 开工前核对 | `src` / `tests` 相对 `6b986dd` **无差异**（HEAD 仅含文档与 `03fe19b` 自动同步后再加本修复）【已确认】 |
| 生产 DLL | `1a6c4514161504862bbc5be9f77f6e7e01db7643`（**未部署**） |
| 约束 | 未推送、未写库、未改 `deploy-package`、**无 DDL** |

## 二、问题与数据依据（只读库）

**现象（SQL2025Test / 隔离库，已确认）：** `GetDayAsync` 经 `BdSpfPickLatestRound.KeepLatestCreatedAtRound` 只保留 `CreatedAt == MAX(CreatedAt)` 的行。同一次 `SaveDayAsync` 逐行 INSERT 且列默认 `SYSDATETIME()` 时，跨秒会导致同一轮 steady/reverse 被拆开（例：2026-11-21 `11:41:23` 两行 steady 丢弃）。

**本机 AiFootBall 只读核对**（`tools/sqlrun.ps1`，`dbo.FbBdSpfPick`，不写库）：

| PickDate | CreatedAt 序列 | 相邻间隔（秒） |
|---|---|---|
| 2026-11-21 | 11:41:23（2 行 steady）→ 11:41:24（13 行） | **1** |
| 2026-12-19 | 11:40:08 → 20:40:17 | **32409** |
| 2026-12-23 | 20:40:20（6 行） | 单戳 |

**全库相邻 distinct CreatedAt 间隔直方图（按 PickDate）：** 仅 **1**（1 次）与 **32409**（1 次）。【已确认】

**归组规则（读取侧）：** 从当日最大 `CreatedAt` 起，向更早时间合并**相邻落库时刻间隔 ≤ 1 秒**的所有时间戳，保留这些戳上的全部行（steady + reverse）。间隔 &gt; 1 秒则视为更早一轮，不合并。常量 `BdSpfPickLatestRound.MaxIntraSaveCreatedAtGapSeconds = 1`，依据为上表而非额外拍脑袋窗口。【已确认】

**写入侧（新保存）：** `SaveDayAsync` 在事务内一次取 `CAST(SYSDATETIME() AS datetime2(0))`，本批 INSERT 共用 `CreatedAt`，避免新数据再跨秒。【已确认】历史行仍靠读取侧 ≤1 秒合并。

## 三、代码改动

| 文件 | 变更 |
|---|---|
| `BdSpfPickLatestRound.cs` | 最新一轮按 ≤1 秒链式合并时间戳，不再要求秒级精确相等 |
| `BdSpfPickRepository.SaveDayAsync` | 显式写入统一 `CreatedAt` |
| `BdSpfPickLatestRoundTests.cs` | +2 用例（2026-11-21 跨秒、名单内联赛保留）；保留 2026-12-19 / 单轮 |

未改：联赛范围、精选、`display=all` 候选视图、竞彩最新 success 快照、英超夏/英超夏季赛判断。【已确认】

## 四、无库单测

```text
dotnet test tests/AiFootBall.Tests/AiFootBall.Tests.csproj -c Release --filter "FullyQualifiedName!~FitTraceDb"
```

| 结果 | 数量 |
|---|---:|
| 通过 | **1693** |
| 失败 | **3** |
| 总计 | **1696** |

失败仍为基线 3 条（非本次回归）：

1. `JcOddsIndexStartupTests.Startup_List_Has_No_Return_Then_Later_Batch`
2. `MilkPickTests.Goals_OddsAndProbabilityFloors_BothApply`
3. `JingcaiOfficialPathTests.Selector_keeps_the_first_tie_and_skips_non_positive_ev`

## 五、冻结候选包

| 项 | 值 |
|---|---|
| **候选 commit** | `cd309f07245b407772ad7c1f86cd484b46dd4673`（`cd309f0`） |
| **父提交** | `03fe19bb1f12a92a5e25f4379378fd378b2fceba`（自动同步）；功能父链含 `6b986dd` |
| **ZIP** | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-cd309f0-bd-latest-round-second.zip` |
| **SHA256** | `41C99765A684290C41FFDC78DEBF4CBC5B5C975DAA5C86DADA29C15993F93961` |
| **解压目录** | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-cd309f0-bd-latest-round-second` |
| **ZIP 根** | `app`、`version`、`_probe` |
| **BUILD.txt** | `bd-handicap-zero-display 2026-12-23 parent=a424adf`（与 6b986dd 候选一致） |
| **COMMIT.txt** | `cd309f07245b407772ad7c1f86cd484b46dd4673` |

四核 DLL `ProductVersion`（`app/api`）：均为 **`1.0.0+cd309f07245b407772ad7c1f86cd484b46dd4673`**。

打包：deploy-package 叠发布（同 6b986dd 方法）；已排除 `appsettings.json`、`jobs.json`、`job-schedules.json`。【已确认】

## 六、已确认 / 推断 / 未测

| 分类 | 说明 |
|---|---|
| **已确认** | 问题根因（精确秒匹配 + 逐行默认时间）；只读间隔直方图；读取 ≤1 秒合并 + 写入统一戳；2026-12-19 单测仍只留晚轮；生产仍为 `1a6c451`；无 DDL |
| **推断** | SQL2025Test 复验 2026-11-21 跨秒行将回到最新一轮；未来若出现 2～数百秒间隔的「两轮紧邻」，需再核对直方图（当前库无此样本） |
| **未测** | 隔离/生产 HTTP 端到端；**重新生成北单/竞彩并验证名单外联赛不落推荐**（今日 SQL2025Test 无可重生成场次，与 6b986dd 报告一致）；生产部署 |