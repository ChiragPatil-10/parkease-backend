# ParkEase

Microservices parking platform: Gateway (YARP) in front of Auth, Booking, ParkingLot, Spot, Vehicle,
Payment and Notification, talking over REST, gRPC and RabbitMQ.

## Configuration and secrets

No secret is stored in the repository. `appsettings.json` / `appsettings.Development.json` contain
only non-secret settings; the secret keys are present but empty. Values come from:

| Where | How |
|---|---|
| Local development | [.NET user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) (stored in your user profile, loaded automatically when `ASPNETCORE_ENVIRONMENT=Development`) |
| Any other environment | Environment variables; `__` replaces `:` (e.g. `Jwt__Secret`) |

### One-time local setup

Prerequisites: the .NET 8 SDK, Postgres, and `docker compose up -d` for Redis and RabbitMQ.

```powershell
./scripts/Set-DevSecrets.ps1 -PostgresPassword '<your local postgres password>'
```

The script generates a random JWT signing key and internal service key (shared by all services),
builds each service's connection string, and stores everything with `dotnet user-secrets`.
Re-running it keeps existing values. Optional parameters set the integrations:
`-GoogleClientId/-GoogleClientSecret` (Auth), `-RazorpayKeyId/-RazorpayKeySecret` (Payment),
`-SmtpUsername/-SmtpPassword` (Notification), `-AdminEmail/-AdminPassword` (first admin, below).

A service refuses to start if `Jwt:Secret` is missing, and rejects internal calls if
`InternalApi:ServiceKey` is missing.

### Settings per service

| Service | Secret keys |
|---|---|
| Gateway | `Jwt:Secret` |
| Auth | `Jwt:Secret`, `InternalApi:ServiceKey`, `ConnectionStrings:DefaultConnection`, `RabbitMq:Password`, `OAuth:Google:ClientId`, `OAuth:Google:ClientSecret`, `AdminSeed:Email`, `AdminSeed:Password` |
| Booking, Spot, Vehicle | `Jwt:Secret`, `InternalApi:ServiceKey`, `ConnectionStrings:DefaultConnection`, `RabbitMq:Password` |
| ParkingLot | `Jwt:Secret`, `InternalApi:ServiceKey`, `ConnectionStrings:DefaultConnection`, `RabbitMq:Password` |
| Payment | `Jwt:Secret`, `ConnectionStrings:DefaultConnection`, `RabbitMq:Password`, `Razorpay:KeyId`, `Razorpay:KeySecret`, `Razorpay:WebhookSecret` |
| Notification | `Jwt:Secret`, `InternalApi:ServiceKey`, `ConnectionStrings:DefaultConnection`, `RabbitMq:Password`, `Smtp:Username`, `Smtp:Password`, `Smtp:FromEmail` (the verified sender address) |

`Jwt:Secret` and `InternalApi:ServiceKey` must be identical in every service that has them.
To set one value by hand:

```powershell
dotnet user-secrets set "Jwt:Secret" "<value>" --project src/Services/ParkEase.Auth/ParkEase.Auth.API
```

### First admin account

There is no built-in admin password. When no Admin user exists, Auth creates one from
`AdminSeed:Email` and `AdminSeed:Password` (environment variables `AdminSeed__Email` and
`AdminSeed__Password`).

* **Development** — if no password is configured, seeding is skipped with a warning. The email
  defaults to `admin@parkease.com` when only the password is set. To get the old local login back:

  ```powershell
  ./scripts/Set-DevSecrets.ps1 -PostgresPassword '<pw>' -AdminEmail admin@parkease.com -AdminPassword 'Admin@123'
  ```

* **Any other environment** — Auth refuses to start (when an admin must be created) unless both values
  are set, the password is at least 10 characters, and it is not the old default.

An existing admin account is never changed by these settings.

### Docker Compose

