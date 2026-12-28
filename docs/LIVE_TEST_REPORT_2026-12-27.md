# Live test report, 27 and 28 December 2026

Backend `dev` (f0b6c44) and frontend `develop` (82a3bde), all eight services and the website running together.
**11 bugs and 7 smaller observations** were found. Nothing was fixed during the test. F1, F2, F3 and F9 were fixed afterwards on the branch `fix/live-test-high-bugs`; the other seven are open.

## How it was tested

- New databases `parkease_lt2_*`, separate Redis and RabbitMQ containers, a local mail catcher. The real databases were backed up first (`E:\DotNet VS code\parkease-backup-2026-12-27`) and never written to.
- Payments: a local stand-in for failures and outages, and the real Razorpay **test mode** for the payment window, payments and refunds.
- Roles: guest, driver, manager, second manager, admin, second driver.
- About 1,000 automatic checks through the API and the website. 957 of 995 passed as first written. Most of the 38 misses were wrong expectations or timing in the test scripts and were cleared up by a corrected check; the real ones are below.

## Bugs

| No. | Severity | Problem |
|---|---|---|
| F1 | High | A refund that Razorpay carried out can be recorded as failed |
| F2 | High | The Gateway cannot read any sign-in token, so the limit per user is really a limit per IP address |
| F3 | High | The last admin can deactivate their own account |
| F4 | Medium | A short Razorpay outage turns a refund into manual work |
| F5 | Medium | With Redis stopped, nobody can book, and the answer is 500 |
| F6 | Low | A manager can open another manager's lot in the edit form |
| F7 | Low | The manager's bookings page jumps while loading on a phone |
| F8 | Low | Two pages have no main heading |
| F9 | High | The container setup does not work: the Gateway answers 502 for every API call |
| F10 | Medium | The two RabbitMQ queue alerts can never fire |
| F11 | Medium | The first failed refund after a restart raises no alert |

### F1: refund done, but recorded as failed
- **Where:** cancel a paid booking; `PaymentSettlementService.RefundAsync`, `ServiceResilience.cs` (8 seconds per attempt).
- **Seen:** 1 of 4 real test-mode refunds. Payment `pay_UH9V0m7x8MtUql`: Razorpay shows one full refund of 120 rupees, ParkEase shows `RefundFailed`, and the driver reads "Support will refund you manually".
- **Cause:** our request stops after 8 seconds. A timeout is treated as a refusal, although Razorpay may have finished.
- **Risk:** the driver is refunded a second time by hand. No refund email is sent.
- **Fixed on 28 December 2026** (branch `fix/live-test-high-bugs`): when a refund request fails, ParkEase asks Razorpay for the refunds of that payment before deciding. It never sends the refund twice. Checked with a stand-in for Razorpay that answers after 12 seconds, not with real test-mode refunds.

### F2: limit per user does not work
- **Where:** `ParkEase.Gateway.API.csproj`.
- **Seen:** user A sent 130 requests. After that user B and guests got 429 too. Gateway log: 1,975 tokens failed, 0 succeeded.
- **Cause:** `Microsoft.IdentityModel.JsonWebTokens` 7.7.3 runs with `Microsoft.IdentityModel.Tokens` 8.14.0, which gives a `MissingMethodException`. The other services checked have matching versions. Sign-in itself works, because each service checks the token again.
- **Risk:** everyone behind one office or mobile network shares 100 requests.
- **Fixed on 28 December 2026** (branch `fix/live-test-high-bugs`): one version of these packages, with a test for it. Checked in containers: user A was limited, user B on the same address was not.

### F3: last admin can lock everyone out
- **Steps:** `DELETE /api/v1/auth/deactivate` as the only admin.
- **Expected:** 409, as for suspending or deleting your own account. **Actual:** 200.
- **Afterwards:** sign-in says "Account is suspended". A restart does not create a new admin. Only a change in the database helps. The website has no button for it.
- **Fixed on 28 December 2026** (branch `fix/live-test-high-bugs`): no admin can deactivate their own account, the answer is 409. Drivers and managers still can.

### F4: refund not repeated after a short outage
- **Seen:** Razorpay answered 503 for 4 seconds. The refund became `RefundFailed` at once and was never repeated. Payment orders are repeated in the same case.
- **Note:** `MONITORING.md` says refunds are not repeated automatically, so this may be intended. Still open: the fix for F1 only looks for the refund, it does not repeat it.

### F5: Redis stopped
- `POST /api/bookings` answers 500 after 5 seconds. Everything else keeps working. `/health/ready` still says healthy.
- **Expected:** work without the cache, or 503 with a clear message. The long technical text in the answer only appears in Development.

