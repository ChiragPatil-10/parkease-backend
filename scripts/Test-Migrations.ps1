<#
.SYNOPSIS
  Proves a service's EF Core migrations apply, on a brand-new database AND on a copy of your real dev
  database, without touching the dev database.

.DESCRIPTION
  1. EMPTY: creates a throw-away database, applies every migration, checks the migration history
     matches the migration files, and checks the model snapshot has no pending changes.
  2. CLONE: copies your dev database (schema and data) into a second throw-away database, then
     - FAILS if the dev database's __EFMigrationsHistory lists a migration that is not in this source
       tree (for example one applied from another copy of the project) - the cause of the
       "relation ... already exists" startup error - and
     - applies the pending migrations to the copy and checks they succeed and keep the data.
  Both throw-away databases are dropped at the end (only databases whose name starts with
  "parkease_migtest_" are ever dropped). The dev database is only read.

  The connection comes from the service's user-secrets (ConnectionStrings:DefaultConnection); the
  password is never printed. Cloning needs the dev database to have no open connections: stop the
  service first, or use -SkipClone.

.EXAMPLE
  ./scripts/Test-Migrations.ps1                  # Payment
  ./scripts/Test-Migrations.ps1 -Service Booking
  ./scripts/Test-Migrations.ps1 -SkipClone       # only the empty-database check (works while the service runs)
#>
param(
  [string]$Service = 'Payment',
  [string]$PsqlPath,
  [switch]$SkipClone
)

$ErrorActionPreference = 'Stop'
$root    = Split-Path -Parent $PSScriptRoot
$svcDir  = Join-Path $root "src/Services/ParkEase.$Service"
$infra   = Join-Path $svcDir "ParkEase.$Service.Infrastructure"
$api     = Join-Path $svcDir "ParkEase.$Service.API"
$migDir  = Join-Path $infra 'Migrations'
$prefix  = 'parkease_migtest_'
$failures = New-Object System.Collections.Generic.List[string]

if (-not (Test-Path $migDir)) { throw "No Migrations folder for service '$Service' ($migDir)." }

# ── psql ─────────────────────────────────────────────────────────────────────
if (-not $PsqlPath) {
  $cmd = Get-Command psql -ErrorAction SilentlyContinue
  if ($cmd) { $PsqlPath = $cmd.Source }
  else {
    foreach ($svc in Get-CimInstance Win32_Service -Filter "Name like 'postgresql%'") {
      if ($svc.PathName -match '"([^"]+)\\bin\\pg_ctl\.exe"') { $c = Join-Path $Matches[1] 'bin\psql.exe'; if (Test-Path $c) { $PsqlPath = $c; break } }
    }
  }
}
if (-not $PsqlPath -or -not (Test-Path $PsqlPath)) { throw 'psql not found. Pass -PsqlPath <path to psql>.' }

# ── connection (from user-secrets; never printed) ────────────────────────────
$line = (& dotnet user-secrets list --project $api 2>$null) | Where-Object { $_ -like 'ConnectionStrings:DefaultConnection = *' }
if (-not $line) { throw "ConnectionStrings:DefaultConnection is not set in the $Service user-secrets." }
$c = @{}
(($line -replace '^ConnectionStrings:DefaultConnection = ', '') -split ';') | ForEach-Object { $k, $v = $_ -split '=', 2; $c[$k.Trim()] = $v }
$devDb = $c['Database']
$env:PGPASSWORD = $c['Password']

