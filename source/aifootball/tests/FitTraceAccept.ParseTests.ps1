# Windows PowerShell 5.1 only. No SQL connection.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -ne 5 -or $PSVersionTable.PSEdition -ne 'Desktop') {
    Write-Output ("WRONG-HOST " + $PSVersionTable.PSVersion.ToString() + " " + $PSVersionTable.PSEdition)
    exit 2
}
$scriptPath = Join-Path $PSScriptRoot '..\src\AiFootBall.SaveChain\FitTraceAccept.ps1'
. $scriptPath -SelfTest
if (Get-Variable -Name root -Scope Script -ErrorAction SilentlyContinue) {
    Write-Output 'SELFTEST-RAN-MAIN'
    exit 2
}

$failed = New-Object System.Collections.Generic.List[string]
function Assert-True([bool]$cond, [string]$name) {
    if (-not $cond) { $script:failed.Add($name) | Out-Null; Write-Output ("FAIL " + $name) }
    else { Write-Output ("PASS " + $name) }
}
function Assert-Throws([scriptblock]$body, [string]$name, [string]$pattern) {
    $threw = $false
    $message = ''
    try { & $body } catch { $threw = $true; $message = $_.Exception.Message }
    Assert-True ($threw -and $message -match $pattern) $name
}

Assert-True ((@('[]' | ConvertFrom-Json).Count) -eq 1) 'host-empty-json-count-is-1'

function Split-RowsOld([string]$text) {
    $rows = @()
    foreach ($line in ($text -split "`r?`n")) {
        $trim = $line.Trim()
        if ($trim -notmatch '\|') { continue }
        $rows += , @($trim -split '\|' | ForEach-Object { $_.Trim() })
    }
    return $rows
}
$oldParts = 0
foreach ($parts in (Split-RowsOld "1|succeeded|1|20261119T170000-3eac44`r`n")) { $oldParts++ }
Assert-True ($oldParts -eq 4) 'host-single-row-unwraps-to-fields'

$empty = Read-JsonDocument '[]'
Assert-True ($empty.Kind -eq 'Array' -and $empty.Count -eq 0) 'json-empty-array'
$passEmpty = $true
try { Assert-EmptyJsonArray 200 '[]' } catch { $passEmpty = $false }
Assert-True $passEmpty 'json-empty-200-passes'

Assert-Throws { Assert-EmptyJsonArray 200 '[{"matchNo":"周三001"}]' } 'json-one-item' 'kind=Array count=1'
Assert-Throws { Assert-EmptyJsonArray 200 '[{"a":1},{"a":2}]' } 'json-two-items' 'kind=Array count=2'
Assert-Throws { Assert-EmptyJsonArray 200 'null' } 'json-null' 'kind=Null'
Assert-Throws { Assert-EmptyJsonArray 200 '{"matchNo":"周三001"}' } 'json-object' 'kind=Object'
Assert-Throws { Assert-EmptyJsonArray 200 'not-json' } 'json-malformed' 'kind=Malformed'
Assert-Throws { Assert-EmptyJsonArray 500 '[]' } 'json-http-500' 'HTTP 500'
Assert-Throws { Assert-EmptyJsonArray 404 '[]' } 'json-http-404' 'HTTP 404'
Assert-Throws { Assert-EmptyJsonArray 200 '"text"' } 'json-scalar' 'kind=Scalar'

$oneDoc = Read-JsonDocument '[{"matchNo":"周三001","homeTeam":"主队","awayTeam":"客队","playType":"spf","optionCode":"3","optionName":"胜","odds":1.5}]'
Assert-True ($oneDoc.Kind -eq 'Array' -and $oneDoc.Count -eq 1) 'json-one-count'
$oneLines = Convert-ApiBoardLines $oneDoc.Items
Assert-True ($oneLines.Lines.Count -eq 1 -and $oneLines.Lines[0] -eq '周三001|主队|客队|spf|3|胜|1.50') 'api-one-line'
$twoDoc = Read-JsonDocument '[{"matchNo":"B","homeTeam":"b","awayTeam":"b","playType":"spf","optionCode":"1","optionName":"负","odds":2},{ "matchNo":"A","homeTeam":"a","awayTeam":"a","playType":"spf","optionCode":"3","optionName":"胜","odds":1.25}]'
$twoLines = Sort-TextLines (Convert-ApiBoardLines $twoDoc.Items).Lines
Assert-True ($twoLines.Lines.Count -eq 2 -and $twoLines.Lines[0].StartsWith('A|')) 'api-two-sorted'

$sqlOne = Convert-SqlBoardLines (Split-PipeRows "周三001|主队|客队|spf|3|胜|1.5`r`n").Rows
Assert-True (Test-SameLines (Sort-TextLines $sqlOne.Lines).Lines $oneLines.Lines) 'sql-api-one-match'
Assert-True (-not (Test-SameLines $oneLines.Lines (Convert-ApiBoardLines $twoDoc.Items).Lines)) 'different-counts-not-same'

