# Shared helpers for setup.ps1, start.ps1 and stop.ps1.
# This file is dot-sourced by those scripts; you do not run it directly.
# Windows PowerShell 5.1 compatible. ASCII only (so it reads correctly with any file encoding).

# 'Continue' (not 'Stop') on purpose: in Windows PowerShell 5.1, 'Stop' turns any text a native
# tool writes to stderr (dotnet, npm, sqllocaldb) into a fatal error. Every native command's exit
# code is checked explicitly instead.
$ErrorActionPreference = 'Continue'

# Repository root = the folder above /scripts. Nothing is hard-coded to one computer.
$script:RepoRoot   = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$script:ApiProject = Join-Path $RepoRoot 'backend\Medora.Api'
$script:Solution   = Join-Path $RepoRoot 'backend\Medora.slnx'
$script:Frontend   = Join-Path $RepoRoot 'frontend'
$script:RunDir     = Join-Path $RepoRoot '.medora-run'      # git-ignored; holds process ids for stop.ps1
$script:PidFile    = Join-Path $RunDir 'processes.json'
$script:LocalDbInstance = 'MSSQLLocalDB'
$script:DevDatabase     = 'MedoraDev'
$script:TestDatabase    = 'MedoraTest'
$script:ApiPort  = 7149
$script:WebPort  = 4200
$script:WebUrl   = 'http://localhost:4200'

