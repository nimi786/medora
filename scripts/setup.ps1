<#
.SYNOPSIS
    One-time (and safe to repeat) setup of Medora on a Windows developer PC.

.DESCRIPTION
    Run from a normal PowerShell window or the VS Code terminal, in the repository folder:

        .\scripts\setup.ps1

    What it does, in order:
      1. Refuses to run inside a packaged app that redirects AppData (for example Claude Desktop).
      2. Checks the required software (.NET 10 SDK, Node.js, npm, SQL Server LocalDB, Git).
      3. Starts the LocalDB instance (MSSQLLocalDB) and checks that MedoraDev is not an orphaned file.
      4. Restores the local dotnet-ef tool, the .NET packages and the npm packages (npm ci).
      5. Makes sure an ASP.NET Core HTTPS development certificate exists (it is NOT trusted; nothing
         in Windows certificate trust is changed).
      6. Asks you for a demo password once and stores it in .NET user-secrets (outside the repository).
      7. Creates or updates the MedoraDev database with EF Core migrations (never drops anything).

    The encryption keys are created automatically by the API the first time it starts, in
    %LOCALAPPDATA%\Medora\keys on YOUR computer. Demo accounts and appointments are seeded
    automatically by the API on start-up (idempotent). Run .\scripts\start.ps1 next.

    The script never drops, resets or overwrites a database, never changes Windows security settings
    and never changes the PowerShell execution policy.

.PARAMETER RunTests
    Also run the backend tests (they use the separate MedoraTest database) and the frontend tests.

.PARAMETER ResetDemoPassword
    Ask for a new demo password even if one is already stored. Note: demo accounts that already
    exist in your database keep their old password (the seeder never changes existing accounts).
#>
[CmdletBinding()]
param(
    [switch]$RunTests,
    [switch]$ResetDemoPassword
)

. (Join-Path $PSScriptRoot '_common.ps1')

Write-Host ''
Write-Host 'Medora setup' -ForegroundColor White
Write-Host "Repository: $RepoRoot"

Test-ProjectRoot

# ---------- 1. Environment guard ----------
Write-Step 'Checking that this is a normal terminal (no AppData redirection)'
Assert-NormalTerminal
Write-Ok 'Normal terminal'

# ---------- 2. Required software ----------
Write-Step 'Checking required software'

if (-not (Test-Command 'git')) { Write-Warn2 'Git was not found on PATH. You need it to clone, commit and push (see the guide).' }
else { Write-Ok ((& git --version) -join ' ') }

if (-not (Test-Command 'dotnet')) { Stop-WithError '.NET SDK not found. Install the .NET 10 SDK (see docs/team-setup-guide.md, step 1).' }
$sdks = & dotnet --list-sdks
if (-not ($sdks | Where-Object { $_ -match '^10\.' })) {
    Stop-WithError ".NET 10 SDK not found (installed SDKs: $($sdks -join ', ')). Install the .NET 10 SDK."
}
Write-Ok (".NET SDK " + (& dotnet --version))

if (-not (Test-Command 'node')) { Stop-WithError 'Node.js not found. Install Node.js 24 LTS (see the guide, step 1).' }
$nodeVersion = ((& node --version) -join '').TrimStart('v')
$nodeParts = $nodeVersion.Split('.') | ForEach-Object { [int]$_ }
# Exactly the range Angular 21 declares in its package.json "engines": ^20.19.0 || ^22.12.0 || >=24.0.0
$nodeOk = ($nodeParts[0] -ge 24) -or ($nodeParts[0] -eq 22 -and $nodeParts[1] -ge 12) -or ($nodeParts[0] -eq 20 -and $nodeParts[1] -ge 19)
if (-not $nodeOk) { Stop-WithError "Node.js $nodeVersion is not supported by Angular 21 (needs 20.19+, 22.12+ or 24+). Install Node.js 24 LTS." }
if ($nodeParts[0] % 2 -eq 1) { Write-Warn2 "Node.js $nodeVersion is an odd-numbered (non-LTS) release; Angular warns about these. Node.js 24 LTS is recommended." }
else { Write-Ok "Node.js $nodeVersion" }

# npm.cmd (not npm) so the restricted PowerShell execution policy does not block npm.ps1.
if (-not (Test-Command 'npm.cmd')) { Stop-WithError 'npm.cmd not found. It is installed with Node.js.' }
Write-Ok ("npm " + ((& npm.cmd --version) -join ''))

