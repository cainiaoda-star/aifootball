#Requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string] $SourceZip,
    [string] $ExpectedSha256 = "750A586EBCF79028AF306504F3DD008F4AA27DCD6C7F2DD7170CF739615B91F6",
    [Parameter(Mandatory = $true)][string] $SqlConnectionString,
    [string] $PickDate = "2026-12-16",
    [int] $ListenPort = 5199
)
$ErrorActionPreference = "Stop"
$tag = "aifootball-candidate-20261219-b6b8cb9-prod-merge"
$root = Join-Path $env:USERPROFILE "AiFootballVerify\bd-$tag"
$zipDest = Join-Path $root "incoming\$tag.zip"
$extract = Join-Path $root "unzip"
$apiDir = Join-Path $extract "$tag\app\api"
$logDir = Join-Path $root "logs"
$reportPath = Join-Path $root "verify-report.json"
if ($env:COMPUTERNAME -notmatch "SQL2025") { throw "SQL2025TEST only; got $($env:COMPUTERNAME)" }
if ($SqlConnectionString -match "WinSev25|192\.168\.1\.222|WINSEV25") { throw "prod conn refused" }
New-Item -ItemType Directory -Force -Path (Split-Path $zipDest), $logDir | Out-Null
if (-not (Test-Path $SourceZip)) { throw "missing zip $SourceZip" }
Copy-Item $SourceZip $zipDest -Force
$hash = (Get-FileHash -Algorithm SHA256 $zipDest).Hash.ToUpperInvariant()
if ($hash -ne $ExpectedSha256.ToUpperInvariant()) { throw "sha256 $hash vs $ExpectedSha256" }
if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
Expand-Archive $zipDest -DestinationPath $extract -Force
if (-not (Test-Path (Join-Path $apiDir "AiFootBall.Api.dll"))) { throw "bad unzip" }
$jobs = Join-Path $apiDir "jobs.json"
$bak = "$jobs.bak-verify"
if (-not (Test-Path $bak)) { Copy-Item $jobs $bak -Force }
$jo = Get-Content $jobs -Raw -Encoding UTF8 | ConvertFrom-Json
$jo.Jobs.Enabled = $false
$jo | ConvertTo-Json -Depth 20 | Set-Content $jobs -Encoding UTF8
$env:ConnectionStrings__AiFootBall = $SqlConnectionString
$env:AIFOOTBALL_PORT = "$ListenPort"
Remove-Item Env:AIFOOTBALL_ISOLATE -ErrorAction SilentlyContinue
Remove-Item Env:AIFOOTBALL_ACCEPT_DATABASE -ErrorAction SilentlyContinue
Remove-Item Env:ASPNETCORE_URLS -ErrorAction SilentlyContinue
$dotnet = "C:\Program Files\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = (Get-Command dotnet -ErrorAction Stop).Source }
$apiDll = Join-Path $apiDir "AiFootBall.Api.dll"
$proc = Start-Process $dotnet -ArgumentList @($apiDll) -WorkingDirectory $apiDir -PassThru -RedirectStandardOutput (Join-Path $logDir "out.log") -RedirectStandardError (Join-Path $logDir "err.log")
$issues = New-Object System.Collections.Generic.List[string]
try {
  $ok = $false
  for ($i=0; $i -lt 60; $i++) {
    Start-Sleep 1
    try { $null = Invoke-RestMethod "http://127.0.0.1:$ListenPort/api/health" -TimeoutSec 3; $ok=$true; break } catch {}
    if ($proc.HasExited) { break }
  }
  if (-not $ok) { throw "health fail port $ListenPort" }
  Add-Type -AssemblyName System.Data
  $cn = New-Object System.Data.SqlClient.SqlConnection($SqlConnectionString)
  $cn.Open()
  $cmd = $cn.CreateCommand()
  $cmd.CommandText = "SELECT COUNT(*) FROM dbo.FbBdSpfPick WHERE PickDate=@d AND HandicapModelProb IS NOT NULL"
  $null = $cmd.Parameters.AddWithValue("@d", $PickDate)
  $dual = [int]$cmd.ExecuteScalar()
  $cn.Close()
  if ($dual -lt 1) { $issues.Add("dualProbRows=$dual") }
  $spf = Invoke-RestMethod "http://127.0.0.1:$ListenPort/api/bd/spf-picks?date=$PickDate" -TimeoutSec 120
  if (-not ($spf.PSObject.Properties.Name -contains "curatedPicks")) { $issues.Add("no curatedPicks") }
  if (-not ($spf.PSObject.Properties.Name -contains "curatedAudit")) { $issues.Add("no curatedAudit") }
  if (@($spf.curatedPicks).Count -gt 4) { $issues.Add("curated>4") }
  $sw = Invoke-RestMethod "http://127.0.0.1:$ListenPort/api/bd/ticket-switch" -TimeoutSec 60
  foreach ($p in @("enabled","acceptancePassed","dualProbSettledSamples","minRequiredSamples","liveStats")) {
    if (-not ($sw.PSObject.Properties.Name -contains $p)) { $issues.Add("ticket-switch missing $p") }
  }
  if ($sw.dualProbSettledSamples -lt 1) { $issues.Add("dualProbSettledSamples=0") }
  $report = [ordered]@{ verifiedAt=(Get-Date).ToString("o"); machine=$env:COMPUTERNAME; sha256=$hash; dualProbRows=$dual; curatedPickCount=@($spf.curatedPicks).Count; curatedAuditCount=@($spf.curatedAudit).Count; ticketSwitch=$sw; issues=$issues }
  $report | ConvertTo-Json -Depth 8 | Set-Content $reportPath -Encoding UTF8
  if ($issues.Count -gt 0) { Write-Warning ($issues -join "; "); exit 2 }
  Write-Host "PASS"
  exit 0
} finally {
  if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
}