### F6: edit form of another manager's lot (LT-53)
- An approved lot is public, so the form opens and is filled in. Saving is refused with 403, so no data is at risk. Expected: back to My Lots with a message.

### F7: page jump
- `/manager/lot-bookings` at 360 px: layout shift 0.163. Below 0.1 is good. All other pages are below 0.05.

### F8: missing `h1`
- `/manager/spots` and `/admin/approvals`. This matters for screen readers.

### F9: containers, every API call gives 502
- **Where:** `Dockerfile` (the `start` script) with `docker-compose.production.yml`.
- **Seen:** Docker passes 7 service addresses to the Gateway, the running Gateway has 0 of them. It keeps using `localhost:5141` and so on.
- **Cause:** the start script runs in `/bin/sh` (dash), which drops variables with a hyphen in the name, such as `ReverseProxy__Clusters__auth-cluster__...`.
- **Fixed on 28 December 2026** (branch `fix/live-test-high-bugs`): `start` is now the program itself, not a shell script. Checked with the Gateway, Auth and Payment images, including `--migrate`; no workaround is needed.

### F10: queue alerts can never fire
- **Where:** `MessagesInErrorQueue` and `QueueGrowing` in `deploy/monitoring/alerts.yml`.
- **Seen:** a message stayed in an error queue for more than 10 minutes without an alert. The rules look for the label `queue`, but `/metrics` of RabbitMQ only gives totals.
- **Suggested fix:** read `/metrics/per-object` (it has the label, checked) and say so in `MONITORING.md`.

### F11: the first event after a restart raises no alert
- **Where:** rules of the form `increase(...[15m]) > 0`: `RefundFailed` and `RefreshTokenReused`.
- **Seen with `RefreshTokenReused`:** the counter was 1, the calculated increase was 0. A counter only exists after its first event, so Prometheus sees no change. `RefundFailed` is written the same way; it was not triggered separately.
- **Suggested fix:** create these counters with the value 0 when the service starts.

## Observations

1. **Setup:** `InternalApi:ServiceKey` is missing from the Payment secrets on this computer, so a manager gets 503 when opening a payment. The settings table in `README.md` does not list it for Payment either. `scripts/Set-DevSecrets.ps1` sets it.
2. **Missing on the website:** a manager cannot edit a spot, change its price or delete it, and cannot delete a lot. The API can do all of this.
3. **Lot approval is never used:** lots of approved managers are approved automatically, so the admin's Lot Approvals tab stays empty.
4. **Small things:** no "No-show" filter in the manager's bookings; spots are sorted B-1, B-10, B-2; an email address is written to the Auth log when someone registers twice.
5. **Locked account:** the notice says "Try again in 898 seconds" instead of about 15 minutes, and is gone after about 6 seconds.
6. **Logs:** a wrong password and a payment that does not exist yet are logged as errors ("Unhandled exception"), which hides real errors.
7. **Logs:** the email address of the first admin is logged when the account is created.

## What works

- Every endpoint with every role: 401 without sign-in, 403 for the wrong role, 404 for other people's bookings and payments. Internal routes are not reachable through the Gateway.
- Sign-up, sign-in, password reset by email, sessions, two tabs, account lock, suspension.
- Lots, spots, vehicles, search, nearby, and the rules for prices, hours and addresses.
- Booking, payment by the page and by webhook, forged and wrong payments refused, check-in, check-out, cancel, no-show, payment timeout, five equal requests at once.
- With the stand-in: five cancellations, five refunds, never two for one payment.
- RabbitMQ stopped: a paid booking confirms itself afterwards, and each email arrives once. Spot, ParkingLot and Auth stopped: clear messages within about 4 seconds.
- All pages for all roles on a computer and at 360 px: no errors and no sideways scrolling.
- Copies of all seven real databases were upgraded without losing a row. The backup and restore scripts work.
- No passwords or tokens in the logs.
- In containers behind nginx with HTTPS (with the workaround for F9): migrations, sign-in for 16 minutes, limits per visitor, a real test-mode payment under the strict content policy, one trace across all 8 services, the alert for a stopped service, and going back to the previous Auth version and forward again without losing data.
- Payment stopped for 10 minutes: booking still works, and the payment order was created 7 seconds after the restart.

## Not tested

Google sign-in with a real account, a real phone, opening the backend in VS Code, a real server with a real domain and certificate, and Lighthouse. See the tests marked "Partly" in [deferred-live-testing.md](deferred-live-testing.md).