`docker-compose.yml` starts Redis and RabbitMQ for local use. RabbitMQ uses `guest`/`guest` unless you set
`RABBITMQ_USER` / `RABBITMQ_PASSWORD` in your shell or an untracked `.env` file; if you change them, pass the
same password to the script with `-RabbitMqPassword`. `rabbitmq.conf` allows `guest` from non-loopback
addresses and is for local development only. Both ports are open on this computer only. Set `REDIS_PASSWORD` if you
want a Redis password; then add `,password=<value>` to `ConnectionStrings:Redis` of each service.

### Running it for real

[docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) (images, migrations, HTTPS, going back), [docs/BACKUPS.md](docs/BACKUPS.md) and
[docs/MONITORING.md](docs/MONITORING.md). In Development a service applies its migrations at every start. Everywhere else
it refuses to start until `--migrate` was run once.

## Payments: prepay at booking

A booking becomes **Confirmed only after the driver has paid**. Razorpay captures the money immediately
(set *Payment capture = Automatic* in the Razorpay Dashboard, Settings, Payment Capture).

```
POST /api/bookings                      booking = Pending, spot reserved
   Payment creates a Razorpay order     payment = Created        GET /api/payments/booking/{id} (404 for ~1-3 s first)
driver pays in Razorpay Checkout
POST /api/payments/verify               (or the Razorpay webhook)   payment = Captured
   saga confirms the booking            booking = Confirmed        poll GET /api/bookings/{id}
```

* **Unpaid timeout.** A Pending booking older than `BookingRules:PaymentTimeoutMinutes` (default 15) is cancelled
  by a background sweeper in Booking (every `BookingRules:PaymentSweepIntervalSeconds`, default 60): the spot is
  released and the payment is voided. This also recovers a booking left Pending because Payment was down. Set the
  timeout to `0` to switch the sweeper off. The booking response has `paymentDueAt` while it is Pending.
* **Cancel.** Allowed while Pending or Confirmed; a captured payment is refunded in full through Razorpay.
  After check-in, cancel returns `409 "Cannot cancel after check-in."`; the driver checks out instead.
* **Late payment.** If a payment arrives after the booking was cancelled or timed out, it is recorded and refunded
  automatically; the booking stays Cancelled.
* **Refund failures** never crash anything: the payment is left as `RefundFailed` with the reason in
  `failureReason`, and is logged as `REFUND FAILED`. Refund those by hand in the Razorpay Dashboard.
* **Checkout** no longer captures anything (already paid). Existing payments in the legacy `Held` status keep
  their old behaviour (captured at checkout, voided on cancel).

### Payment status values

| Status | Meaning |
|---|---|
| `Created` | Razorpay order exists, waiting for the driver to pay |
| `Captured` | Paid |
| `Refunded` | Paid, then refunded (cancel, or a late payment) |
| `RefundFailed` | A refund is due but the Razorpay call failed: refund manually |
| `Voided` | Cancelled or timed out before any payment |
| `Failed` | The Razorpay order could not be created (the booking is cancelled) |
| `Held` | Legacy rows from before prepay |

### Endpoints (also in `ParkEase.Payment.API.http` and `ParkEase.Booking.API.http`)

`GET /api/payments/booking/{bookingId}` (Driver/Manager/Admin), 200:

```json
{ "success": true, "data": {
    "paymentId": "…", "bookingId": "…", "driverId": "…", "amount": 20.00, "status": "Created",
    "gatewayOrderId": "order_…", "failureReason": null, "createdAt": "…Z", "updatedAt": "…Z",
    "razorpayKeyId": "rzp_test_…", "amountInPaise": 2000, "currency": "INR",
    "razorpayPaymentId": null, "paidAt": null } }
```

`POST /api/payments/verify` (Driver). Body: `{ "bookingId", "razorpayPaymentId", "razorpayOrderId", "razorpaySignature" }`.
200 returns the payment as above with `"status": "Captured"`, `razorpayPaymentId` and `paidAt` set. Errors (all
`{ "success": false, "message": "…" }`): 400 invalid signature or order not for this booking, 403 not your booking,
404 no payment, 409 not captured / wrong amount / booking already cancelled (refunded) / another payment recorded,
422 missing field, 502 Razorpay unreachable (nothing changed, retry).

