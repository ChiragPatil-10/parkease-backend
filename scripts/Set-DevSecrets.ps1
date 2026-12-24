<#
.SYNOPSIS
  Stores the local-development secrets for every ParkEase service in .NET user-secrets
  (kept in your user profile, outside the repository).

.DESCRIPTION
  Generates one random JWT signing key and one random internal service key and shares them
  with every service that needs them. Values you do not pass are skipped (or left as they are
  if already stored), so it is safe to re-run. Nothing is written to the repository.

.EXAMPLE
  ./scripts/Set-DevSecrets.ps1 -PostgresPassword 'my-local-postgres-password'

.EXAMPLE
  ./scripts/Set-DevSecrets.ps1 -PostgresPassword 'pw' -AdminEmail admin@parkease.com -AdminPassword 'Admin@123'

.EXAMPLE
  # Only add the Razorpay webhook secret (every other value already stored is kept)
  ./scripts/Set-DevSecrets.ps1 -PostgresPassword 'pw' -RazorpayWebhookSecret 'a-long-random-string'
#>
param(
  [Parameter(Mandatory)][string]$PostgresPassword,
  [string]$PostgresUser     = 'postgres',
  [string]$PostgresHost     = 'localhost',
  [int]   $PostgresPort     = 5432,
  [string]$RabbitMqPassword = 'guest',          # matches docker-compose.yml's default
  [string]$AdminEmail,                           # optional: first Admin account (Auth only)
  [string]$AdminPassword,
  [string]$GoogleClientId,     [string]$GoogleClientSecret,   # Auth: Google sign-in
  [string]$RazorpayKeyId,      [string]$RazorpayKeySecret,    # Payment
  [string]$RazorpayWebhookSecret,                              # Payment: the secret set on the Razorpay webhook
  [string]$SmtpUsername,       [string]$SmtpPassword,         # Notification (Brevo SMTP)
  [switch]$Regenerate                                          # replace existing JWT/internal keys
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function New-RandomKey([int]$bytes = 48) {
  $b = New-Object byte[] $bytes
  [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
  [Convert]::ToBase64String($b)
}

# service folder -> database name (null = the service has no database)
$services = [ordered]@{
  'ParkEase.Auth'         = 'parkease_auth_dev'
  'ParkEase.Booking'      = 'parkease_bookings_dev'
  'ParkEase.Gateway'      = $null
  'ParkEase.Notification' = 'parkease_notification_dev'
  'ParkEase.ParkingLot'   = 'parkease_parkinglot'
  'ParkEase.Payment'      = 'parkease_payments_dev'
  'ParkEase.Spot'         = 'parkease_spots_dev'
  'ParkEase.Vehicle'      = 'parkease_vehicles_dev'
}
# services that call or serve the internal gRPC/HTTP endpoints (need the shared internal key)
$needsInternalKey = 'ParkEase.Auth', 'ParkEase.Booking', 'ParkEase.Notification',
                    'ParkEase.ParkingLot', 'ParkEase.Payment', 'ParkEase.Spot', 'ParkEase.Vehicle'
$needsRabbitMq    = 'ParkEase.Auth', 'ParkEase.Booking', 'ParkEase.Notification',
                    'ParkEase.Payment', 'ParkEase.Spot', 'ParkEase.Vehicle'

$jwtKey      = New-RandomKey
$internalKey = New-RandomKey

function Set-Secret($csproj, $existing, $name, $value, [switch]$Replace) {
  if ([string]::IsNullOrEmpty($value)) { return }
  if ($existing.ContainsKey($name) -and -not $Replace) { return }
  & dotnet user-secrets set $name $value --project $csproj | Out-Null
  Write-Host ("  {0}" -f $name)
}

# Keep one JWT / internal key across services: reuse what is already stored unless -Regenerate.
$sharedJwt = $null; $sharedInternal = $null
if (-not $Regenerate) {
  foreach ($svc in $services.Keys) {
    $csproj = Join-Path $root "src/Services/$svc/$svc.API/$svc.API.csproj"
    if (-not (Test-Path $csproj)) { continue }
    foreach ($line in (& dotnet user-secrets list --project $csproj 2>$null)) {
      if (-not $sharedJwt      -and $line -match '^Jwt:Secret = (.+)$')              { $sharedJwt      = $Matches[1] }
      if (-not $sharedInternal -and $line -match '^InternalApi:ServiceKey = (.+)$') { $sharedInternal = $Matches[1] }
    }
  }
}
if ($sharedJwt)      { $jwtKey      = $sharedJwt }
if ($sharedInternal) { $internalKey = $sharedInternal }

foreach ($svc in $services.Keys) {
  $csproj = Join-Path $root "src/Services/$svc/$svc.API/$svc.API.csproj"
  if (-not (Test-Path $csproj)) { Write-Warning "skipping $svc (project not found)"; continue }

  Write-Host $svc
  & dotnet user-secrets init --project $csproj | Out-Null
  $existing = @{}
  foreach ($line in (& dotnet user-secrets list --project $csproj 2>$null)) {
    if ($line -match '^(.+?) = ') { $existing[$Matches[1]] = $true }
  }

  Set-Secret $csproj $existing 'Jwt:Secret' $jwtKey -Replace:$Regenerate
  if ($needsInternalKey -contains $svc) { Set-Secret $csproj $existing 'InternalApi:ServiceKey' $internalKey -Replace:$Regenerate }
  if ($needsRabbitMq    -contains $svc) { Set-Secret $csproj $existing 'RabbitMq:Password' $RabbitMqPassword }
  if ($services[$svc]) {
    $conn = "Host=$PostgresHost;Port=$PostgresPort;Database=$($services[$svc]);Username=$PostgresUser;Password=$PostgresPassword"
    Set-Secret $csproj $existing 'ConnectionStrings:DefaultConnection' $conn
  }
  switch ($svc) {
    'ParkEase.Auth' {
      Set-Secret $csproj $existing 'OAuth:Google:ClientId'     $GoogleClientId
      Set-Secret $csproj $existing 'OAuth:Google:ClientSecret' $GoogleClientSecret
      Set-Secret $csproj $existing 'AdminSeed:Email'           $AdminEmail
      Set-Secret $csproj $existing 'AdminSeed:Password'        $AdminPassword
    }
    'ParkEase.Payment' {
      Set-Secret $csproj $existing 'Razorpay:KeyId'     $RazorpayKeyId
      Set-Secret $csproj $existing 'Razorpay:KeySecret' $RazorpayKeySecret
      Set-Secret $csproj $existing 'Razorpay:WebhookSecret' $RazorpayWebhookSecret
    }
    'ParkEase.Notification' {
      Set-Secret $csproj $existing 'Smtp:Username' $SmtpUsername
      Set-Secret $csproj $existing 'Smtp:Password' $SmtpPassword
    }
  }
}
Write-Host "Done. Secrets are stored in your user profile (dotnet user-secrets), not in the repository."
