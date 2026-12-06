<#
.SYNOPSIS
    Starts Medora: the ASP.NET Core API and the Angular web app, each in its own window.

.DESCRIPTION
    Run from a normal PowerShell window or the VS Code terminal, in the repository folder:

        .\scripts\start.ps1

    - Starts SQL Server LocalDB (MSSQLLocalDB) if it is not running.
    - Opens a "Medora API" window   (https://localhost:7149, dotnet run).
    - Opens a "Medora Web" window   (http://localhost:4200, npm start with the /api proxy).
    - Waits until web app -> API -> database answers, then opens your browser.

    On start-up the API creates its encryption keys (first run only) in %LOCALAPPDATA%\Medora\keys
    and seeds the fictional demo data (idempotent: it never duplicates anything).

    Stop everything with .\scripts\stop.ps1 (or close the two windows).

.PARAMETER NoBrowser
    Do not open the browser when the app is ready.

.PARAMETER TimeoutSeconds
    How long to wait for the app to become ready (the first Angular build can be slow). Default 240.
#>
[CmdletBinding()]
param(
    [switch]$NoBrowser,
    [int]$TimeoutSeconds = 240
)

. (Join-Path $PSScriptRoot '_common.ps1')

Write-Host ''
Write-Host 'Starting Medora' -ForegroundColor White
Test-ProjectRoot

Write-Step 'Checking that this is a normal terminal (no AppData redirection)'
Assert-NormalTerminal
Write-Ok 'Normal terminal'

Write-Step 'Checking that setup has been run'
if (-not (Test-Path (Join-Path $Frontend 'node_modules'))) { Stop-WithError 'Frontend packages are missing. Run .\scripts\setup.ps1 first.' }
if (-not (Test-DemoPasswordSet)) { Write-Warn2 'No demo password in user-secrets: the API will start but will NOT create demo accounts. Run .\scripts\setup.ps1 to set one.' }
else { Write-Ok 'Setup looks complete' }

Write-Step "Starting SQL Server LocalDB ($LocalDbInstance)"
$v = Start-LocalDb
Write-Ok "LocalDB $v running"

Write-Step 'Checking ports'
$apiBusy = Get-ListeningProcessId $ApiPort
$webBusy = Get-ListeningProcessId $WebPort
if ($apiBusy -or $webBusy) {
    $who = @()
    if ($apiBusy) { $who += "port $ApiPort (process $apiBusy)" }
    if ($webBusy) { $who += "port $WebPort (process $webBusy)" }
    Stop-WithError ("Already in use: " + ($who -join ', ') + ".`n          Medora may already be running. Run .\scripts\stop.ps1 first, or close the program using the port.")
}
Write-Ok "Ports $ApiPort and $WebPort are free"

# Each server runs in its own visible window so you can read its log. The windows are started with
# -Command (not a script file), so the execution policy is not involved, and -NoProfile so personal
# profile scripts cannot interfere.
# Ownership: every window gets a random run id in its command line, and its exact start time is
# recorded. stop.ps1 only stops a process whose id, name, run id AND start time all still match,
# so a reused process id or an unrelated PowerShell window can never be stopped by mistake.
$runId = [guid]::NewGuid().ToString('N')
function Start-ServerWindow([string]$title, [string]$workingDir, [string]$command) {
    $safeDir = $workingDir.Replace("'", "''")   # folder names containing an apostrophe
    $inner = "`$env:MEDORA_RUN_ID = '$runId'; `$Host.UI.RawUI.WindowTitle = '$title'; Set-Location -LiteralPath '$safeDir'; " +
             "Write-Host '$title - close this window or run .\scripts\stop.ps1 to stop.' -ForegroundColor Cyan; $command"
    return Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-NoExit', '-Command', $inner) -PassThru
}

function Get-StartTicks($process) {
    try { return $process.StartTime.ToUniversalTime().Ticks } catch { return 0 }
}

Write-Step 'Starting the API window (dotnet run, https profile)'
$api = Start-ServerWindow 'Medora API' $RepoRoot 'dotnet run --project backend\Medora.Api --launch-profile https'
Write-Ok "API window started (process $($api.Id))"

Write-Step 'Starting the web app window (npm start)'
$web = Start-ServerWindow 'Medora Web' $Frontend 'npm.cmd start'
Write-Ok "Web window started (process $($web.Id))"

if (-not (Test-Path $RunDir)) { New-Item -ItemType Directory -Path $RunDir -Force | Out-Null }
[ordered]@{
    runId     = $runId
    repo      = $RepoRoot
    startedAt = (Get-Date).ToString('s')
    windows   = @(
        [ordered]@{ label = 'Medora API window'; id = $api.Id; startTicks = (Get-StartTicks $api) },
        [ordered]@{ label = 'Medora Web window'; id = $web.Id; startTicks = (Get-StartTicks $web) }
    )
} | ConvertTo-Json -Depth 4 | Set-Content -Path $PidFile -Encoding Ascii

# Ready = the Angular dev server proxies /api/health to the API, which checks the database.
Write-Step "Waiting for web app -> API -> database (up to $TimeoutSeconds s; the first build is the slowest)"
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$ready = $false
$last = ''
while ((Get-Date) -lt $deadline) {
    if ($api.HasExited -or $web.HasExited) { break }
    try {
        $r = Invoke-WebRequest -Uri "$WebUrl/api/health" -UseBasicParsing -TimeoutSec 5
        if ($r.StatusCode -eq 200) { $ready = $true; $healthBody = $r.Content; break }
        $last = "HTTP $($r.StatusCode)"
    } catch {
        $last = $_.Exception.Message
    }
    Start-Sleep -Seconds 3
}

if (-not $ready) {
    Write-Warn2 "Medora did not report healthy in time (last result: $last)."
    Write-Info  'Look at the "Medora API" and "Medora Web" windows for the error. Common causes:'
    Write-Info  ' - "Cannot open database MedoraDev": run .\scripts\setup.ps1 from a normal terminal.'
    Write-Info  ' - The first Angular build is still running: wait, then open the address below.'
    Write-Info  "Address: $WebUrl"
    exit 1
}

Write-Ok 'Web app, API and database are all responding'
# The API reports "Degraded" when MedoraDev is missing migrations (for example after pulling new code).
try {
    $pending = [int](($healthBody | ConvertFrom-Json).database.pendingMigrations)
    if ($pending -gt 0) {
        Write-Warn2 "MedoraDev is missing $pending database migration(s). Run .\scripts\stop.ps1, back up MedoraDev, then .\scripts\setup.ps1 (it only applies migrations; it never drops data)."
    }
} catch { }
Write-Host ''
Write-Host "Medora is running:  $WebUrl" -ForegroundColor Green
Write-Info "Development mailbox (verification / reset links): $WebUrl/dev/mailbox"
Write-Info 'Demo accounts are listed in docs/demo-guide.md. To see your demo password:'
Write-Info '    dotnet user-secrets list --project backend/Medora.Api'
Write-Info 'Stop with:  .\scripts\stop.ps1'
Write-Host ''
if (-not $NoBrowser) { Start-Process $WebUrl }
