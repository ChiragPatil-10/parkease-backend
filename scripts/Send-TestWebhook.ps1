<#
.SYNOPSIS
  Sends a signed, Razorpay-style webhook to a locally running Payment service, so you can test
  the webhook without a tunnel or the Razorpay dashboard.

.DESCRIPTION
  Builds a "payment.captured" (or "order.paid") payload for the given order, signs the exact
  bytes with HMAC-SHA256 using Razorpay:WebhookSecret, and POSTs it with the
  X-Razorpay-Signature header - the same thing Razorpay does.

  The webhook secret is read from the Payment service's user-secrets unless you pass
  -WebhookSecret. It is never printed.

  NOTE: the webhook is trusted by its signature alone, so this will confirm a real Pending booking
  whose order id you pass, with a made-up payment id. Use it on a test booking only.

.EXAMPLE
  # 1. create a booking (POST /api/bookings) and read the payment:
  #    GET /api/payments/booking/{id}  ->  gatewayOrderId, amountInPaise
  # 2. send the webhook:
  ./scripts/Send-TestWebhook.ps1 -OrderId order_Abc123 -AmountPaise 2000

.EXAMPLE
  ./scripts/Send-TestWebhook.ps1 -OrderId order_Abc123 -AmountPaise 2000 -Event order.paid
  ./scripts/Send-TestWebhook.ps1 -OrderId order_Abc123 -AmountPaise 2000 -BadSignature   # expect HTTP 400
#>
param(
  [Parameter(Mandatory)][string]$OrderId,
  [Parameter(Mandatory)][long]$AmountPaise,
  [string]$PaymentId = ('pay_test' + [guid]::NewGuid().ToString('N').Substring(0, 14)),
  [ValidateSet('payment.captured', 'order.paid')][string]$Event = 'payment.captured',
  [string]$Currency = 'INR',
  [string]$Url = 'http://localhost:5000/api/payments/webhook',   # through the Gateway; Payment itself: http://localhost:5088/...
  [string]$WebhookSecret,
  [switch]$BadSignature
)

$ErrorActionPreference = 'Stop'

if (-not $WebhookSecret) {
  $root    = Split-Path -Parent $PSScriptRoot
  $csproj  = Join-Path $root 'src/Services/ParkEase.Payment/ParkEase.Payment.API/ParkEase.Payment.API.csproj'
  foreach ($line in (& dotnet user-secrets list --project $csproj 2>$null)) {
    if ($line -match '^Razorpay:WebhookSecret = (.+)$') { $WebhookSecret = $Matches[1] }
  }
  if (-not $WebhookSecret) {
    throw "Razorpay:WebhookSecret is not set. Run ./scripts/Set-DevSecrets.ps1 -PostgresPassword '<pw>' -RazorpayWebhookSecret '<secret>' (then restart Payment), or pass -WebhookSecret."
  }
}

$entity = [ordered]@{ id = $PaymentId; entity = 'payment'; order_id = $OrderId; amount = $AmountPaise; currency = $Currency; status = 'captured' }
$payload = [ordered]@{ payment = [ordered]@{ entity = $entity } }
if ($Event -eq 'order.paid') {
  $payload.order = [ordered]@{ entity = [ordered]@{ id = $OrderId; entity = 'order'; amount_paid = $AmountPaise; status = 'paid' } }
}
$json  = [ordered]@{ entity = 'event'; event = $Event; payload = $payload } | ConvertTo-Json -Depth 6 -Compress
$bytes = [Text.Encoding]::UTF8.GetBytes($json)

$hmac      = New-Object Security.Cryptography.HMACSHA256 (,[Text.Encoding]::UTF8.GetBytes($WebhookSecret))
$signature = ([BitConverter]::ToString($hmac.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()
if ($BadSignature) { $signature = '0' * 64 }

Write-Host "POST $Url  event=$Event order=$OrderId payment=$PaymentId amount=$AmountPaise $Currency"
try {
  $response = Invoke-WebRequest -Uri $Url -Method Post -Body $bytes -ContentType 'application/json' `
    -Headers @{ 'X-Razorpay-Signature' = $signature } -UseBasicParsing
  Write-Host ("HTTP {0}: {1}" -f [int]$response.StatusCode, $response.Content)
}
catch {
  $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 'no response' }
  Write-Host "HTTP ${status}: $($_.Exception.Message)"
  exit 1
}
