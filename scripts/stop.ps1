<#
.SYNOPSIS
    Stops the Medora API and web app started by .\scripts\start.ps1.

.DESCRIPTION
    Run from a normal PowerShell window or the VS Code terminal, in the repository folder:

        .\scripts\stop.ps1

    It stops only Medora's own processes from THIS repository folder:
      1. the two windows recorded by start.ps1 (and everything running inside them), but only if
         the process id, process name, the random run id in its command line AND its start time
         all still match what start.ps1 recorded; then
      2. any process still listening on port 7149 or 4200 whose command line contains the full
         path of THIS repository (for example servers you started by hand with dotnet run /
         npm start). Another copy of Medora in a different folder is NOT stopped.
    Other programs are never stopped, even if they use those ports - you are told about them instead.

    SQL Server LocalDB is left running (other projects may use it); it shuts itself down when idle.
    No database, key or setting is changed.
#>
[CmdletBinding()]
param()

. (Join-Path $PSScriptRoot '_common.ps1')

Write-Host ''
Write-Host 'Stopping Medora' -ForegroundColor White

function Test-Contains([string]$text, [string]$part) {
    if ([string]::IsNullOrEmpty($text) -or [string]::IsNullOrEmpty($part)) { return $false }
    return $text.IndexOf($part, [StringComparison]::OrdinalIgnoreCase) -ge 0
}

function Stop-Tree([int]$processId, [string]$label) {
    if (-not (Get-Process -Id $processId -ErrorAction SilentlyContinue)) { return $false }
    # taskkill /T stops the process and all of its children (dotnet, node, ...).
    & taskkill.exe /PID $processId /T /F 2>&1 | Out-Null
    if ($LASTEXITCODE -eq 0) { Write-Ok "Stopped $label (process $processId)"; return $true }
    Write-Warn2 "Could not stop $label (process $processId). Close its window manually."
    return $false
}

$stopped = 0

# ---------- 1. Windows recorded by start.ps1 ----------
Write-Step 'Stopping the windows opened by start.ps1'
if (Test-Path $PidFile) {
    $saved = $null
    try { $saved = Get-Content $PidFile -Raw | ConvertFrom-Json } catch { }
    if (-not $saved -or -not $saved.runId -or -not $saved.windows) {
        Write-Warn2 'The record from start.ps1 is unreadable or from an older version; skipping it (ports are checked below).'
    } else {
        foreach ($w in $saved.windows) {
            $p = Get-CimInstance Win32_Process -Filter "ProcessId=$([int]$w.id)" -ErrorAction SilentlyContinue
            if (-not $p) { Write-Info "$($w.label) is already closed."; continue }
            $live = Get-Process -Id ([int]$w.id) -ErrorAction SilentlyContinue
            $ticks = 0; try { $ticks = $live.StartTime.ToUniversalTime().Ticks } catch { }
            $sameName  = $p.Name -ieq 'powershell.exe'
            $sameRun   = Test-Contains ([string]$p.CommandLine) ([string]$saved.runId)
            $sameStart = ([int64]$w.startTicks -ne 0) -and ([int64]$w.startTicks -eq $ticks)
            if ($sameName -and $sameRun -and $sameStart) {
                if (Stop-Tree ([int]$w.id) $w.label) { $stopped++ }
            } else {
                Write-Info "Process $($w.id) is no longer the $($w.label) (id reused) - not stopped."
            }
        }
    }
    Remove-Item $PidFile -Force -ErrorAction SilentlyContinue
} else {
    Write-Info 'No record from start.ps1 (nothing started by it, or already stopped).'
}

# ---------- 2. Anything from THIS repository still on the ports ----------
Write-Step "Checking ports $ApiPort and $WebPort"
Start-Sleep -Seconds 1
foreach ($port in @($ApiPort, $WebPort)) {
    $owner = Get-ListeningProcessId $port
    if (-not $owner) { Write-Ok "Port $port is free"; continue }
    $p = Get-CimInstance Win32_Process -Filter "ProcessId=$owner" -ErrorAction SilentlyContinue
    $cmd  = if ($p) { [string]$p.CommandLine } else { '' }
    $name = if ($p) { $p.Name } else { 'unknown' }
    # Ours only if its command line contains this repository's full path (case-insensitive, literal).
    if (Test-Contains $cmd $RepoRoot) {
        if (Stop-Tree $owner "$name on port $port") { $stopped++ }
    } else {
        Write-Warn2 "Port $port is used by '$name' (process $owner), which is not from this repository folder. Not stopped."
    }
}

Write-Host ''
if ($stopped -gt 0) { Write-Host "Medora stopped ($stopped process tree(s))." -ForegroundColor Green }
else { Write-Host 'Nothing to stop - Medora was not running.' -ForegroundColor Green }
Write-Host ''