$task = "1|succeeded|1|20261119T170000-3eac44`r`n"
$run = "20261119T160000-aaaaaa|failed|第一轮`n20261119T170000-3eac44|success|`r"
$state = New-DbStateFromSqlText '2026-11-19' 0 $run 0 $task 0 "3`r`n" 0 "13`r`n(1 rows affected)`r`n"
Assert-True ([string]::IsNullOrWhiteSpace([string]$state.ReadError)) 'state-no-read-error'
Assert-True ($state.FinalTaskStatus -eq 'succeeded' -and $state.FinalTaskResultRunId -eq '20261119T170000-3eac44') 'state-one-task'
Assert-True ($state.FirstFailedRunId -eq '20261119T160000-aaaaaa' -and $state.RetryResultRunId -eq '20261119T170000-3eac44') 'state-runs'
Assert-True ($state.OfficialPicks -eq 3 -and $state.HistoricalSuccessRows -eq 13 -and $state.SalesDate -eq '2026-11-19') 'state-picks-caliber'
Assert-True ($state.Runs.Count -eq 2 -and $state.Tasks.Count -eq 1) 'state-row-counts'

$only = New-DbStateFromSqlText '2026-11-19' 0 "only|failed|原因" 0 '' 0 '0' 0 '0'
Assert-True ($only.FirstFailedRunId -eq 'only' -and $null -eq $only.RetryResultRunId -and $null -eq $only.FinalTaskStatus) 'state-single-failed-no-task'
Assert-True ($only.OfficialPicks -eq 0 -and $only.HistoricalSuccessRows -eq 0 -and [string]::IsNullOrWhiteSpace([string]$only.ReadError)) 'state-zero-counts'

$cr = New-DbStateFromSqlText '2026-11-19' 0 "r1|failed|甲`rr2|success|乙" 0 "9|stopped|2|" 0 '1' 0 '4'
Assert-True ($cr.Runs.Count -eq 2 -and $cr.Tasks.Count -eq 1 -and $cr.FinalTaskStatus -eq 'stopped' -and $cr.FinalTaskResultRunId -eq '') 'state-cr-and-empty-field'
Assert-True ($cr.Runs[1].FailReason -eq '乙') 'state-unicode'

$badCount = New-DbStateFromSqlText '2026-11-19' 0 '' 0 $task 0 '' 0 '13'
Assert-True ($badCount.ReadError -match 'OfficialPicks' -and $null -eq $badCount.OfficialPicks) 'missing-count-is-error'
$twoCount = New-DbStateFromSqlText '2026-11-19' 0 '' 0 '' 0 "3`n4" 0 '1'
Assert-True ($twoCount.ReadError -match '恰好一行') 'two-counts-is-error'
$badExit = New-DbStateFromSqlText '2026-11-19' 0 '' 0 $task 1 '3' 0 '13'
Assert-True ($badExit.ReadError -match '官方票查询退出 1' -and $null -eq $badExit.OfficialPicks) 'sql-exit-is-error'
$short = New-DbStateFromSqlText '2026-11-19' 0 '' 0 '1|succeeded' 0 '0' 0 '0'
Assert-True ($short.ReadError -match '任务行列数 2') 'short-task-row-is-error'

$script:results = New-Object System.Collections.Generic.List[object]
Add-Result 'claim-publish' 0 0 'FitTrace_x' 'note' $state
Assert-True ($script:results[0].Exit -eq 0 -and $script:results[0].HistoricalSuccessRows -eq 13 -and $script:results[0].SalesDate -eq '2026-11-19') 'add-result-keeps-fields'
Add-Result 'broken' 0 0 'FitTrace_x' 'note' $badCount
Assert-True ($script:results[1].Exit -eq 3 -and $script:results[1].ReadError -match 'OfficialPicks') 'read-error-does-not-pass'
$line = Format-SummaryLine $script:results[0]
Assert-True ($line -match 'sales=2026-11-19' -and $line -match 'history=13' -and $line -match 'picks=3' -and $line -match 'task=succeeded' -and $line -match 'resultRun=20261119T170000-3eac44' -and $line -match 'firstFailed=20261119T160000-aaaaaa') 'summary-line-contract'
$onlyLine = New-Object System.Collections.Generic.List[string]
[void]$onlyLine.Add($line)
$joined = $onlyLine -join "`n"
Assert-True ($joined -eq $line) 'one-summary-line-not-chars'

