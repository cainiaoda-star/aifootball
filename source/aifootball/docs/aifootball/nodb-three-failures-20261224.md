# 无库三失败修复（nodb-three-failures）

**编码：** UTF-8 无 BOM（首字节 `23 20`）。**日期：** 2026-12-24（UTC+8）。

## 一、环境与边界

| 项 | 值 |
|---|---|
| 机器名 | WinSev25Data |
| 分支 | `cursor/spf-waiver-scheme-a-7008` |
| 功能基线 | `cd309f07245b407772ad7c1f86cd484b46dd4673`（北单最新一轮 ≤1 秒合并；本任务未改其读写与联赛范围） |
| 生产 DLL | `1a6c4514161504862bbc5be9f77f6e7e01db7643`（**未部署**） |
| 约束 | 未推送、未改 `deploy-package`、未在生产库执行脚本；`15_jc_odds_index.sql` 未改 |

## 二、三处失败与修复（commit `6f89219`）

| # | 失败用例 | 改动 |
|---|---|---|
| 1 | `MilkPickTests.Goals_OddsAndProbabilityFloors_BothApply` | 断言改为 `Assert.Contains("2")`：2026-11-21 起总进球八档进候选，JQ「2」@3.45 不再因赔率 &lt;4.0 排除；仍排除「7」（概率门槛）、保留「3」与概率和 ≤1。未改 `MilkPickEngine`。 |
| 2 | `JingcaiOfficialPathTests.Selector_keeps_the_first_tie_and_skips_non_positive_ev` | 总进球段期望改为 `"2"` @8（正期望中取模型概率最高）；补一段全负期望 `Assert.Empty`。未改 `JingcaiOfficialSave.Select`。 |
| 3 | `JcOddsIndexStartupTests.Startup_List_Has_No_Return_Then_Later_Batch` | `25_lotto_d3_schema.sql`：去掉单独 `RETURN` 批；各 GO 批在 `IF OBJECT_ID(LotteryType) IS NOT NULL`（引用 `LotteryDraw` 的表再加 `LotteryDraw`）内 `CREATE`。`25_lotto_d3_seed.sql`：依赖表存在时同批 `MERGE`/`INSERT`，不用 `RETURN`。注释避免字面量 `RETURN` 触发静态检查。 |

## 三、无库单测

```text
dotnet test tests/AiFootBall.Tests/AiFootBall.Tests.csproj -c Release --filter "FullyQualifiedName!~FitTraceDb"
```

| 结果 | 数量 |
|---|---:|
| 通过 | **1696** |
| 失败 | **0** |
| 总计 | **1696** |

**TRX 绝对路径：**

`D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\source\aifootball\tests\AiFootBall.Tests\TestResults\nodb-three-failures-20261224.trx`

（同目录 `nodb-three-failures-20261224.log` 为当次控制台摘录。）

## 四、冻结候选包（功能 commit，未因本报告重打 ZIP）

| 项 | 值 |
|---|---|
| **候选 commit** | `6f892198a2bc92b5f54c350d032fd89d883c30ff`（`6f89219`） |
| **父提交** | `4836412da2760ab042d025b8547e461ed79721dc`（文档）；链上含 `cd309f0` |
| **ZIP** | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-6f89219-nodb-three-failures.zip` |
| **SHA256** | `4BC1AEB997E46913B8516D06C174615C3EF6E92B6BE55AF3A59A5D0CED34D380` |
| **解压目录** | `D:\Setup\AiFootball_迁移包_20261104\WB_AiFootball_代码迁移_261104\release-candidates\aifootball-candidate-20261224-6f89219-nodb-three-failures` |
| **ZIP 根** | `app`、`version`、`_probe`（已排除 `appsettings.json`、`jobs.json`、`job-schedules.json`） |
| **BUILD.txt** | `bd-handicap-zero-display 2026-12-23 parent=a424adf` |
| **COMMIT.txt** | `6f892198a2bc92b5f54c350d032fd89d883c30ff` |

**四核 DLL `ProductVersion`（`app/api`，本机读取）：**

| DLL | ProductVersion |
|---|---|
| AiFootBall.Core.dll | `1.0.0+6f892198a2bc92b5f54c350d032fd89d883c30ff` |
| AiFootBall.Data.dll | `1.0.0+6f892198a2bc92b5f54c350d032fd89d883c30ff` |
| AiFootBall.Sources.dll | `1.0.0+6f892198a2bc92b5f54c350d032fd89d883c30ff` |
| AiFootBall.SaveChain.dll | `1.0.0+6f892198a2bc92b5f54c350d032fd89d883c30ff` |

打包方式：只读复制 `deploy-package` 的 `app/`、`_probe/`、`version/` → `dotnet publish` → 叠加四核 DLL + `AiFootBall.Api.deps.json` + `AiFootBall.Api.runtimeconfig.json` + `wwwroot/*.html`。【已确认】未改 `deploy-package`。

## 五、已确认 / 推断 / 未测

| 分类 | 说明 |
|---|---|
| **已确认** | `6f89219` 上无库 1696/1696；上述四文件 diff；候选 ZIP 哈希与四 DLL 版本为本机当时冻结值；生产仍为 `1a6c451`、未部署 |
| **推断** | 库上缺 `LotteryType`/`LotteryDraw` 时 lotto 25 号对应批不执行 DDL/DML，与旧「整脚本提前返回」意图一致 |
| **未测** | 隔离库手工执行 `25_lotto_d3_schema.sql` / `25_lotto_d3_seed.sql`；**cd309f0 与本包须在 SQL2025Test 联合验收**；生产 HTTP 端到端 |

## 六、后续

北单跨秒（`cd309f0`）与本候选应一并上 SQL2025Test 后再考虑替换生产。生产未部署。