# ---------- 3. LocalDB ----------
Write-Step "Starting SQL Server LocalDB ($LocalDbInstance)"
$localDbVersion = Start-LocalDb
if ($localDbVersion -like '15.*') { Write-Ok "LocalDB $localDbVersion (SQL Server 2019)" }
else { Write-Warn2 "LocalDB $localDbVersion is not SQL Server 2019 (15.x). The project targets 2019; newer versions normally work because the database uses compatibility level 150." }

try {
    $dataPath = [string](Invoke-MasterScalar "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))")
} catch {
    Stop-WithError "Could not connect to (localdb)\$LocalDbInstance : $($_.Exception.Message)"
}
if ([string]::IsNullOrWhiteSpace($dataPath)) { Stop-WithError "Could not read the LocalDB default data folder, so orphaned database files cannot be checked. Nothing was changed." }

# Orphaned-file check for BOTH databases. A database file (.mdf or .ldf) that exists while LocalDB
# does not list the database means it was created from another environment (see the guide,
# 'LocalDB and AppData redirection'). Creating the database again would fail, or risk the data, so
# setup stops and prints the non-destructive attach command instead. It never deletes, renames,
# attaches or overwrites anything itself.
$orphans = @()
foreach ($db in @($DevDatabase, $TestDatabase)) {
    try { $attached = [int](Invoke-MasterScalar "SELECT COUNT(*) FROM sys.databases WHERE name = N'$db'") }
    catch { Stop-WithError "Could not query LocalDB for database $db : $($_.Exception.Message)" }
    $mdf = Join-Path $dataPath "$db.mdf"
    $ldf = Join-Path $dataPath ($db + '_log.ldf')
    if ($attached -gt 0) {
        if ($db -eq $DevDatabase) { Write-Ok "Database $db exists - it will only be updated, never replaced." }
        else { Write-Ok "Database $db exists (used only by the backend tests)." }
    } elseif ((Test-Path -LiteralPath $mdf) -or (Test-Path -LiteralPath $ldf)) {
        $orphans += [pscustomobject]@{ Name = $db; Mdf = $mdf; Ldf = $ldf; HasMdf = (Test-Path -LiteralPath $mdf); HasLdf = (Test-Path -LiteralPath $ldf) }
    } elseif ($db -eq $DevDatabase) {
        Write-Info "Database $db does not exist yet - it will be created by the migrations below."
    } else {
        Write-Info "Database $db does not exist yet - the backend tests create it on their first run."
    }
}
if ($orphans.Count -gt 0) {
    $msg = "Found database files that are not attached to LocalDB (setup will not overwrite them):`n"
    foreach ($o in $orphans) {
        $msg += "`n          $($o.Name):  $($o.Mdf) [" + $(if ($o.HasMdf) { 'present' } else { 'MISSING' }) + "]"
        $msg += "`n          $(' ' * $o.Name.Length)   $($o.Ldf) [" + $(if ($o.HasLdf) { 'present' } else { 'MISSING' }) + "]"
    }
    $msg += "`n`n          1. Back up these files (copy them to another folder)."
    $msg += "`n          2. If both files of a database are present, attach it (this changes no data):"
    foreach ($o in ($orphans | Where-Object { $_.HasMdf -and $_.HasLdf })) {
        $msg += "`n`n          sqlcmd -S `"(localdb)\$LocalDbInstance`" -E -d master -Q `"CREATE DATABASE $($o.Name) ON (FILENAME='$($o.Mdf)'), (FILENAME='$($o.Ldf)') FOR ATTACH;`""
    }
    if ($orphans | Where-Object { -not ($_.HasMdf -and $_.HasLdf) }) {
        $msg += "`n`n          A file is MISSING for at least one database: do not attach or delete anything; ask the team first."
    }
    $msg += "`n`n          3. Run .\scripts\setup.ps1 again. See docs/team-setup-guide.md, section 7."
    Stop-WithError $msg
}

if ((Get-ListeningProcessId $ApiPort) -or (Get-ListeningProcessId $WebPort)) {
    Stop-WithError "Port $ApiPort or $WebPort is in use - Medora (or another program) is running. Run .\scripts\stop.ps1 first; npm ci cannot replace files that are in use."
}

