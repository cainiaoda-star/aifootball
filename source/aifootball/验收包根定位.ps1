# 在验收包根目录运行。需要 Windows 和已安装的 .NET 8 SDK。
# 它只编译 Data 项目并清点内嵌 SQL，不连接数据库，不读取生产配置。
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $here 'src\AiFootBall.Data\AiFootBall.Data.csproj'
if (-not (Test-Path -LiteralPath $project)) { throw "找不到 $project。请在验收包根目录运行。" }
$pending = Join-Path $here 'sql\pending\2026-11-15_milk_model_fit.sql'
if (-not (Test-Path -LiteralPath $pending)) { throw "找不到 $pending。待审脚本必须在验收包内。" }
$legacy = Join-Path $here 'fixtures\legacy-82c93bce\AiFootBall.Core.dll'
if (-not (Test-Path -LiteralPath $legacy)) { throw "找不到 $legacy。旧 Core 基线必须在验收包内。" }
$jobs = Join-Path $here 'fixtures\jobs.default-off.json'
if (-not (Test-Path -LiteralPath $jobs)) { throw "找不到 $jobs。" }
$jobsText = Get-Content -LiteralPath $jobs -Raw
if ($jobsText -notmatch '"Enabled": false') { throw '作业夹具没有默认关闭。' }
if ($jobsText -match 'Password=') { throw '作业夹具含有口令。' }
$out = Join-Path $here 'obj-resource-check'
dotnet build $project -c Release -o $out --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$probe = Join-Path $here 'tools\SqlResourceProbe\SqlResourceProbe.csproj'
dotnet run --project $probe -c Release -- (Join-Path $out 'AiFootBall.Data.dll')
