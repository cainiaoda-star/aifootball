# 把源码 publish 出来的程序集同步到部署包，并重启 API 计划任务。
#
# 2026-11-05 加。这个迁移包的 app\api 里混着自包含运行时文件（coreclr.dll 等），
# 但 runtimeconfig.json 写的是框架依赖，apphost（AiFootBall.Api.exe）因此找不到运行时，
# 只能由 dotnet 宿主启动（见 boot-api.bat）。所以部署不能整目录覆盖，
# 只替换业务程序集 + deps.json，其余运行时文件原样保留。
#
# 用法：
#   powershell -NoProfile -File .\deploy-api.ps1

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'source\aifootball'
$dep = Join-Path $root 'deploy-package'
$api = Join-Path $dep 'app\api'
$pub = Join-Path $env:TEMP 'aifootball-pub-api'

$files = @(
    'AiFootBall.Api.dll',
    'AiFootBall.Core.dll',
    'AiFootBall.Data.dll',
    'AiFootBall.Sources.dll',
    'AiFootBall.Api.deps.json'
)

# 前端也一起同步：publish 出来的 wwwroot 是全新的，但目标目录的 uploads\ 是用户上传的截图，
# 只能覆盖文件、不能删同目录的多余项，所以用逐文件复制而不是整目录镜像。
$webFiles = @('index.html', 'summary.html', 'lotto-d3.html')

Write-Output '== 1/4 发布 =='
# 新装的 SDK 不一定在当前进程的 PATH 里（winget 装完只刷新了系统变量），固定路径兜底。
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }
& $dotnet publish (Join-Path $src 'src\AiFootBall.Api\AiFootBall.Api.csproj') -c Release -o $pub --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "publish 失败（exit $LASTEXITCODE）" }