# ---------- 4. Restore tools and packages ----------
Push-Location $RepoRoot
try {
    Write-Step 'Restoring the local dotnet-ef tool (dotnet tool restore)'
    & dotnet tool restore
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'dotnet tool restore failed. Check your internet connection and try again.' }
    Write-Ok 'dotnet-ef restored'

    Write-Step 'Restoring .NET packages (dotnet restore)'
    & dotnet restore $Solution
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'dotnet restore failed. Check your internet connection and try again.' }
    Write-Ok '.NET packages restored'

    Write-Step 'Installing frontend packages exactly as locked (npm ci) - this can take a few minutes'
    & npm.cmd ci --prefix $Frontend --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'npm ci failed. Close any running "npm start" window (it locks files) and try again.' }
    Write-Ok 'Frontend packages installed'

    # ---------- 5. HTTPS development certificate ----------
    Write-Step 'Checking the ASP.NET Core HTTPS development certificate'
    & dotnet dev-certs https --check --quiet 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) {
        Write-Ok 'Development certificate exists'
    } else {
        # Creates a certificate in YOUR user certificate store only. It is not trusted and no trust
        # settings are changed. The Angular dev proxy accepts it, so the browser never sees it.
        & dotnet dev-certs https | Out-Null
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'Could not create the HTTPS development certificate (dotnet dev-certs https).' }
        Write-Ok 'Development certificate created (not trusted - that is fine, see the guide)'
    }

    # ---------- 6. Demo password (user-secrets, outside Git) ----------
    Write-Step 'Configuring the demo password (stored in .NET user-secrets, never in the repository)'
    if ((Test-DemoPasswordSet) -and -not $ResetDemoPassword) {
        Write-Ok 'A demo password is already configured (value not shown).'
    } else {
        Write-Info 'Choose a password for the fictional demo accounts on THIS computer.'
        Write-Info 'Rules: at least 8 characters, with an upper-case letter, a lower-case letter and a digit.'
        while ($true) {
            $s1 = Read-Host '    Demo password' -AsSecureString
            $s2 = Read-Host '    Type it again' -AsSecureString
            $p1 = [System.Net.NetworkCredential]::new('', $s1).Password
            $p2 = [System.Net.NetworkCredential]::new('', $s2).Password
            if ($p1 -ne $p2) { Write-Warn2 'The two passwords do not match. Try again.'; continue }
            if ($p1.Length -lt 8 -or $p1 -cnotmatch '[A-Z]' -or $p1 -cnotmatch '[a-z]' -or $p1 -notmatch '[0-9]') {
                Write-Warn2 'Too weak: use 8+ characters with upper case, lower case and a digit.'; continue
            }
            break
        }
        # Piped as JSON on standard input so the password never appears on a command line.
        $json = @{ 'DemoData:Password' = $p1 } | ConvertTo-Json -Compress
        $json | & dotnet user-secrets set --project $ApiProject | Out-Null
        $p1 = $null; $p2 = $null; $json = $null
        if ($LASTEXITCODE -ne 0 -or -not (Test-DemoPasswordSet)) { Stop-WithError 'Could not save the demo password to user-secrets.' }
        Write-Ok 'Demo password saved to user-secrets (outside the repository).'
        Write-Info 'Note: demo accounts that already exist in MedoraDev keep the password they were created with.'
    }

    # ---------- 7. Database migrations ----------
    Write-Step "Creating / updating the $DevDatabase database (EF Core migrations - never drops data)"
    & dotnet tool run dotnet-ef database update --project $ApiProject
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Database migration failed. Read the error above; nothing was dropped or reset.' }
    Write-Ok "$DevDatabase is up to date"

    # ---------- Optional tests ----------
    if ($RunTests) {
        Write-Step 'Running backend tests (separate MedoraTest database)'
        & dotnet test $Solution
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'Backend tests failed. See the output above.' }
        Write-Ok 'Backend tests passed'

        Write-Step 'Running frontend unit tests'
        & npm.cmd --prefix $Frontend test -- --watch=false
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'Frontend tests failed. See the output above.' }
        Write-Ok 'Frontend tests passed'
    }
} finally {
    Pop-Location
}

$keyDir = Join-Path $env:LOCALAPPDATA 'Medora\keys'
Write-Host ''
Write-Host 'Setup complete.' -ForegroundColor Green
Write-Info "Encryption keys will be created on first start in: $keyDir (outside the repository; never commit or share them)."
Write-Info 'Demo accounts and appointments are created automatically when the API starts.'
Write-Info 'Next step:  .\scripts\start.ps1'
Write-Host ''
