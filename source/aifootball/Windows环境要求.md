# 验收环境

在 Windows 上运行。需要已安装的 .NET 8 SDK。数据库回归只在 SQL2025Test 机器和实例上执行。下一轮点名的新库是 `AiFootBall_Accept_20261120v5`。本机没有创建它，也没有连接它。执行前必须把环境变量 `AIFOOTBALL_ACCEPT_AUTHORIZED` 设成这同一个名字，并先确认该库不存在。`AiFootBall_Accept_20261119v2`、`AiFootBall_Accept_20261120v3` 和 `AiFootBall_Accept_20261120v4` 都已经存在，不得复用、清空或删除。指定库若已经存在，执行器停止。隔离 API 先执行 `db/00_isolate_base.sql`，再执行启动清单；这一步失败时进程退出，不把 `/api/health` 记成通过。

不要在 WINSEV25DATA 上跑数据库测试，也不要在这台机器上启动隔离 API。不要连接生产库 AiFootBall，不要连接旧库 AiFootBall_FitTrace_Test，不要请求生产地址或 5088 端口。

隔离执行只在 SQL2025Test 上、并且新库名已经授权之后发生。它先跑 14 项数据库测试。这 14 项不是三类竞彩链路。再发布并启动一个真实 API 进程，只监听 `http://127.0.0.1:5099`，作业总开关关闭。`/api/health` 和 `/api/isolate/db` 只说明进程和库名，不能代替链路。链路是 `POST /api/isolate/jingcai-chains` 写入竞彩大奶（比分、总进球）、竞彩胜平负、竞彩让球胜平负，再用 `GET /api/milk/picks`、`GET /api/milk/board-status`、`GET /api/recommend/history` 读取，并用 `POST /api/recommend/settle` 结算。北单接口不在这三条里。本机如果不是 SQL2025Test，或者没有授权，执行器在连接之前拒绝。

无库回归在干净目录执行：

`dotnet test tests\AiFootBall.Tests\AiFootBall.Tests.csproj -c Release --filter FullyQualifiedName!~FitTraceDbTests`

测试定位验收包内的源码、夹具和旧 Core，不使用开发机的 `deploy-package` 或桌面上的候选目录。

验收包根目录的 `验收包根定位.ps1` 只编译 Data 项目并清点内嵌 SQL。它不读取生产配置，也不连接数据库。`db` 目录必须和 `src` 一起放在验收包根下。待审脚本在 `sql\pending`，旧 Core 基线在 `fixtures\legacy-82c93bce`，脱敏且默认关闭的作业夹具在 `fixtures\jobs.default-off.json`。这些路径都在验收包内。

本轮没有部署，没有切换线上算法，也没有删除生产目录里的旧实现。
