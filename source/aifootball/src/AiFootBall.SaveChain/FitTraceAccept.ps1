# FitTraceAccept.ps1
# 开发机只做静态检查，不执行本脚本，也不连接 SQL Server。
# 默认 Windows 集成认证。SQL 口令认证才需要 FITTRACE_SQL_PASSWORD。
# 不删除库、不删除重试任务、不操作生产目录、生产作业或生产 API。
param(
    [string]$Server,
    [string]$SqlServerName,
    [string]$Machine,
    [ValidateSet('Integrated', 'Sql')][string]$Auth = 'Integrated',
    [string]$User,
    [switch]$SelfTest
)

function Redact([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return '' }
    $pattern = 'Password' + '=[^;''"\s]+'
    $marked = 'Password=REDACTED'
    return [regex]::Replace($text, $pattern, $marked)
}

function Format-ProcessArgument([string]$Value) {
    if ([string]::IsNullOrEmpty($Value)) { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $slashes = 0
    foreach ($ch in $Value.ToCharArray()) {
        if ($ch -eq '\') { $slashes++; continue }
        if ($ch -eq '"') {
            [void]$sb.Append(('\' * ($slashes * 2 + 1)))
            [void]$sb.Append('"')
            $slashes = 0
            continue
        }
        if ($slashes -gt 0) { [void]$sb.Append(('\' * $slashes)); $slashes = 0 }
        [void]$sb.Append($ch)
    }
    if ($slashes -gt 0) { [void]$sb.Append(('\' * ($slashes * 2))) }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function Add-Result($name, [int]$expected, [int]$actual, [string]$database, [string]$note, $state) {
    $sales = $null
    $history = $null
    $readError = $null
    $first = $null
    $retry = $null
    $taskStatus = $null
    $taskRun = $null
    $picks = $null
    $runs = $null
    $tasks = $null
    if ($null -ne $state) {
        $sales = $state.SalesDate
        $history = $state.HistoricalSuccessRows
        $readError = $state.ReadError
        $first = $state.FirstFailedRunId
        $retry = $state.RetryResultRunId
        $taskStatus = $state.FinalTaskStatus
        $taskRun = $state.FinalTaskResultRunId
        $picks = $state.OfficialPicks
        $runs = $state.Runs
        $tasks = $state.Tasks
    }
    $exit = $actual
    if (-not [string]::IsNullOrWhiteSpace([string]$readError)) {
        $exit = 3
        $note = "SQL结果没有解析成完整状态，不把空字段当成核对通过。$readError $note"
    }
    $script:results.Add([pscustomobject]@{
        Name = $name; Expected = $expected; Exit = $exit; Database = $database; Note = $note
        SalesDate = $sales
        FirstFailedRunId = $first
        RetryResultRunId = $retry
        FinalTaskStatus = $taskStatus
        FinalTaskResultRunId = $taskRun
        OfficialPicks = $picks
        HistoricalSuccessRows = $history
        ReadError = $readError
        Runs = $runs
        Tasks = $tasks
    }) | Out-Null
}

function Format-SummaryLine($row) {
    return '{0} expected={1} exit={2} db={3} sales={4} firstFailed={5} retryRun={6} task={7} resultRun={8} picks={9} history={10} readError={11}' -f `
        $row.Name, $row.Expected, $row.Exit, $row.Database, $row.SalesDate, $row.FirstFailedRunId, $row.RetryResultRunId, `
        $row.FinalTaskStatus, $row.FinalTaskResultRunId, $row.OfficialPicks, $row.HistoricalSuccessRows, $row.ReadError
}

function Convert-ResultsJson($rows) {
    Add-Type -AssemblyName System.Web.Extensions
    $ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $ser.MaxJsonLength = 67108864
    $items = New-Object System.Collections.Generic.List[object]
    foreach ($row in $rows) {
        $runItems = New-Object System.Collections.Generic.List[object]
        if ($null -ne $row.Runs) {
            foreach ($run in $row.Runs) {
                [void]$runItems.Add(@{ RunId = [string]$run.RunId; Status = [string]$run.Status; FailReason = [string]$run.FailReason })
            }
        }
        $taskItems = New-Object System.Collections.Generic.List[object]
        if ($null -ne $row.Tasks) {
            foreach ($task in $row.Tasks) {
                [void]$taskItems.Add(@{
                    TaskId = [string]$task.TaskId; Status = [string]$task.Status
                    AttemptCount = [string]$task.AttemptCount; ResultRunId = [string]$task.ResultRunId
                })
            }
        }
        [void]$items.Add(@{
            Name = [string]$row.Name; Expected = $row.Expected; Exit = $row.Exit
            Database = [string]$row.Database; Note = [string]$row.Note
            SalesDate = [string]$row.SalesDate
            FirstFailedRunId = [string]$row.FirstFailedRunId
            RetryResultRunId = [string]$row.RetryResultRunId
            FinalTaskStatus = [string]$row.FinalTaskStatus
            FinalTaskResultRunId = [string]$row.FinalTaskResultRunId
            OfficialPicks = $row.OfficialPicks
            HistoricalSuccessRows = $row.HistoricalSuccessRows
            ReadError = [string]$row.ReadError
            Runs = $runItems.ToArray()
            Tasks = $taskItems.ToArray()
        })
    }
    return $ser.Serialize($items.ToArray())
}

function Split-TextLines([string]$text) {
    $lines = New-Object System.Collections.Generic.List[string]
    if ($null -ne $text) {
        $normalized = $text.Replace("`r`n", "`n").Replace("`r", "`n")
        foreach ($line in $normalized.Split([char]10)) { [void]$lines.Add($line) }
    }
    return [pscustomobject]@{ Lines = $lines }
}

function Get-FirstNonBlank([string]$text) {
    $doc = Split-TextLines $text
    foreach ($line in $doc.Lines) {
        $trim = $line.Trim()
        if ($trim.Length -gt 0) { return $trim }
    }
    return ''
}

function Split-PipeRows([string]$text) {
    $rows = New-Object System.Collections.Generic.List[object]
    $doc = Split-TextLines $text
    foreach ($line in $doc.Lines) {
        $trim = $line.Trim()
        if ($trim.Length -eq 0) { continue }
        if ($trim -match '^\(\d+ rows affected\)$') { continue }
        if ($trim -notmatch '\|') { continue }
        $fields = [regex]::Split($trim, '\|')
        $clean = New-Object System.Collections.Generic.List[string]
        foreach ($field in $fields) { [void]$clean.Add($field.Trim()) }
        [void]$rows.Add($clean)
    }
    return [pscustomobject]@{ Rows = $rows }
}

function Read-SqlCount([string]$text) {
    $nums = New-Object System.Collections.Generic.List[string]
    $doc = Split-TextLines $text
    foreach ($line in $doc.Lines) {
        $trim = $line.Trim()
        if ($trim.Length -eq 0) { continue }
        if ($trim -match '^\(\d+ rows affected\)$') { continue }
        if ($trim -match '^\d+$') { [void]$nums.Add($trim); continue }
        return [pscustomobject]@{ Ok = $false; Value = $null; Error = "计数行无法识别：$trim" }
    }
    if ($nums.Count -ne 1) {
        return [pscustomobject]@{ Ok = $false; Value = $null; Error = "计数行不是恰好一行，实际 $($nums.Count) 行" }
    }
    return [pscustomobject]@{ Ok = $true; Value = [int]$nums[0]; Error = $null }
}

function Read-JsonDocument([string]$text) {
    Add-Type -AssemblyName System.Web.Extensions
    $ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $ser.MaxJsonLength = 67108864
    $ser.RecursionLimit = 32
    if ($null -eq $text) {
        return [pscustomobject]@{ Kind = 'Malformed'; Count = $null; Items = $null; Error = '响应体是 null' }
    }
    $body = $text
    if ($body.Length -gt 0 -and [int][char]$body[0] -eq 0xFEFF) { $body = $body.Substring(1) }
    try { $value = $ser.DeserializeObject($body.Trim()) }
    catch {
        return [pscustomobject]@{ Kind = 'Malformed'; Count = $null; Items = $null; Error = $_.Exception.Message }
    }
    if ($null -eq $value) {
        return [pscustomobject]@{ Kind = 'Null'; Count = $null; Items = $null; Error = $null }
    }
    if ($value -is [string] -or -not ($value -is [System.Collections.IList] -or $value -is [System.Collections.IDictionary])) {
        return [pscustomobject]@{ Kind = 'Scalar'; Count = $null; Items = $null; Error = $null }
    }
    if ($value -is [System.Collections.IDictionary]) {
        return [pscustomobject]@{ Kind = 'Object'; Count = $null; Items = $null; Error = $null }
    }
    $items = New-Object System.Collections.Generic.List[object]
    foreach ($item in $value) { [void]$items.Add($item) }
    return [pscustomobject]@{ Kind = 'Array'; Count = $items.Count; Items = $items; Error = $null }
}

function Get-JsonField($item, [string]$name) {
    if ($null -eq $item) { return $null }
    if ($item -is [System.Collections.IDictionary]) {
        foreach ($key in $item.Keys) {
            if ([string]::Equals([string]$key, $name, [StringComparison]::OrdinalIgnoreCase)) {
                if ($null -eq $item[$key]) { return $null }
                return [string]$item[$key]
            }
        }
        return $null
    }
    $prop = $item.PSObject.Properties[$name]
    if ($null -eq $prop -or $null -eq $prop.Value) { return $null }
    return [string]$prop.Value
}

function Assert-EmptyJsonArray([int]$status, [string]$body) {
    if ($status -ne 200) { throw "无 success 日期 HTTP $status，不是空榜" }
    $doc = Read-JsonDocument $body
    if ($doc.Kind -ne 'Array' -or $doc.Count -ne 0) {
        throw "无 success 的日期没有返回空榜 kind=$($doc.Kind) count=$($doc.Count)"
    }
}

function Receive-Http([string]$uri) {
    try {
        $resp = Invoke-WebRequest -Uri $uri -UseBasicParsing -TimeoutSec 5
        return [pscustomobject]@{ Status = [int]$resp.StatusCode; Body = [string]$resp.Content; Error = $null }
    }
    catch {
        $status = 0
        $response = $_.Exception.Response
        if ($null -ne $response) {
            try { $status = [int]$response.StatusCode } catch { $status = 0 }
        }
        return [pscustomobject]@{ Status = $status; Body = ''; Error = $_.Exception.Message }
    }
}

function Convert-ApiBoardLines($items) {
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($item in $items) {
        $odds = '{0:0.00}' -f [decimal](Get-JsonField $item 'odds')
        [void]$lines.Add(('{0}|{1}|{2}|{3}|{4}|{5}|{6}' -f `
            (Get-JsonField $item 'matchNo'), (Get-JsonField $item 'homeTeam'), (Get-JsonField $item 'awayTeam'), `
            (Get-JsonField $item 'playType'), (Get-JsonField $item 'optionCode'), (Get-JsonField $item 'optionName'), $odds))
    }
    return [pscustomobject]@{ Lines = $lines }
}

function Convert-SqlBoardLines($rows) {
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($parts in $rows) {
        if ($parts.Count -ne 7) { throw "官方票行列数 $($parts.Count)，要求 7" }
        $odds = '{0:0.00}' -f [decimal]$parts[6]
        [void]$lines.Add(('{0}|{1}|{2}|{3}|{4}|{5}|{6}' -f $parts[0], $parts[1], $parts[2], $parts[3], $parts[4], $parts[5], $odds))
    }
    return [pscustomobject]@{ Lines = $lines }
}

function Sort-TextLines($lines) {
    $buffer = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) { [void]$buffer.Add([string]$line) }
    $array = $buffer.ToArray()
    [Array]::Sort($array, [StringComparer]::Ordinal)
    $sorted = New-Object System.Collections.Generic.List[string]
    foreach ($line in $array) { [void]$sorted.Add($line) }
    return [pscustomobject]@{ Lines = $sorted }
}

function Test-SameLines($left, $right) {
    if ($null -eq $left -or $null -eq $right) { return $false }
    if ($left.Count -eq 0 -or $left.Count -ne $right.Count) { return $false }
    for ($i = 0; $i -lt $left.Count; $i++) {
        if ([string]$left[$i] -ne [string]$right[$i]) { return $false }
    }
    return $true
}

function New-DbStateFromSqlText(
    [string]$salesDate, $runsExit, [string]$runsText, $tasksExit, [string]$tasksText,
    $picksExit, [string]$picksText, $historyExit, [string]$historyText) {
    $errors = New-Object System.Collections.Generic.List[string]
    if ([int]$runsExit -ne 0) { [void]$errors.Add("轮次查询退出 $runsExit") }
    if ([int]$tasksExit -ne 0) { [void]$errors.Add("任务查询退出 $tasksExit") }
    if ([int]$picksExit -ne 0) { [void]$errors.Add("官方票查询退出 $picksExit") }
    if ([int]$historyExit -ne 0) { [void]$errors.Add("历史票查询退出 $historyExit") }
    $runRows = New-Object System.Collections.Generic.List[object]
    foreach ($parts in (Split-PipeRows $runsText).Rows) {
        if ($parts.Count -ne 3) { [void]$errors.Add("轮次行列数 $($parts.Count)，要求 3"); continue }
        if ([string]::IsNullOrWhiteSpace([string]$parts[0]) -or [string]::IsNullOrWhiteSpace([string]$parts[1])) {
            [void]$errors.Add('轮次行缺少 RunId 或 Status'); continue
        }
        [void]$runRows.Add([pscustomobject]@{ RunId = [string]$parts[0]; Status = [string]$parts[1]; FailReason = [string]$parts[2] })
    }
    $taskRows = New-Object System.Collections.Generic.List[object]
    foreach ($parts in (Split-PipeRows $tasksText).Rows) {
        if ($parts.Count -ne 4) { [void]$errors.Add("任务行列数 $($parts.Count)，要求 4"); continue }
        if ([string]::IsNullOrWhiteSpace([string]$parts[0]) -or [string]::IsNullOrWhiteSpace([string]$parts[1])) {
            [void]$errors.Add('任务行缺少 TaskId 或 Status'); continue
        }
        [void]$taskRows.Add([pscustomobject]@{
            TaskId = [string]$parts[0]; Status = [string]$parts[1]
            AttemptCount = [string]$parts[2]; ResultRunId = [string]$parts[3]
        })
    }
    $pick = Read-SqlCount $(if ([int]$picksExit -eq 0) { $picksText } else { '' })
    $history = Read-SqlCount $(if ([int]$historyExit -eq 0) { $historyText } else { '' })
    if ([int]$picksExit -eq 0 -and -not $pick.Ok) { [void]$errors.Add("OfficialPicks $($pick.Error)") }
    if ([int]$historyExit -eq 0 -and -not $history.Ok) { [void]$errors.Add("HistoricalSuccessRows $($history.Error)") }
    $failed = New-Object System.Collections.Generic.List[object]
    $success = New-Object System.Collections.Generic.List[object]
    foreach ($run in $runRows) {
        if ($run.Status -eq 'failed') { [void]$failed.Add($run) }
        elseif ($run.Status -eq 'success') { [void]$success.Add($run) }
    }
    $retry = $null
    if ($success.Count -gt 0) { $retry = $success[$success.Count - 1].RunId }
    elseif ($failed.Count -gt 1) { $retry = $failed[$failed.Count - 1].RunId }
    $final = $null
    if ($taskRows.Count -gt 0) { $final = $taskRows[$taskRows.Count - 1] }
    $readError = $null
    if ($errors.Count -gt 0) { $readError = ($errors -join '; ') }
    return [pscustomobject]@{
        SalesDate = $salesDate
        FirstFailedRunId = $(if ($failed.Count -gt 0) { $failed[0].RunId } else { $null })
        RetryResultRunId = $retry
        FinalTaskStatus = $(if ($null -eq $final) { $null } else { $final.Status })
        FinalTaskResultRunId = $(if ($null -eq $final) { $null } else { $final.ResultRunId })
        OfficialPicks = $(if ($pick.Ok -and [int]$picksExit -eq 0) { $pick.Value } else { $null })
        HistoricalSuccessRows = $(if ($history.Ok -and [int]$historyExit -eq 0) { $history.Value } else { $null })
        Runs = $runRows
        Tasks = $taskRows
        ReadError = $readError
    }
}

function Assert-DatabaseName([string]$database) {
    foreach ($name in $banned) {
        if ($database -eq $name) { throw "拒绝库 $database" }
    }
    if ($database -notlike 'FitTrace_*') { throw "库名必须以 FitTrace_ 开头：$database" }
}

function New-Connection([string]$database) {
    Assert-DatabaseName $database
    if ($Auth -eq 'Integrated') {
        return "Server=$Server;Database=$database;Integrated Security=True;TrustServerCertificate=True;Encrypt=False"
    }
    return "Server=$Server;Database=$database;User Id=$User;" + ('Password' + '=') + $password + ';TrustServerCertificate=True;Encrypt=False'
}

function Invoke-Sql([string]$database, [string]$query) {
    $cmd = @('-S', $Server, '-d', $database, '-C', '-b', '-W', '-h', '-1', '-s', '|', '-Q', $query)
    if ($Auth -eq 'Integrated') { $cmd = @('-E') + $cmd }
    else { $cmd = @('-U', $User) + $cmd }
    $old = $env:SQLCMDPASSWORD
    if ($Auth -eq 'Sql') { $env:SQLCMDPASSWORD = $password }
    try {
        $raw = & sqlcmd @cmd 2>&1 | Out-String
        return @{ Exit = $LASTEXITCODE; Text = (Redact $raw) }
    }
    finally {
        if ($null -eq $old) { Remove-Item Env:SQLCMDPASSWORD -ErrorAction SilentlyContinue }
        else { $env:SQLCMDPASSWORD = $old }
    }
}

function Assert-RemoteServer {
    if ($script:serverChecked) { return }
    $id = Invoke-Sql 'master' 'SET NOCOUNT ON; SELECT CAST(@@SERVERNAME AS nvarchar(256));'
    if ($id.Exit -ne 0) { throw "读取 @@SERVERNAME 失败，未建库。$($id.Text)" }
    $actual = Get-FirstNonBlank $id.Text
    if (-not [string]::Equals($actual, $SqlServerName, [StringComparison]::OrdinalIgnoreCase)) {
        throw "远端 @@SERVERNAME 是 $actual，与 -SqlServerName 不一致。未建库。"
    }
    $script:serverChecked = $true
}

function Invoke-Tool([string]$logName, [string[]]$toolArgs) {
    $outFile = Join-Path $root ($logName + '.out.log')
    $errFile = Join-Path $root ($logName + '.err.log')
    $dotnet = (Get-Command dotnet).Source
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $dotnet
    $quoted = @($tool) + $toolArgs | ForEach-Object { Format-ProcessArgument $_ }
    $psi.Arguments = $quoted -join ' '
    $psi.WorkingDirectory = $toolDir
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $utf8 = New-Object System.Text.UTF8Encoding $false
    $psi.StandardOutputEncoding = $utf8
    $psi.StandardErrorEncoding = $utf8
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $proc.WaitForExit()
    $outTask.Wait()
    $errTask.Wait()
    $text = Redact ("STDOUT`n" + $outTask.Result + "`nSTDERR`n" + $errTask.Result)
    Set-Content -Path $outFile -Value $text -Encoding UTF8
    if (Test-Path $errFile) { Remove-Item $errFile -ErrorAction SilentlyContinue }
    return @{ Exit = $proc.ExitCode; Text = $text; Log = $outFile }
}

function New-FitDatabase([string]$label) {
    Assert-RemoteServer
    $safe = ($label -replace '[^A-Za-z0-9]', '_')
    $name = "FitTrace_${stamp}_$safe"
    if ($name.Length -gt 120) { throw "库名过长 $name" }
    Assert-DatabaseName $name
    $exists = Invoke-Sql 'master' "SET NOCOUNT ON; SELECT CASE WHEN DB_ID(N'$name') IS NULL THEN 0 ELSE 1 END;"
    if ($exists.Exit -ne 0) { throw "无法确认库是否已存在，未建库：$($exists.Text)" }
    if ((Get-FirstNonBlank $exists.Text) -eq '1') { throw "拒绝复用已有库 $name。未执行 CREATE DATABASE。" }
    $created = Invoke-Sql 'master' "CREATE DATABASE [$name];"
    if ($created.Exit -ne 0) { throw "建库失败 $name $($created.Text)" }
    return $name
}

function Get-SalesDate([string]$text) {
    $found = [regex]::Matches($text, 'sales=(\d{4}-\d{2}-\d{2})')
    if ($found.Count -eq 0) { return $null }
    return $found[$found.Count - 1].Groups[1].Value
}

function Get-DbState([string]$database, [string]$salesDate) {
    $runs = Invoke-Sql $database @"
SET NOCOUNT ON;
SELECT RunId, Status, ISNULL(REPLACE(REPLACE(FailReason, '|', '/'), CHAR(13), ' '), N'')
FROM dbo.FbMilkRun ORDER BY StartedAt, RunId;
"@
    $tasks = Invoke-Sql $database @"
SET NOCOUNT ON;
SELECT CONVERT(varchar(20), TaskId), Status, CONVERT(varchar(20), AttemptCount), ISNULL(ResultRunId, N'')
FROM dbo.FbMilkRetryTask ORDER BY TaskId;
"@
    $queryDate = '1999-01-01'
    if ($salesDate -match '^\d{4}-\d{2}-\d{2}$') { $queryDate = $salesDate } else { $salesDate = '' }
    $picks = Invoke-Sql $database @"
SET NOCOUNT ON;
DECLARE @d date = '$queryDate';
SELECT COUNT(*)
FROM dbo.FbMilkPick p
WHERE p.PickDate = @d
  AND p.RunId IS NOT NULL
  AND p.RunId = (
      SELECT TOP (1) rd.RunId
      FROM dbo.FbMilkRunDate rd
      JOIN dbo.FbMilkRun r ON r.RunId = rd.RunId
      WHERE rd.SalesDate = @d AND r.Status = N'success'
      ORDER BY r.StartedAt DESC, rd.RunId DESC);
"@
    $history = Invoke-Sql $database @"
SET NOCOUNT ON;
SELECT COUNT(*)
FROM dbo.FbMilkPick p
INNER JOIN dbo.FbMilkRun r ON r.RunId = p.RunId
WHERE r.Status = N'success' AND p.RunId IS NOT NULL;
"@
    return New-DbStateFromSqlText $salesDate $runs.Exit $runs.Text $tasks.Exit $tasks.Text $picks.Exit $picks.Text $history.Exit $history.Text
}

function Invoke-JobDb([string]$scenario) {
    $db = New-FitDatabase $scenario
    $conn = New-Connection $db
    foreach ($pass in 1, 2) {
        $prep = Invoke-Tool "$scenario-prepare$pass" @(
            'prepare', '--connection', $conn, '--database', $db, '--server', $SqlServerName)
        Add-Result "$scenario-prepare$pass" 0 $prep.Exit $db $prep.Log $null
        if ($prep.Exit -ne 0) { return $db }
    }
    $snap = Join-Path $root "snap-$scenario"
    New-Item -ItemType Directory -Force -Path $snap | Out-Null
    $run = Invoke-Tool $scenario @(
        'job', '--scenario', $scenario, '--connection', $conn, '--database', $db,
        '--server', $SqlServerName, '--snapshot', $snap)
    $sales = Get-SalesDate $run.Text
    $state = Get-DbState $db $sales
    Add-Result $scenario 0 $run.Exit $db $run.Log $state
    if ($run.Exit -eq 0 -and $scenario -in @('recapture-ok', 'confirm-interrupt', 'claim-publish', 'retry-resume') -and $null -eq $script:publishedDb) {
        $script:publishedDb = $db
        $script:publishedSales = $sales
    }
    return $db
}

function Test-AcceptJobsText([string]$text, [bool]$expectMasterEnabled) {
    if ([string]::IsNullOrWhiteSpace($text)) { return '作业配置是空的' }
    if ($text -match 'milk-retry-check') { return '隔离验收配置里出现了 milk-retry-check' }
    if ($text -match 'ConnectionString|Password|User Id|Initial Catalog|team-aliases') { return '隔离验收配置里出现了连接信息或覆盖文件' }
    if ($text -match '09:10|09:20|17:30|17:40|19:00|19:10') { return '隔离验收配置里出现了额外时段' }
    try { $doc = $text | ConvertFrom-Json } catch { return '作业配置不是 JSON' }
    if ($null -eq $doc.Jobs) { return '缺少 Jobs' }
    $master = $doc.Jobs.Enabled
    if ($expectMasterEnabled -and $master -ne $true) { return '启动前 Jobs.Enabled 必须先是 true，才能证明关掉的是这一处' }
    if (-not $expectMasterEnabled -and $master -ne $false) { return 'Jobs.Enabled 没有变成 false' }
    $jobs = @($doc.Jobs.Jobs)
    if ($jobs.Count -lt 1) { return '作业列表是空的，API 会拒绝启动' }
    foreach ($job in $jobs) {
        if ($job.Enabled -ne $false) { return "作业 $($job.Name) 仍是启用，验收进程不能采集或发榜" }
        if ([string]::IsNullOrWhiteSpace([string]$job.Name) -or [string]::IsNullOrWhiteSpace([string]$job.Cron) -or [string]::IsNullOrWhiteSpace([string]$job.Type)) {
            return '作业缺少 Name、Cron 或 Type'
        }
    }
    return ''
}

function Install-AcceptJobs([string]$apiCopy) {
    foreach ($name in @('jobs.json', 'job-schedules.json', 'team-aliases.overlay.txt', 'appsettings.json', 'appsettings.Development.json', 'appsettings.example.json')) {
        $path = Join-Path $apiCopy $name
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    $fixture = Join-Path $PSScriptRoot 'schema\accept-jobs.json'
    if (-not (Test-Path -LiteralPath $fixture)) { throw "找不到隔离作业配置 $fixture" }
    $raw = Get-Content -LiteralPath $fixture -Raw -Encoding UTF8
    $problem = Test-AcceptJobsText $raw $true
    if ($problem) { throw $problem }
    $jobs2 = [regex]::Replace($raw, '("Jobs"\s*:\s*\{\s*"Enabled"\s*:\s*)true', '${1}false', 1)
    if ($jobs2 -eq $raw) { throw '没有把测试副本的 Jobs.Enabled 改为 false' }
    $jobsPath = Join-Path $apiCopy 'jobs.json'
    Set-Content -LiteralPath $jobsPath -Value $jobs2 -Encoding UTF8
    $written = Get-Content -LiteralPath $jobsPath -Raw -Encoding UTF8
    $after = Test-AcceptJobsText $written $false
    if ($after) { throw $after }
    if (Test-Path -LiteralPath (Join-Path $apiCopy 'job-schedules.json')) { throw '测试副本仍有 job-schedules.json' }
    if (Test-Path -LiteralPath (Join-Path $apiCopy 'team-aliases.overlay.txt')) { throw '测试副本仍有覆盖文件' }
}

function Read-ConsoleLog([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return '' }
    $stream = New-Object System.IO.FileStream(
        $path,
        [System.IO.FileMode]::Open,
        [System.IO.FileAccess]::Read,
        [System.IO.FileShare]::ReadWrite)
    try {
        $length = [int]$stream.Length
        $buffer = New-Object byte[] $length
        $read = 0
        while ($read -lt $length) {
            $n = $stream.Read($buffer, $read, $length - $read)
            if ($n -le 0) { break }
            $read += $n
        }
        if ($read -ne $length) {
            $trim = New-Object byte[] $read
            [Array]::Copy($buffer, $trim, $read)
            $buffer = $trim
        }
    }
    finally { $stream.Dispose() }
    $strict = New-Object System.Text.UTF8Encoding $false, $true
    $text = ''
    $utf8Ok = $true
    try { $text = $strict.GetString($buffer) } catch { $utf8Ok = $false }
    $need = '定时调度已在配置中关闭（Jobs:Enabled = false）'
    if ($utf8Ok -and $text.Contains($need)) { return $text }
    return [Text.Encoding]::GetEncoding(936).GetString($buffer)
}

function Get-TableCount([string]$database, [string]$table) {
    if ($table -notin @('FbMilkRun', 'FbMilkPick', 'SyncLog')) { throw "拒绝统计 $table" }
    $sql = Invoke-Sql $database "SET NOCOUNT ON; SELECT COUNT(*) FROM dbo.$table;"
    if ($sql.Exit -ne 0) { throw "$table 计数失败 $($sql.Exit) $($sql.Text)" }
    $n = Get-FirstNonBlank $sql.Text
    if ($n -notmatch '^\d+$') { throw "$table 计数不是整数：$n" }
    return [int]$n
}

function Copy-AuditHome {
    $dest = Join-Path $root 'alias-home'
    if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item -Path (Join-Path $toolDir '*') -Destination $dest -Recurse -Force
    $overlay = Join-Path $dest 'team-aliases.overlay.txt'
    if (Test-Path -LiteralPath $overlay) { Remove-Item -LiteralPath $overlay -Force }
    return $dest
}

function Write-Overlay([string]$auditHome, [string]$text) {
    $utf8 = New-Object System.Text.UTF8Encoding $false
    [IO.File]::WriteAllText((Join-Path $auditHome 'team-aliases.overlay.txt'), $text.Replace("`r`n", "`n"), $utf8)
}

function Invoke-IsolatedAudit([string]$logName, [string]$auditHome) {
    $dll = Join-Path $auditHome 'AiFootBall.SaveChain.dll'
    $outFile = Join-Path $root ($logName + '.out.log')
    $dotnet = (Get-Command dotnet).Source
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $dotnet
    $psi.Arguments = (Format-ProcessArgument $dll) + ' alias-audit'
    $psi.WorkingDirectory = $auditHome
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $utf8 = New-Object System.Text.UTF8Encoding $false
    $psi.StandardOutputEncoding = $utf8
    $psi.StandardErrorEncoding = $utf8
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $proc.WaitForExit()
    $outTask.Wait()
    $errTask.Wait()
    $text = Redact ("STDOUT`n" + $outTask.Result + "`nSTDERR`n" + $errTask.Result)
    Set-Content -Path $outFile -Value $text -Encoding UTF8
    return @{ Exit = $proc.ExitCode; Text = $text; Log = $outFile }
}

function Add-Checked([string]$name, $run, [int]$expected, [string[]]$must, [string[]]$mustNot, [string]$notePrefix) {
    $bad = New-Object System.Collections.Generic.List[string]
    if ($run.Exit -ne $expected) { [void]$bad.Add("exit=$($run.Exit) expected=$expected") }
    foreach ($s in $must) {
        if ($run.Text -notlike ('*' + $s + '*')) { [void]$bad.Add('缺少 ' + $s) }
    }
    foreach ($s in $mustNot) {
        if ($run.Text -like ('*' + $s + '*')) { [void]$bad.Add('出现了 ' + $s) }
    }
    $note = $notePrefix + ' log=' + $run.Log
    if ($bad.Count -gt 0) {
        $actual = 4
        if ($expected -eq 4) { $actual = 0 }
        Add-Result $name $expected $actual '' (($bad -join '；') + ' ' + $note) $null
    }
    else {
        Add-Result $name $expected $run.Exit '' $note $null
    }
}

function Invoke-DiskAccept {
    $auditHome = $null
    try { $auditHome = Copy-AuditHome }
    catch {
        $message = Redact $_.Exception.Message
        foreach ($n in @('alias-audit-load', 'alias-audit-restart', 'alias-audit-delete', 'alias-audit-reject')) {
            Add-Result $n 0 4 '' $message $null
        }
        Add-Result 'alias-audit-readfail' 4 0 '' $message $null
        $auditHome = $null
    }
    if ($auditHome) {
    $compiled = 'PROBE 布拉干蒂诺RB canonical=巴甘蒂诺'
    try {
        Write-Overlay $auditHome "应急甲=应急乙`n应急乙=应急丙`n"
        $load = Invoke-IsolatedAudit 'alias-audit-load' $auditHome
        Add-Checked 'alias-audit-load' $load 0 @(
            'PROBE 应急甲 canonical=应急丙', $compiled
        ) @('PROBE 应急甲 canonical=应急甲') '首次文件加载'
    }
    catch { Add-Result 'alias-audit-load' 0 4 '' (Redact $_.Exception.Message) $null }
    try {
        Write-Overlay $auditHome "新名甲=新名乙`n"
        $restart = Invoke-IsolatedAudit 'alias-audit-restart' $auditHome
        Add-Checked 'alias-audit-restart' $restart 0 @(
            'PROBE 新名甲 canonical=新名乙', 'PROBE 应急甲 canonical=应急甲', $compiled
        ) @('PROBE 应急甲 canonical=应急丙') '改文件后新进程'
    }
    catch { Add-Result 'alias-audit-restart' 0 4 '' (Redact $_.Exception.Message) $null }
    try {
        $overlay = Join-Path $auditHome 'team-aliases.overlay.txt'
        if (Test-Path -LiteralPath $overlay) { Remove-Item -LiteralPath $overlay -Force }
        $deleted = Invoke-IsolatedAudit 'alias-audit-delete' $auditHome
        Add-Checked 'alias-audit-delete' $deleted 0 @(
            '采用 无', 'PROBE 应急甲 canonical=应急甲', $compiled
        ) @('PROBE 应急甲 canonical=应急丙', 'PROBE 新名甲 canonical=新名乙') '删除后回到编译表'
    }
    catch { Add-Result 'alias-audit-delete' 0 4 '' (Redact $_.Exception.Message) $null }
    try {
        Write-Overlay $auditHome ("布拉干蒂诺RB=布拉干蒂诺RB青年队`n" +
            "布拉干蒂诺RB=布拉干萨`n" +
            "甲=甲`n" +
            "循环甲=循环乙`n" +
            "循环乙=循环甲`n" +
            "新冲突甲=新冲突乙`n" +
            "新冲突甲=新冲突丙`n" +
            "这行没有等号`n")
        $reject = Invoke-IsolatedAudit 'alias-audit-reject' $auditHome
        Add-Checked 'alias-audit-reject' $reject 0 @(
            '梯队层次不同',
            '与编译表冲突（编译表是 巴甘蒂诺）',
            '不许指向自己',
            '会形成循环',
            '与本文件较早一行冲突',
            '格式不是「别名=规范名」',
            $compiled
        ) @(
            'PROBE 布拉干蒂诺RB canonical=布拉干蒂诺RB青年队',
            'PROBE 布拉干蒂诺RB canonical=布拉干萨'
        ) '冲突循环梯队坏格式'
    }
    catch { Add-Result 'alias-audit-reject' 0 4 '' (Redact $_.Exception.Message) $null }
    $lock = $null
    try {
        Write-Overlay $auditHome "应急甲=应急乙`n"
        $lockedPath = Join-Path $auditHome 'team-aliases.overlay.txt'
        $lock = New-Object System.IO.FileStream(
            $lockedPath,
            [System.IO.FileMode]::Open,
            [System.IO.FileAccess]::Read,
            [System.IO.FileShare]::None)
        $failed = Invoke-IsolatedAudit 'alias-audit-readfail' $auditHome
        Add-Checked 'alias-audit-readfail' $failed 4 @(
            '读取失败', '未改编译表', 'PROBE 应急甲 canonical=应急甲', $compiled
        ) @('PROBE 应急甲 canonical=应急乙') '读取失败保持编译表'
    }
    catch { Add-Result 'alias-audit-readfail' 4 0 '' (Redact $_.Exception.Message) $null }
    finally { if ($lock) { $lock.Dispose() } }
    }
    try {
        $slot = Invoke-Tool 'slot-plan' @('slot-plan')
        Add-Checked 'slot-plan' $slot 0 @(
            'STATIC',
            'SLOT-PLAN default-off',
            'SLOT-PLAN paired-off',
            'SLOT-PLAN save-only-blocked',
            'SLOT-PLAN gate-compatible slots=08:30,11:30,16:30,20:30',
            'SLOT-PLAN not-real-schedule',
            'PAIR 采集 09:10 enabled=false',
            'PAIR 保存 09:20 enabled=false',
            'PAIR 采集 17:30 enabled=false',
            'PAIR 保存 17:40 enabled=false',
            'PAIR 采集 19:00 enabled=false',
            'PAIR 保存 19:10 enabled=false'
        ) @('SLOT-PLAN default-on', 'SLOT-PLAN save-only-open', 'enabled=true') '静态验证，不是真实调度验收'
    }
    catch { Add-Result 'slot-plan' 0 4 '' (Redact $_.Exception.Message) $null }
    try {
        $fault = Invoke-Tool 'fault-log' @('fault-log')
        Add-Checked 'fault-log' $fault 0 @(
            'FAULT-TIMEOUT',
            '作业=',
            '来源=save-recommendations',
            '出榜槽=2026-11-19 08:30',
            '采集批次=超时前未取得',
            '耗时=1805秒',
            '上限=30分钟',
            '没有跳过队名核对，没有发榜',
            'FAULT-FAILURE',
            '采集批次=异常前未取得',
            'InvalidOperationException',
            'TimeoutException',
            '位置=',
            'FAULT-DRILL 未测'
        ) @('无堆栈') '真实超时演练未测；格式路径已执行'
    }
    catch { Add-Result 'fault-log' 0 4 '' (Redact $_.Exception.Message) $null }
}

function Test-SchedulerStayedOff([string]$logText) {
    if ([string]::IsNullOrEmpty($logText)) { return 'API 日志是空的，不能把未启动当成调度已关闭' }
    $need = '定时调度已在配置中关闭（Jobs:Enabled = false）'
    if (-not $logText.Contains($need)) { return '日志里没有调度关闭原文，停用没有生效' }
    if ($logText.Contains('调度器已启动')) { return '日志出现调度器已启动，停用没有生效' }
    return ''
}

if ($SelfTest) { return }

$ErrorActionPreference = 'Continue'
if ([string]::IsNullOrWhiteSpace($Server) -or [string]::IsNullOrWhiteSpace($SqlServerName) -or [string]::IsNullOrWhiteSpace($Machine)) {
    throw '需要 -Server、-SqlServerName 和 -Machine。'
}
$EvidenceRoot = 'C:\Users\Administrator\FitTraceTest'
if ($EvidenceRoot -like 'C:\SQL2025Test*') { throw '不得把证据写到 C:\SQL2025Test' }
if ($env:COMPUTERNAME -ne $Machine) { throw "机器不是 $Machine，当前是 $env:COMPUTERNAME。停止。" }
$prod = 'deploy-package'
if ($PSScriptRoot -like "*\$prod\*") { throw '拒绝从生产目录运行' }
$password = $null
if ($Auth -eq 'Sql') {
    if ([string]::IsNullOrWhiteSpace($User)) { throw 'SQL 口令认证需要 -User。' }
    $password = $env:FITTRACE_SQL_PASSWORD
    if ([string]::IsNullOrWhiteSpace($password)) { throw 'SQL 口令认证需要 FITTRACE_SQL_PASSWORD。集成认证不要设置它。' }
}
$toolDir = $PSScriptRoot
$tool = Join-Path $toolDir 'AiFootBall.SaveChain.dll'
if (-not (Test-Path $tool)) { throw "找不到 $tool。在发布后的 tools\savechain 目录执行。" }
$appSrc = Join-Path $toolDir '..\..\app'
$stamp = Get-Date -Format 'yyyyMMddTHHmmss'
$root = Join-Path $EvidenceRoot $stamp
New-Item -ItemType Directory -Force -Path $root | Out-Null
$banned = @('AiFootBall', 'master', 'tempdb', 'model', 'msdb')
$results = New-Object System.Collections.Generic.List[object]
$script:results = $results
$publishedDb = $null
$serverChecked = $false

try {
    Invoke-DiskAccept
    foreach ($bad in @('AiFootBall', 'master', 'tempdb', 'model', 'msdb')) {
        if ($Auth -eq 'Integrated') {
            $badConn = "Server=$Server;Database=$bad;Integrated Security=True;TrustServerCertificate=True;Encrypt=False"
        }
        else {
            $badConn = "Server=$Server;Database=$bad;User Id=$User;" + ('Password' + '=') + $password + ';TrustServerCertificate=True;Encrypt=False'
        }
        $guard = Invoke-Tool "guard-$bad" @('guard', '--connection', $badConn, '--database', $bad, '--server', $SqlServerName)
        Add-Result "guard-$bad" 2 $guard.Exit $bad $guard.Log $null
    }
    $fake = New-Connection ('FitTrace_' + $stamp + '_unused')
    $mismatch = Invoke-Tool 'guard-mismatch' @(
        'guard', '--connection', $fake, '--database', 'FitTrace_other', '--server', $SqlServerName)
    Add-Result 'guard-mismatch' 2 $mismatch.Exit 'FitTrace_other' $mismatch.Log $null

    Assert-RemoteServer
    $phaseDb = New-FitDatabase 'phases'
    $phaseConn = New-Connection $phaseDb
    foreach ($pass in 1, 2) {
        $prep = Invoke-Tool "phases-prepare$pass" @(
            'prepare', '--connection', $phaseConn, '--database', $phaseDb, '--server', $SqlServerName)
        Add-Result "phases-prepare$pass" 0 $prep.Exit $phaseDb $prep.Log $null
    }
    $live = Invoke-Tool 'guard-live' @(
        'guard', '--connection', $phaseConn, '--database', $phaseDb, '--server', $SqlServerName)
    Add-Result 'guard-live' 0 $live.Exit $phaseDb $live.Log $null
    $wrong = Invoke-Tool 'guard-wrong-server' @(
        'guard', '--connection', $phaseConn, '--database', $phaseDb, '--server', ($SqlServerName + '-wrong'))
    Add-Result 'guard-wrong-server' 2 $wrong.Exit $phaseDb $wrong.Log $null
    foreach ($phase in @('A', 'B', 'C', 'D', 'E', 'F')) {
        $snap = Join-Path $root "snap-phase-$phase"
        New-Item -ItemType Directory -Force -Path $snap | Out-Null
        $run = Invoke-Tool "phase-$phase" @(
            'run', '--scenario', $phase, '--connection', $phaseConn, '--database', $phaseDb,
            '--server', $SqlServerName, '--snapshot', $snap)
        Add-Result "phase-$phase" 0 $run.Exit $phaseDb $run.Log (Get-DbState $phaseDb (Get-SalesDate $run.Text))
    }

    $dueDb = $null
    foreach ($scenario in @(
            'before-open', 'recapture-ok', 'recapture-empty', 'retry-due', 'retry-stop',
            'retry-restart', 'claim-race', 'claim-publish', 'lease-recover', 'confirm-interrupt',
            'superseded', 'cross-slot')) {
        try {
            $db = Invoke-JobDb $scenario
            if ($scenario -eq 'retry-due') { $dueDb = $db }
        }
        catch {
            Add-Result $scenario 0 3 '' (Redact $_.Exception.Message) $null
        }
    }
    if ($dueDb) {
        New-Item -ItemType Directory -Force -Path (Join-Path $root 'snap-reuse') | Out-Null
        $again = Invoke-Tool 'reuse-cross-slot' @(
            'job', '--scenario', 'cross-slot', '--connection', (New-Connection $dueDb),
            '--database', $dueDb, '--server', $SqlServerName,
            '--snapshot', (Join-Path $root 'snap-reuse'))
        Add-Result 'reuse-cross-slot' 4 $again.Exit $dueDb $again.Log (Get-DbState $dueDb (Get-SalesDate $again.Text))
    }

    try {
        $shared = New-FitDatabase 'seedresume'
        $sharedConn = New-Connection $shared
        foreach ($pass in 1, 2) {
            $prep = Invoke-Tool "seed-prepare$pass" @(
                'prepare', '--connection', $sharedConn, '--database', $shared, '--server', $SqlServerName)
            Add-Result "seed-prepare$pass" 0 $prep.Exit $shared $prep.Log $null
        }
        $seedSnap = Join-Path $root 'snap-retry-seed'
        $resumeSnap = Join-Path $root 'snap-retry-resume'
        New-Item -ItemType Directory -Force -Path $seedSnap, $resumeSnap | Out-Null
        $seed = Invoke-Tool 'retry-seed' @(
            'job', '--scenario', 'retry-seed', '--connection', $sharedConn, '--database', $shared,
            '--server', $SqlServerName, '--snapshot', $seedSnap)
        Add-Result 'retry-seed' 0 $seed.Exit $shared $seed.Log (Get-DbState $shared (Get-SalesDate $seed.Text))
        $resume = Invoke-Tool 'retry-resume' @(
            'job', '--scenario', 'retry-resume', '--connection', $sharedConn, '--database', $shared,
            '--server', $SqlServerName, '--snapshot', $resumeSnap)
        $resumeSales = Get-SalesDate $resume.Text
        if ([string]::IsNullOrWhiteSpace($resumeSales)) { $resumeSales = Get-SalesDate $seed.Text }
        Add-Result 'retry-resume' 0 $resume.Exit $shared $resume.Log (Get-DbState $shared $resumeSales)
        if ($resume.Exit -eq 0 -and $null -eq $script:publishedDb) {
            $script:publishedDb = $shared
            $script:publishedSales = $resumeSales
        }
    }
    catch {
        Add-Result 'seed-resume' 0 3 '' (Redact $_.Exception.Message) $null
    }

    try {
        $aliasDb = New-FitDatabase 'aliasgate'
        $aliasConn = New-Connection $aliasDb
        foreach ($pass in 1, 2) {
            $prep = Invoke-Tool "alias-prepare$pass" @(
                'prepare', '--connection', $aliasConn, '--database', $aliasDb, '--server', $SqlServerName)
            Add-Result "alias-prepare$pass" 0 $prep.Exit $aliasDb $prep.Log $null
        }
        $baseline = Join-Path $toolDir 'baseline\AiFootBall.Core.dll'
        if (-not (Test-Path -LiteralPath $baseline)) { throw "找不到旧 Core：$baseline" }
        $alias = Invoke-Tool 'alias-gate' @(
            'alias-gate', '--connection', $aliasConn, '--database', $aliasDb,
            '--server', $SqlServerName, '--baseline', $baseline)
        Add-Result 'alias-gate' 0 $alias.Exit $aliasDb $alias.Log (Get-DbState $aliasDb '')
    }
    catch {
        Add-Result 'alias-gate' 0 3 '' (Redact $_.Exception.Message) $null
    }

    if ($publishedDb) {
        $api = $null
        try {
            $apiCopy = Join-Path $root 'api'
            Copy-Item $appSrc $apiCopy -Recurse -Force
            $probe = Join-Path $apiCopy '_probe'
            if (Test-Path $probe) { Remove-Item $probe -Recurse -Force }
            Install-AcceptJobs $apiCopy
            $apiOut = Join-Path $root 'api.out.log'
            $apiErr = Join-Path $root 'api.err.log'
            $psi = New-Object System.Diagnostics.ProcessStartInfo
            $psi.FileName = 'cmd.exe'
            $psi.Arguments = '/c ' + (Format-ProcessArgument 'dotnet') + ' ' + (Format-ProcessArgument 'AiFootBall.Api.dll') + ' > ' + (Format-ProcessArgument $apiOut) + ' 2> ' + (Format-ProcessArgument $apiErr)
            $psi.WorkingDirectory = $apiCopy
            $psi.UseShellExecute = $false
            $psi.EnvironmentVariables['AIFOOTBALL_PORT'] = '5099'
            $psi.EnvironmentVariables['AIFOOTBALL_CONN'] = (New-Connection $publishedDb)
            $psi.EnvironmentVariables['HTTP_PROXY'] = 'http://127.0.0.1:9'
            $psi.EnvironmentVariables['HTTPS_PROXY'] = 'http://127.0.0.1:9'
            $psi.EnvironmentVariables['NO_PROXY'] = '127.0.0.1,localhost'
            [void]$psi.EnvironmentVariables.Remove('AIFOOTBALL_500_COOKIE')
            [void]$psi.EnvironmentVariables.Remove('SQLCMDPASSWORD')
            $api = New-Object System.Diagnostics.Process
            $api.StartInfo = $psi
            [void]$api.Start()
            $startLine = "pid=$($api.Id) started=$($api.StartTime.ToString('yyyy-MM-dd HH:mm:ss')) port=5099 jobsEnabled=false"
            Set-Content (Join-Path $root 'api-start.txt') $startLine -Encoding UTF8
            $runsBefore = Get-TableCount $publishedDb 'FbMilkRun'
            $picksBefore = Get-TableCount $publishedDb 'FbMilkPick'
            $healthOk = $false
            for ($i = 0; $i -lt 30; $i++) {
                Start-Sleep -Seconds 1
                try {
                    $health = Invoke-WebRequest -Uri 'http://127.0.0.1:5099/api/health' -UseBasicParsing -TimeoutSec 2
                    if ([int]$health.StatusCode -ne 200) { throw "health HTTP $($health.StatusCode)" }
                    Set-Content (Join-Path $root 'health.json') $health.Content -Encoding UTF8
                    $healthOk = $true
                    break
                }
                catch { }
            }
            if (-not $healthOk) { throw '测试 API 没有在 5099 返回 health' }
            $apiText = ''
            $off = 'API 日志是空的，不能把未启动当成调度已关闭'
            for ($n = 0; $n -lt 5; $n++) {
                $apiText = ''
                if (Test-Path -LiteralPath $apiOut) { $apiText += Read-ConsoleLog $apiOut }
                if (Test-Path -LiteralPath $apiErr) { $apiText += "`n" + (Read-ConsoleLog $apiErr) }
                $off = Test-SchedulerStayedOff $apiText
                if (-not $off) { break }
                Start-Sleep -Seconds 1
            }
            if ($off) { throw $off }
            $jobsHttp = Receive-Http 'http://127.0.0.1:5099/api/jobs'
            if ($jobsHttp.Status -ne 200) { throw "作业列表 HTTP $($jobsHttp.Status)，调度状态没有读到" }
            $jobsDoc = Read-JsonDocument $jobsHttp.Body
            # Describe() 只返回已 InitializeAsync 的 _entries。Jobs.Enabled=false 时宿主在初始化前返回，所以约定就是空数组。
            if ($jobsDoc.Kind -ne 'Array' -or $jobsDoc.Count -ne 0) {
                throw "调度已加载作业 kind=$($jobsDoc.Kind) count=$($jobsDoc.Count)，停用没有生效"
            }
            $since = $api.StartTime.AddSeconds(-2).ToString('yyyy-MM-dd HH:mm:ss')
            $jobRows = Invoke-Sql $publishedDb @"
SET NOCOUNT ON;
SELECT COUNT(*) FROM dbo.SyncLog
WHERE TaskName LIKE N'job:%' AND StartedAt >= '$since';
"@
            if ($jobRows.Exit -ne 0) { throw "调度停用后的作业行查询失败 $($jobRows.Exit)" }
            $jobCount = Get-FirstNonBlank $jobRows.Text
            if ($jobCount -ne '0') { throw "调度停用后仍写入了作业行 $jobCount" }
            $runsAfter = Get-TableCount $publishedDb 'FbMilkRun'
            $picksAfter = Get-TableCount $publishedDb 'FbMilkPick'
            if ($runsAfter -ne $runsBefore) { throw "测试 API 运行期间 FbMilkRun 从 $runsBefore 变为 $runsAfter" }
            if ($picksAfter -ne $picksBefore) { throw "测试 API 运行期间 FbMilkPick 从 $picksBefore 变为 $picksAfter" }
            if ($script:publishedSales -notmatch '^\d{4}-\d{2}-\d{2}$') { throw '真实发布没有给出受注日' }
            $boardDate = $script:publishedSales
            $picks = Receive-Http "http://127.0.0.1:5099/api/milk/picks?date=$boardDate"
            Set-Content (Join-Path $root 'picks.json') $picks.Body -Encoding UTF8
            if ($picks.Status -ne 200) { throw "当日榜 HTTP $($picks.Status)，不是可比较的榜" }
            $pickDoc = Read-JsonDocument $picks.Body
            if ($pickDoc.Kind -ne 'Array') { throw "当日榜不是 JSON 数组 kind=$($pickDoc.Kind)" }
            $empty = Receive-Http 'http://127.0.0.1:5099/api/milk/picks?date=1999-01-01'
            Set-Content (Join-Path $root 'picks-empty.json') $empty.Body -Encoding UTF8
            Assert-EmptyJsonArray $empty.Status $empty.Body
            $sql = Invoke-Sql $publishedDb @"
SET NOCOUNT ON;
DECLARE @d date = '$boardDate';
SELECT p.MatchNo, p.HomeTeam, p.AwayTeam, p.PlayType, p.OptionCode, p.OptionName, CONVERT(varchar(40), p.Odds)
FROM dbo.FbMilkPick p
INNER JOIN dbo.FbMilkRun r ON r.RunId = p.RunId
INNER JOIN dbo.FbMilkRunDate d ON d.RunId = r.RunId AND d.SalesDate = p.PickDate
WHERE p.PickDate = @d AND p.RunId IS NOT NULL AND r.Status = N'success'
  AND p.RunId = (
      SELECT TOP (1) r2.RunId
      FROM dbo.FbMilkRun r2
      INNER JOIN dbo.FbMilkRunDate d2 ON d2.RunId = r2.RunId
      WHERE d2.SalesDate = @d AND r2.Status = N'success'
      ORDER BY r2.StartedAt DESC, r2.RunId DESC)
ORDER BY p.MatchNo, p.PlayType, p.OptionCode;
"@
            Set-Content (Join-Path $root 'official-picks.txt') $sql.Text -Encoding UTF8
            if ($sql.Exit -ne 0) { throw "官方票查询退出 $($sql.Exit)" }
            $fromApi = Sort-TextLines (Convert-ApiBoardLines $pickDoc.Items).Lines
            $fromSql = Sort-TextLines (Convert-SqlBoardLines (Split-PipeRows $sql.Text).Rows).Lines
            $same = Test-SameLines $fromSql.Lines $fromApi.Lines
            $boardNote = "health=200 jobs=[] scheduler=off jobRows=$jobCount runs=$runsBefore->$runsAfter picks=$picksBefore->$picksAfter api=$($fromApi.Lines.Count) sql=$($fromSql.Lines.Count) fields=$same $startLine"
            if (-not $same -or $sql.Exit -ne 0) { throw $boardNote }
            Add-Result 'api-board' 0 0 $publishedDb $boardNote (Get-DbState $publishedDb $script:publishedSales)
        }
        catch {
            Add-Result 'api-board' 0 4 $publishedDb (Redact $_.Exception.Message) $null
        }
        finally {
            $killed = $false
            $apiPid = ''
            if ($api) { $apiPid = [string]$api.Id }
            if ($api -and -not $api.HasExited) {
                & taskkill.exe /PID $api.Id /T /F | Out-Null
                $killed = $true
            }
            $stop = "pid=$apiPid killed=$killed at=$((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))"
            try {
                $apiText = ''
                $outPath = Join-Path $root 'api.out.log'
                $errPath = Join-Path $root 'api.err.log'
                if (Test-Path -LiteralPath $outPath) { $apiText += Read-ConsoleLog $outPath }
                if (Test-Path -LiteralPath $errPath) { $apiText += "`n" + (Read-ConsoleLog $errPath) }
                Set-Content (Join-Path $root 'api.log') (Redact $apiText) -Encoding UTF8
            }
            catch {
                $stop += ' logRead=' + $_.Exception.Message
            }
            Set-Content (Join-Path $root 'api-stop.txt') $stop -Encoding UTF8
        }
    }
    else {
        Add-Result 'api-board' 0 4 '' '没有真实发布，不启动 API' $null
    }
}
catch {
    Add-Result 'script' 0 3 '' (Redact $_.Exception.Message) $null
}
finally {
    $summary = Convert-ResultsJson $results
    Set-Content (Join-Path $root 'summary.json') (Redact $summary) -Encoding UTF8
    $lines = New-Object System.Collections.Generic.List[string]
    $failed = New-Object System.Collections.Generic.List[object]
    foreach ($row in $results) {
        [void]$lines.Add((Format-SummaryLine $row))
        if ($row.Exit -ne $row.Expected -or -not [string]::IsNullOrWhiteSpace([string]$row.ReadError)) {
            [void]$failed.Add($row)
        }
    }
    Set-Content (Join-Path $root 'summary.txt') ($lines -join "`n") -Encoding UTF8
    Write-Output ("evidence=" + $root)
    Write-Output ("failed=" + $failed.Count)
    if ($failed.Count -gt 0) { exit 4 }
    exit 0
}