$json = Convert-ResultsJson $script:results
Assert-True ($json.StartsWith('[')) 'summary-json-array'
$doc = Read-JsonDocument $json
Assert-True ($doc.Kind -eq 'Array' -and $doc.Count -eq 2) 'summary-json-two'
$first = $doc.Items[0]
Assert-True ((Get-JsonField $first 'SalesDate') -eq '2026-11-19') 'summary-json-sales'
Assert-True ((Get-JsonField $first 'HistoricalSuccessRows') -eq '13' -and (Get-JsonField $first 'OfficialPicks') -eq '3') 'summary-json-picks'
$tasks = $null
foreach ($key in $first.Keys) { if ($key -eq 'Tasks') { $tasks = $first[$key] } }
Assert-True ($tasks -is [System.Collections.IList] -and $tasks.Count -eq 1) 'summary-json-one-task-array'
$emptyJson = Convert-ResultsJson (New-Object System.Collections.Generic.List[object])
Assert-True ((Read-JsonDocument $emptyJson).Count -eq 0) 'summary-json-empty'

$fixture = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\src\AiFootBall.SaveChain\schema\accept-jobs.json') -Raw -Encoding UTF8
Assert-True ((Test-AcceptJobsText $fixture $true) -eq '') 'accept-jobs-starts-enabled'
Assert-True ((Test-AcceptJobsText $fixture $false) -match '没有变成 false') 'accept-jobs-rejects-still-enabled'
$flipped = [regex]::Replace($fixture, '("Jobs"\s*:\s*\{\s*"Enabled"\s*:\s*)true', '${1}false', 1)
Assert-True ((Test-AcceptJobsText $flipped $false) -eq '') 'accept-jobs-flipped-off'
Assert-True ((Test-AcceptJobsText ($fixture + ' "milk-retry-check"') $true) -match 'milk-retry-check') 'accept-jobs-rejects-checker'
Assert-True ((Test-SchedulerStayedOff '') -match '日志是空的') 'scheduler-empty-log-fails'
Assert-True ((Test-SchedulerStayedOff '定时调度已在配置中关闭（Jobs:Enabled = false）') -eq '') 'scheduler-off-log-passes'
Assert-True ((Test-SchedulerStayedOff "定时调度已在配置中关闭（Jobs:Enabled = false）`n调度器已启动") -match '调度器已启动') 'scheduler-started-log-fails'

$acceptText = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8
Assert-True ($acceptText -notmatch 'ReadAllBytes') 'script-does-not-readallbytes'
Assert-True ($acceptText -notmatch 'ReadAllText') 'script-does-not-readalltext'
Assert-True ($acceptText -match 'FileShare\]::ReadWrite') 'script-shares-readwrite'
Assert-True ($acceptText -match 'Invoke-DiskAccept') 'script-runs-disk-accept'
foreach ($diskName in @('alias-audit-load', 'alias-audit-restart', 'alias-audit-delete', 'alias-audit-reject', 'alias-audit-readfail', 'slot-plan', 'fault-log')) {
    Assert-True ($acceptText.Contains($diskName)) ("script-has-" + $diskName)
}
Assert-True ($acceptText.Contains('19_sync_log.sql') -or (Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\src\AiFootBall.SaveChain\schema\order.txt') -Raw).Contains('19_sync_log.sql')) 'order-has-synclog'
$phrase = '定时调度已在配置中关闭（Jobs:Enabled = false）'
$share = Join-Path $env:TEMP ('fittrace-share-' + [guid]::NewGuid().ToString('N') + '.log')
$utf8 = New-Object System.Text.UTF8Encoding $false
[IO.File]::WriteAllText($share, $phrase, $utf8)
$held = New-Object System.IO.FileStream($share, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::ReadWrite)
try {
    $got = Read-ConsoleLog $share
    Assert-True ($got.Contains('Jobs:Enabled = false')) 'shared-log-read'
}
finally { $held.Dispose(); Remove-Item -LiteralPath $share -Force }
$gbkPath = Join-Path $env:TEMP ('fittrace-gbk-' + [guid]::NewGuid().ToString('N') + '.log')
[IO.File]::WriteAllBytes($gbkPath, [Text.Encoding]::GetEncoding(936).GetBytes($phrase))
try {
    $gotGbk = Read-ConsoleLog $gbkPath
    Assert-True ($gotGbk.Contains('Jobs:Enabled = false')) 'gbk-log-read'
}
finally { Remove-Item -LiteralPath $gbkPath -Force }
$locked = Join-Path $env:TEMP ('fittrace-lock-' + [guid]::NewGuid().ToString('N') + '.log')
[IO.File]::WriteAllText($locked, 'x', $utf8)
$exclusive = New-Object System.IO.FileStream($locked, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::None)
try {
    Assert-Throws { Read-ConsoleLog $locked } 'locked-log-throws' '进程|another process|used by'
}
finally { $exclusive.Dispose(); Remove-Item -LiteralPath $locked -Force }

if ($script:failed.Count -gt 0) {
    Write-Output ("FAILED " + $script:failed.Count)
    exit 1
}
Write-Output 'ALL-PASS'
exit 0