function Write-Step([string]$text) { Write-Host ''; Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Ok([string]$text)   { Write-Host "    [OK]   $text" -ForegroundColor Green }
function Write-Info([string]$text) { Write-Host "    $text" }
function Write-Warn2([string]$text){ Write-Host "    [WARN] $text" -ForegroundColor Yellow }

function Stop-WithError([string]$text) {
    Write-Host ''
    Write-Host "[STOPPED] $text" -ForegroundColor Red
    Write-Host ''
    exit 1
}

function Test-Command([string]$name) { return [bool](Get-Command $name -ErrorAction SilentlyContinue) }

# ---------------------------------------------------------------------------------------------
# Guard: refuse to run where Windows silently redirects AppData (for example inside the
# Claude desktop app, which is a packaged Windows app). In that environment the LocalDB
# instance list, the .NET user-secrets and the Data Protection keys are written into a private
# copy under %LOCALAPPDATA%\Packages\<app>\LocalCache, so a normal terminal cannot see them.
# Detection: write a tiny probe file into %LOCALAPPDATA%\Medora and check whether it landed
# inside a package folder instead. The probe is deleted immediately. A second check refuses to
# run when the script was started by the Claude app (claude.exe in the parent-process chain).
#
# FAIL-SAFE: if anything needed for the check cannot be done (no LOCALAPPDATA, probe cannot be
# written or read back, Packages folder cannot be listed), the script STOPS. It never assumes
# the terminal is safe just because the check could not run.
# ---------------------------------------------------------------------------------------------
function Stop-RedirectCheckFailed([string]$why) {
    Stop-WithError ("Could not verify that this terminal is free of AppData redirection: $why`n" +
        "          For safety nothing was changed. Run the script from a normal PowerShell window or the VS Code`n" +
        "          terminal, as your normal Windows user. If this keeps happening, use the manual steps in`n" +
        "          docs/team-setup-guide.md, section 5.")
}

function Stop-Redirected([string]$where) {
    Stop-WithError ("This terminal is running inside $where.`n" +
        "          Windows redirects AppData there, so the database list, demo password and encryption keys`n" +
        "          would be saved where your normal terminal cannot see them.`n" +
        "          Open a normal PowerShell window or the VS Code terminal and run this script again.`n" +
        "          (See docs/team-setup-guide.md, section 'LocalDB and AppData redirection'.)")
}

function Assert-NormalTerminal {
    # Check 1: started from the Claude app? (cheap, and does not depend on the file system)
    try {
        $procId = $PID
        for ($i = 0; $i -lt 12 -and $procId; $i++) {
            $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$procId" -ErrorAction Stop
            if (-not $proc) { break }
            if ($proc.Name -ieq 'claude.exe') { Stop-Redirected 'the Claude app (claude.exe started this terminal)' }
            if ($proc.ParentProcessId -eq $procId) { break }
            $procId = $proc.ParentProcessId
        }
    } catch {
        # The process list could not be read; check 2 below is the authoritative test.
    }

    # Check 2: AppData probe (authoritative). Nothing is written until the folder checks pass.
    # The API stores its keys in the Windows "known folder" LocalApplicationData, so that is the
    # folder that must be checked; %LOCALAPPDATA% must point to the same place.
    $known = [Environment]::GetFolderPath('LocalApplicationData')
    if ([string]::IsNullOrWhiteSpace($known) -or -not (Test-Path -LiteralPath $known)) {
        Stop-RedirectCheckFailed 'the Local AppData folder of this Windows user could not be found.'
    }
    if ([string]::IsNullOrWhiteSpace($env:LOCALAPPDATA) -or
        -not [string]::Equals($env:LOCALAPPDATA.TrimEnd('\'), $known.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
        Stop-RedirectCheckFailed "LOCALAPPDATA ('$env:LOCALAPPDATA') is not this user's Local AppData folder ('$known')."
    }
    # Every Windows 10/11 user profile has a Packages folder. If it is missing the check cannot be
    # trusted, so stop rather than assume the terminal is safe.
    $packages = Join-Path $known 'Packages'
    if (-not (Test-Path -LiteralPath $packages)) {
        Stop-RedirectCheckFailed "the folder '$packages' does not exist, so redirection cannot be ruled out."
    }
    $dir   = Join-Path $known 'Medora'
    $name  = '.redirect-probe-' + [guid]::NewGuid().ToString('N')
    $probe = Join-Path $dir $name
    $redirectedTo = $null
    $failure = $null
    try {
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force -ErrorAction Stop | Out-Null }
        Set-Content -LiteralPath $probe -Value 'probe' -Encoding Ascii -ErrorAction Stop
        $readBack = Get-Content -LiteralPath $probe -Raw -ErrorAction Stop
        if ($readBack -notmatch '^probe') { throw 'the probe file could not be read back.' }

        $packageDirs = Get-ChildItem -LiteralPath $packages -Directory -ErrorAction Stop
        foreach ($pkg in $packageDirs) {
            if (Test-Path -LiteralPath (Join-Path $pkg.FullName "LocalCache\Local\Medora\$name")) { $redirectedTo = $pkg.Name; break }
        }
    } catch {
        $failure = $_.Exception.Message
    } finally {
        Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue
    }
    if ($redirectedTo) { Stop-Redirected "a packaged Windows app ($redirectedTo)" }
    if ($failure)      { Stop-RedirectCheckFailed $failure }
}

function Test-ProjectRoot {
    if (-not (Test-Path $Solution) -or -not (Test-Path (Join-Path $Frontend 'package.json'))) {
        Stop-WithError "Could not find backend\Medora.slnx and frontend\package.json next to the scripts folder. Run the script from a full clone of the repository."
    }
}

# Returns $true when the DemoData:Password user-secret exists. The value is never printed.
function Test-DemoPasswordSet {
    $lines = & dotnet user-secrets list --project $ApiProject 2>$null
    if ($LASTEXITCODE -ne 0) { return $false }
    foreach ($l in $lines) { if ($l -match '^\s*DemoData:Password\s*=') { return $true } }
    return $false
}

function Get-ListeningProcessId([int]$port) {
    try {
        $c = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction Stop | Select-Object -First 1
        if ($c) { return [int]$c.OwningProcess }
    } catch { }
    return $null
}

function Start-LocalDb {
    if (-not (Test-Command 'sqllocaldb')) {
        Stop-WithError "SQL Server LocalDB (sqllocaldb.exe) was not found. Install SQL Server 2019 Express LocalDB - see docs/team-setup-guide.md, step 1."
    }
    $info = (& sqllocaldb info $LocalDbInstance 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $info -match 'not exist|doesn.t exist') {
        Write-Info "LocalDB instance '$LocalDbInstance' does not exist yet - creating it (this is the standard default instance)."
        & sqllocaldb create $LocalDbInstance -s | Out-Null
        if ($LASTEXITCODE -ne 0) { Stop-WithError "Could not create the LocalDB instance '$LocalDbInstance'." }
        $info = (& sqllocaldb info $LocalDbInstance 2>&1) -join "`n"
    }
    if ($info -notmatch 'State:\s+Running') {
        & sqllocaldb start $LocalDbInstance | Out-Null
        if ($LASTEXITCODE -ne 0) { Stop-WithError "Could not start the LocalDB instance '$LocalDbInstance'." }
    }
    $version = if ($info -match 'Version:\s+([0-9.]+)') { $Matches[1] } else { 'unknown' }
    return $version
}

# Runs a read-only query against LocalDB 'master' and returns the first column of the first row.
# Uses the SqlClient built into Windows PowerShell, so sqlcmd is not required.
function Invoke-MasterScalar([string]$sql) {
    $cs = "Server=(localdb)\$LocalDbInstance;Database=master;Integrated Security=True;Connect Timeout=60"
    $conn = New-Object System.Data.SqlClient.SqlConnection $cs
    try {
        $conn.Open()
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = $sql
        return $cmd.ExecuteScalar()
    } finally { $conn.Dispose() }
}