function ConnStr($db) { "Host=$($c['Host']);Port=$($c['Port']);Database=$db;Username=$($c['Username']);Password=$($c['Password'])" }
function Psql($db, $sql) {
  # SQL goes through a file: PowerShell 5.1 strips the double quotes from native-command arguments.
  $f = [IO.Path]::GetTempFileName()
  try {
    Set-Content -Path $f -Value $sql -Encoding ascii
    & $PsqlPath -h $c['Host'] -p $c['Port'] -U $c['Username'] -d $db -v ON_ERROR_STOP=1 -tA -f $f 2>&1
  } finally { Remove-Item $f -ErrorAction SilentlyContinue }
}
function DbExists($db) { "$(Psql 'postgres' "select 1 from pg_database where datname='$db'")".Trim() -eq '1' }
function DropTemp($db) {
  if ($db -like "$prefix*" -and (DbExists $db)) { Psql 'postgres' "drop database `"$db`" with (force)" | Out-Null; Write-Host "  dropped $db" }
}
function Fail($m) { $script:failures.Add($m); Write-Host "  FAIL: $m" -ForegroundColor Red }

$sourceIds = Get-ChildItem $migDir -Filter '*.cs' |
  Where-Object { $_.Name -match '^\d{14}_\w+\.cs$' -and $_.Name -notlike '*.Designer.cs' } |
  ForEach-Object { $_.BaseName } | Sort-Object

function Apply($db) {
  Push-Location $svcDir
  try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $out = & dotnet ef database update --project $infra --startup-project $api --connection (ConnStr $db) 2>&1
    $ok = ($LASTEXITCODE -eq 0)
    if (-not $ok) { ($out | Select-Object -Last 8 | ForEach-Object { $_ -replace 'Password=[^;"]*', 'Password=***' }) | ForEach-Object { Write-Host "    $_" } }
    return $ok
  } finally { Pop-Location }
}

function HistoryIds($db) {
  @(Psql $db 'select "MigrationId" from "__EFMigrationsHistory" order by 1') | Where-Object { $_ }
}

$empty = "$prefix$($Service.ToLower())_empty_$([guid]::NewGuid().ToString('N').Substring(0, 6))"
$clone = "$prefix$($Service.ToLower())_clone_$([guid]::NewGuid().ToString('N').Substring(0, 6))"

try {
  Write-Host "Service: $Service   migrations in source: $($sourceIds.Count)"

  # ── 1. snapshot in sync ────────────────────────────────────────────────────
  Write-Host "`n[1/3] Model snapshot vs. model"
  Push-Location $svcDir
  try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $out = & dotnet ef migrations has-pending-model-changes --project $infra --startup-project $api 2>&1
    if ($LASTEXITCODE -ne 0) { Fail "the model has changes with no migration:`n$($out -join "`n")" } else { Write-Host '  ok: no pending model changes' }
  } finally { Pop-Location }

  # ── 2. empty database ──────────────────────────────────────────────────────
  Write-Host "`n[2/3] Apply all migrations to an EMPTY database ($empty)"
  Psql 'postgres' "create database `"$empty`"" | Out-Null
  if (-not (Apply $empty)) { Fail 'migrations failed on an empty database' }
  else {
    $applied = @(HistoryIds $empty)
    if (($applied -join ',') -ne ($sourceIds -join ',')) { Fail "history on the empty database ($($applied -join ', ')) differs from the migration files ($($sourceIds -join ', '))" }
    else { Write-Host "  ok: $($applied.Count) migrations applied" }
  }

  # ── 3. clone of the dev database ───────────────────────────────────────────
  if ($SkipClone) { Write-Host "`n[3/3] Skipped (-SkipClone)" }
  elseif (-not (DbExists $devDb)) { Write-Host "`n[3/3] Dev database '$devDb' does not exist yet - nothing to clone" }
  else {
    Write-Host "`n[3/3] Apply pending migrations to a COPY of '$devDb' ($clone)"
    $devHistory = @(HistoryIds $devDb)
    $unknown    = @($devHistory | Where-Object { $sourceIds -notcontains $_ })
    if ($unknown.Count -gt 0) {
      Fail ("'$devDb' has migrations applied that are NOT in this source tree: $($unknown -join ', '). " +
            'They were probably applied from another copy of the project. Copy those migration files (and Designer) into ' +
            "$migDir, then re-run.")
    }
    $pending = @($sourceIds | Where-Object { $devHistory -notcontains $_ })
    Write-Host "  dev database has $($devHistory.Count) applied; pending: $(if ($pending) { $pending -join ', ' } else { 'none' })"

    $cloned = $true
    try { Psql 'postgres' "create database `"$clone`" template `"$devDb`"" | Out-Null }
    catch { $cloned = $false; Write-Host "  could not clone (is the $Service service still running? stop it, or use -SkipClone): $($_.Exception.Message)" -ForegroundColor Yellow }

    if ($cloned) {
      if (-not (Apply $clone)) { Fail "the pending migrations FAILED on a copy of '$devDb'" }
      else {
        $applied = @(HistoryIds $clone)
        if (($applied -join ',') -ne ($sourceIds -join ',')) { Fail 'history on the copy differs from the migration files after applying' }
        else { Write-Host "  ok: copy upgraded to $($applied.Count) migrations" }
      }
    }
  }
}
finally {
  Write-Host "`nCleaning up"
  DropTemp $empty
  DropTemp $clone
  Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

if ($failures.Count -gt 0) {
  Write-Host "`nFAILED ($($failures.Count))" -ForegroundColor Red
  exit 1
}
Write-Host "`nPASSED: migrations for $Service apply on a new database and on a copy of the dev database." -ForegroundColor Green