`POST /api/payments/webhook` (anonymous, signed): see below. `GET /api/bookings/{id}` now also returns
`"paymentDueAt": "…Z"` while `status` is `Pending` (otherwise `null`).

### Settings

| Where | Key | Purpose |
|---|---|---|
| Payment secrets | `Razorpay:KeyId`, `Razorpay:KeySecret` | existing; `KeyId` is also returned to the frontend |
| Payment secrets | `Razorpay:WebhookSecret` | **new**; the secret set on the Razorpay webhook. Blank = webhook answers 503 |
| Booking `appsettings` | `BookingRules:PaymentTimeoutMinutes` (15), `BookingRules:PaymentSweepIntervalSeconds` (60) | **new** |

```powershell
./scripts/Set-DevSecrets.ps1 -PostgresPassword '<pw>' -RazorpayWebhookSecret '<a long random string>'
```

### Database migration (Payment)

Payment applies its migrations **automatically at startup** (`Database.MigrateAsync()` in `Program.cs`), so
restarting Payment adds the new columns. To apply it without starting the service:

```powershell
dotnet ef database update --project src/Services/ParkEase.Payment/ParkEase.Payment.Infrastructure --startup-project src/Services/ParkEase.Payment/ParkEase.Payment.API
```

The migration `AddPaymentPrepay` only adds nullable columns (`razorpay_payment_id`, `paid_at`, `refund_id`) and an
index; existing rows are not changed. Booking needs no migration.

### Testing the webhook locally

Without a tunnel (recommended): create a booking, read `gatewayOrderId` and `amountInPaise` from
`GET /api/payments/booking/{id}`, then:

```powershell
./scripts/Send-TestWebhook.ps1 -OrderId order_Abc123 -AmountPaise 2000            # expect HTTP 200, booking Confirmed
./scripts/Send-TestWebhook.ps1 -OrderId order_Abc123 -AmountPaise 2000 -BadSignature   # expect HTTP 400
```

The script signs the body with `Razorpay:WebhookSecret` (read from Payment's user-secrets, never printed).

With real Razorpay events (later): Razorpay cannot reach `localhost`, so expose the Gateway through a tunnel.

1. Start the stack, then a tunnel to the Gateway: `ngrok http 5000` (or `cloudflared tunnel --url http://localhost:5000`).
   Note the public `https://<random>.ngrok-free.app` URL.
2. Razorpay Dashboard, Test mode, Settings, Webhooks, Add new webhook:
   URL `https://<tunnel>/api/payments/webhook`, a secret of your choice, events **payment.captured** and **order.paid**.
3. Store the same secret: `./scripts/Set-DevSecrets.ps1 -PostgresPassword '<pw>' -RazorpayWebhookSecret '<secret>'`
   and restart Payment.
4. Pay a test booking in Razorpay Checkout. The webhook confirms the booking even if the browser never calls verify.
   A free ngrok URL changes every run, so update the webhook URL in the dashboard each time.

### Checking migrations before you start a service

```powershell
./scripts/Test-Migrations.ps1                 # Payment; use -Service Booking etc. for the others
./scripts/Test-Migrations.ps1 -SkipClone      # only the empty-database check (works while the service runs)
```

It applies every migration to a throw-away empty database and to a **copy** of your dev database (the dev
database is only read; both copies are dropped afterwards). It fails if the dev database has applied a
migration that is not in this source tree (for example one applied from another copy of the project; that
gives `42P07 relation ... already exists` or "column already exists" at startup) and if the model has changes
with no migration. The cloning step needs the service stopped.

`Test/ParkEase.Payment.Tests/PaymentMigrationTests.cs` runs the same kind of check in `dotnet test`; its
PostgreSQL tests run only when `PARKEASE_TEST_POSTGRES` is set to a connection string that may create
databases (for example `Host=localhost;Username=postgres;Password=...`), otherwise they are skipped.