Write-Output '== 2/4 停止服务 =='
Stop-ScheduledTask -TaskName 'AiFootBall-API' -ErrorAction SilentlyContinue
foreach ($c in Get-NetTCPConnection -LocalPort 5088 -State Listen -ErrorAction SilentlyContinue) {
    Stop-Process -Id $c.OwningProcess -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Seconds 2

# 留一份旧程序集，回滚就是把 logs\api-dll-backup-* 拷回 app\api 再启动。
$bak = Join-Path $dep ('logs\api-dll-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $bak -Force | Out-Null
foreach ($n in $files) {
    $f = Join-Path $api $n
    if (Test-Path $f) { Copy-Item $f -Destination $bak -Force }
}
Write-Output "   旧程序集备份：$bak"
$oldCore = Join-Path $bak 'AiFootBall.Core.dll'
$oldHash = if (Test-Path $oldCore) { (Get-FileHash $oldCore -Algorithm SHA256).Hash.Substring(0, 8) } else { 'fresh' }

Write-Output '== 3/4 替换程序集 =='
foreach ($n in $files) {
    Copy-Item (Join-Path $pub $n) -Destination (Join-Path $api $n) -Force
}
foreach ($n in $webFiles) {
    $f = Join-Path $pub "wwwroot\$n"
    if (Test-Path $f) { Copy-Item $f -Destination (Join-Path $api "wwwroot\$n") -Force }
}

# 作业清单（2026-11-10 起从 appsettings.json 拆出，因为那份文件含连接串、被 git 忽略）。
# 这是唯一的作业来源，没拷过去就等于 0 个作业 —— 而 0 个作业的站点看起来完全正常：
# 页面能开、日志不报、只是什么都不采。所以这里宁可让部署失败。
$jobFile = 'jobs.json'
$jobSrc = Join-Path $pub $jobFile
if (-not (Test-Path $jobSrc)) { throw "publish 输出里没有 $jobFile，拒绝部署（否则作业清单会静默缺失）" }
Copy-Item $jobSrc -Destination (Join-Path $api $jobFile) -Force
Write-Output "   作业清单已同步：$jobFile"

Write-Output '== 4/4 启动并探活 =='
Start-ScheduledTask -TaskName 'AiFootBall-API'
Start-Sleep -Seconds 14

$conn = Get-NetTCPConnection -LocalPort 5088 -State Listen -ErrorAction SilentlyContinue
if (-not $conn) {
    Write-Output '!! 端口未监听，日志尾部：'
    Get-Content (Join-Path $dep 'logs\api.log') -Tail 20
    exit 1
}

try {
    $code = (Invoke-WebRequest 'http://127.0.0.1:5088/' -UseBasicParsing -TimeoutSec 10).StatusCode
    Write-Output "   PID=$((@($conn)[0]).OwningProcess)  / => HTTP $code"
} catch {
    Write-Output "   PID=$((@($conn)[0]).OwningProcess)  但探活失败：$($_.Exception.Message)"
    exit 1
}

# 部署历史（2026-11-13 加，同日补全）。
# 起因：11-13 一天部署了四次，事后要回答「几点、哪个提交、哪个构建上了线」时，
# logs\api-dll-backup-* 只留了**旧** dll，没有任何一行记下提交与执行时间——
# 结果只能靠文件时间戳倒推，还答不出是谁触发的。
# 现在每行记：时间 / HEAD / 旧 coreHash / 新 coreHash / PID / 备份目录 / 触发者 / health.build。
# 回滚 = 把 bak 目录里的 dll 拷回 app\api 再启动；用 old coreHash 能核对回滚的是哪一版。
#
# 2026-11-13 16:0x 修两处：`git` 不在 PowerShell 的 PATH 里（head 恒 unknown）
# 与 `$conn` 是多元素数组（pid 记成 System.Object[]）。HEAD 改为「git 取不到就直接读 .git\HEAD」。
$corePath = Join-Path $api 'AiFootBall.Core.dll'
$coreHash = if (Test-Path $corePath) { (Get-FileHash $corePath -Algorithm SHA256).Hash.Substring(0, 8) } else { 'missing' }
$head = ''
try { $head = ((& git -C $root rev-parse --short HEAD) | Select-Object -First 1) } catch { }
if (-not $head) {
    try {
        $gitHead = Join-Path $root '.git\HEAD'
        if (Test-Path $gitHead) {
            $ref = (Get-Content $gitHead -TotalCount 1).Trim()
            if ($ref -like 'ref: *') {
                $refPath = Join-Path $root ('.git\' + ($ref.Substring(5) -replace '/', '\'))
                if (Test-Path $refPath) {
                    $sha = (Get-Content $refPath -TotalCount 1).Trim()
                    if ($sha.Length -ge 7) { $head = $sha.Substring(0, 7) }
                }
            } elseif ($ref.Length -ge 7) { $head = $ref.Substring(0, 7) }
        }
    } catch { }
}
if (-not $head) { $head = 'unknown' }

# 触发者：部署脚本的直接父进程（人工终端 / 计划任务 / 智能体会话壳）。
$trigger = 'unknown'
try {
    $me = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $PID) -ErrorAction SilentlyContinue
    if ($me) {
        $par = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $me.ParentProcessId) -ErrorAction SilentlyContinue
        if ($par) { $trigger = $par.Name + '#' + $par.ProcessId }
    }
} catch { }

$build = 'n/a'
try { $build = (Invoke-RestMethod 'http://127.0.0.1:5088/api/health' -TimeoutSec 30).build } catch { $build = 'health-err' }

$pidn = (@($conn)[0]).OwningProcess
$hist = Join-Path $dep 'logs\deploy-history.log'
Add-Content -Path $hist -Value ("{0}  head={1}  old={2}  new={3}  build={4}  pid={5}  bak={6}  trigger={7}" -f `
    (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $head, $oldHash, $coreHash, $build, $pidn, (Split-Path $bak -Leaf), $trigger)
Write-Output "   部署历史已追加：$hist"
