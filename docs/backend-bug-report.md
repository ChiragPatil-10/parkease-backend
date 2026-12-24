# Backend bug report

Sources: the live test of 23 December 2026 (`docs/live-test-report.md` in the frontend repository) and a code audit of all services on 24 December 2026.

| Severity | Count |
|---|---|
| Critical | 2 |
| High | 8 |
| Medium | 14 |
| Low | 11 |
| **Total** | **35** |

"Automated verification" means unit or integration tests. No fix here has been live tested. See `deferred-live-testing.md`.

## Overview

| ID | Severity | Service | Problem | Status |
|---|---|---|---|---|
| BE-001 | Critical | Booking, Spot | A refused check-in still takes the spot and can block another driver who has paid. | Fixed |
| BE-002 | Critical | ParkingLot | Lots cannot be created on a fresh database. | Fixed |
| BE-003 | High | Spot | Any manager can add spots to another manager's lot. | Fixed |
| BE-004 | High | ParkingLot, Booking | A lot with paid bookings can be deleted, and its spots stay bookable. | Fixed |
| BE-005 | High | Booking | A closed or unapproved lot can be booked through the API. | Fixed |
| BE-006 | High | Gateway | The per-user rate limit is really per IP. | Fixed |
| BE-007 | High | Auth | A deactivated account can keep getting new tokens. | Fixed |
| BE-008 | High | Booking | An idempotency key can return another driver's booking. | Fixed |
| BE-009 | Medium | Booking | Parallel requests with the same idempotency key return 500. | Fixed |
| BE-010 | Medium | ParkingLot | The available-spot counter drifts when a manager saves the lot while bookings change. | Fixed |
| BE-011 | Medium | Booking, Payment | A free spot (price 0) can be booked but is always cancelled. | Fixed |
| BE-012 | Medium | Booking, Spot | Checking in twice returns 500. | Fixed |
| BE-013 | Medium | Spot, Vehicle, Auth | Duplicates return 500 instead of 409. | Fixed |
| BE-014 | Medium | Vehicle, Booking | Deleting a vehicle promises to cancel its booking, but does not. | Fixed |
| BE-015 | Medium | Auth | Login reveals the account state without a correct password. | Fixed |
| BE-016 | Medium | Booking | The same vehicle can be booked on two spots at the same time. | Fixed |
| BE-017 | Medium | Auth | Google sign-in with a bad code returns 500. | Fixed |
| BE-018 | Medium | Auth | The profile picture URL accepts `javascript:` and other schemes. | Fixed |
| BE-019 | Medium | Spot, ParkingLot | `totalSpots` is not enforced, and availability starts from the declared total, not real spots. | Fixed |
| BE-020 | Medium | Booking, Spot, Vehicle, ParkingLot, Notification | Packages with known vulnerabilities. | Fixed |
| BE-021 | Low | Vehicle | `vehicleType` rejects the documented text values. | Fixed |
| BE-022 | Low | ParkingLot | An address that cannot be found returns 409, the docs say 400. | Fixed |
| BE-023 | Low | ParkingLot | Nearby and search accept impossible values. | Fixed |
| BE-024 | Low | ParkingLot | A closing time before the opening time is accepted. | Fixed |
| BE-025 | Low | Booking | Cancel without a body returns 415 in a different format. | Fixed |
| BE-026 | Low | Payment | Any manager can read any payment. | Fixed |
| BE-027 | Low | Gateway | A queued or refused payment request uses 2 general tokens. | No change planned |
| BE-028 | Medium | Auth | An admin can delete their own account or another admin. | Fixed |
| BE-029 | High | Booking | A confirmed booking whose driver never arrives holds the spot forever. | Fixed |
| BE-030 | High | Payment, Booking | If RabbitMQ is unavailable when a payment is captured, the paid event is lost. | Fixed |
| BE-031 | Medium | Auth | Google sign-in does not check that the email is verified. | Fixed |
| BE-032 | Low | Auth | Manager approval is saved in two steps. | Fixed |
| BE-033 | Low | Spot | Editing a spot, including its price, leaves no audit row. | Fixed |
| BE-034 | Low | Repository | VS Code points to a solution that does not exist. | Fixed |
| BE-035 | Low | ParkingLot | A migration that EF never runs. | No change planned |

## Details

### BE-001: A refused check-in still takes the spot and can block another driver who has paid.

- **Service:** Booking, Spot
- **File and method:** `BookingService.CheckInAsync`, `SpotGrpcService.Occupy`, `ParkingSpot.Occupy`
- **Severity:** Critical
- **Source:** Live test B1
- **Root cause:** Spot was asked to occupy the spot before the booking status was checked, and the call carried no booking id, so Spot could not check who holds the spot.
- **Expected:** 409 and no change to the spot.
- **Actual:** The call is refused, but the spot becomes Occupied. The paying driver then cannot check in.
- **Proposed solution:** Check the booking status first, send the booking id, let Spot refuse anyone but the holder, and make a repeat by the holder safe.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/booking-checkin-spot-holder`

### BE-002: Lots cannot be created on a fresh database.

- **Service:** ParkingLot
- **File and method:** `20260424204923_InitialCreate`
- **Severity:** Critical
- **Source:** Live test B2
- **Root cause:** The first migration creates `row_version` as NOT NULL. The entity no longer maps it and no migration removes it.
- **Expected:** 201.
- **Actual:** 500 (PostgreSQL 23502) on every lot create in a new environment.
- **Proposed solution:** New migration that drops the unused column only if it exists.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. The migrations were also run on an empty PostgreSQL database. Not live tested.
- **Branch:** `fix/parkinglot-row-version-migration`

### BE-003: Any manager can add spots to another manager's lot.

- **Service:** Spot
- **File and method:** `SpotService.CreateAsync`, `BulkCreateAsync`
- **Severity:** High
- **Source:** Live test B3
- **Root cause:** `requesterId` is received but never compared with the lot's manager.
- **Expected:** 401 `You do not own this parking spot's lot.`, which is the documented ownership error for Spot.
- **Actual:** 201, and the spot is bookable.
- **Proposed solution:** Check ownership in both methods before anything is created.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (730 passed). Not live tested.
- **Branch:** `fix/spot-manager-write-rules`

### BE-004: A lot with paid bookings can be deleted, and its spots stay bookable.

- **Service:** ParkingLot, Booking
- **File and method:** `ParkingLotService.DeleteAsync`, `BookingService.CreateAsync`
- **Severity:** High
- **Source:** Live test B4
- **Root cause:** Delete checks ownership only. ParkingLot knows nothing about bookings, and Booking ignored a missing lot.
- **Expected:** No booking on a deleted lot. What happens to existing bookings needs a decision.
- **Actual:** Lot is gone, the booking stays Confirmed, and new bookings are accepted.
- **Proposed solution:** Part 1: refuse new bookings on a missing lot. Part 2: deletion policy, see PD-05.
- **Fix status:** Fixed. Decision PD-05: 1 and 2 together: refuse while bookings are active, then archive.
- **What changed:** 409 while bookings are active, 503 if that cannot be checked. A deleted lot is hidden, not erased. New column `archived_at`.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/booking-creation-lot-rules`, `fix/lot-archive`

### BE-005: A closed or unapproved lot can be booked through the API.

- **Service:** Booking
- **File and method:** `BookingService.CreateAsync`
- **Severity:** High
- **Source:** Live test B5
- **Root cause:** `IsOpen` and `IsApproved` arrive in `LotDto` but nothing reads them.
- **Expected:** 409.
- **Actual:** 201.
- **Proposed solution:** Check the lot before reserving the idempotency key.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (734 passed). Not live tested.
- **Branch:** `fix/booking-creation-lot-rules`

### BE-006: The per-user rate limit is really per IP.

- **Service:** Gateway
- **File and method:** `ServiceCollectionExtensions.GetUserOrIp`
- **Severity:** High
- **Source:** Live test B6
- **Root cause:** It uses `Identity.Name`, but the JWT has no name claim.
- **Expected:** One bucket per signed-in user.
- **Actual:** One user can use up the limit of everyone behind the same IP.
- **Proposed solution:** Use the user id claim, with separate prefixes for users and IPs.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (750 passed). Not live tested.
- **Branch:** `fix/gateway-user-rate-limit`

### BE-007: A deactivated account can keep getting new tokens.

- **Service:** Auth
- **File and method:** `AuthService.DeactivateAsync`, `RefreshTokenAsync`
- **Severity:** High
- **Source:** Live test B7
- **Root cause:** Deactivate does not revoke refresh tokens, and refresh does not check `IsActive`. A comment in AdminService wrongly says it does.
- **Expected:** 401.
- **Actual:** 200 with new tokens.
- **Proposed solution:** Do both.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Branch:** `fix/auth-session-and-login`

### BE-008: An idempotency key can return another driver's booking.

- **Service:** Booking
- **File and method:** `BookingService.CreateAsync`, `BookingRepository.GetByIdempotencyKeyAsync`
- **Severity:** High
- **Source:** Live test B8
- **Root cause:** The key is looked up without the driver id, in the database and in Redis.
- **Expected:** A key only ever replays the caller's own booking.
- **Actual:** Driver 2 receives driver 1's booking.
- **Proposed solution:** Look up by driver and key, and scope the Redis key. A key already used by someone else gives 409 with no details.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (737 passed). Not live tested.
- **Branch:** `fix/booking-idempotency`

### BE-009: Parallel requests with the same idempotency key return 500.

- **Service:** Booking
- **File and method:** `BookingService.CreateAsync`
- **Severity:** Medium
- **Source:** Live test B9
- **Root cause:** Check, then insert. The loser hits the unique index and the error is not handled. A failed insert also left the key blocked for 24 hours.
- **Expected:** The same booking, or a clear 409 while the first request is running.
- **Actual:** Mix of 201 and 500.
- **Proposed solution:** Turn the unique violation into a replay, and free the Redis key when the insert fails.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (737 passed). Not live tested.
- **Branch:** `fix/booking-idempotency`

### BE-010: The available-spot counter drifts when a manager saves the lot while bookings change.

- **Service:** ParkingLot
- **File and method:** `ParkingLotRepository.UpdateAsync`, `ParkingLotService`
- **Severity:** Medium
- **Source:** Live test B10
- **Root cause:** Read, change, save the whole row, with no concurrency token, so one write overwrites the other.
- **Expected:** Counter always matches.
- **Actual:** Counter moved in 2 of 8 live-test rounds.
- **Proposed solution:** Add the xmin concurrency token already used by Spot, Vehicle and Booking, and retry on conflict.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (727 passed). Includes a parallel update test on a real PostgreSQL database. Not live tested.
- **Branch:** `fix/parkinglot-availability-counter`

### BE-011: A free spot (price 0) can be booked but is always cancelled.

- **Service:** Booking, Payment
- **File and method:** `BookingCreationValidator`, `RazorpayOrderClient.CreateOrderAsync`
- **Severity:** Medium
- **Source:** Live test B11
- **Root cause:** Booking accepts amount 0 and Razorpay refuses it.
- **Expected:** Depends on the rule you want.
- **Actual:** Cancelled as PaymentFailed.
- **Proposed solution:** See PD-01.
- **Fix status:** Fixed. Decision PD-01: 1. Do not allow price 0.
- **What changed:** Price must be above 0 for spots and lots, in the API and in the forms. Existing spots with price 0 need a price.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/price-required`, `fix/lot-form-rules`

### BE-012: Checking in twice returns 500.

- **Service:** Booking, Spot
- **File and method:** `SpotGrpcService.Occupy`, `SpotServiceClient.OccupyAsync`
- **Severity:** Medium
- **Source:** Live test B12
- **Root cause:** Spot's conflict crossed gRPC as an unknown error.
- **Expected:** 409.
- **Actual:** 500.
- **Proposed solution:** Map the conflict on both sides of the call.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/booking-checkin-spot-holder`

### BE-013: Duplicates return 500 instead of 409.

- **Service:** Spot, Vehicle, Auth
- **File and method:** `SpotRepository.AddAsync/AddRangeAsync`, `VehicleRepository.AddAsync`, `UserRepository.AddAsync`
- **Severity:** Medium
- **Source:** Live test B13
- **Root cause:** A unique index violation is not translated. Spot never checks first. Vehicle plates and emails are checked first, but two requests at the same time still reach the index.
- **Expected:** 409 with a clear message.
- **Actual:** 500.
- **Proposed solution:** Translate the unique violation in each repository.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (746 passed). Not live tested.
- **Branch:** `fix/unique-conflict-responses`

### BE-014: Deleting a vehicle promises to cancel its booking, but does not.

- **Service:** Vehicle, Booking
- **File and method:** `VehicleService.DeleteAsync`
- **Severity:** Medium
- **Source:** Live test B14
- **Root cause:** The delete event is consumed only by Notification.
- **Expected:** Depends on the rule you want.
- **Actual:** Booking stays Pending or Confirmed.
- **Proposed solution:** See PD-02.
- **Fix status:** Fixed. Decision PD-02: 1. Refuse deletion while a booking is active.
- **What changed:** 409 with the reason, whatever `confirm` says. 503 if the bookings cannot be checked. The page has no "Delete anyway" any more.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/vehicle-booking-rules`, `fix/vehicle-delete-refusal`

### BE-015: Login reveals the account state without a correct password.

- **Service:** Auth
- **File and method:** `AuthService.LoginAsync`
- **Severity:** Medium
- **Source:** Live test B15
- **Root cause:** Account state is checked before the password.
- **Expected:** The same 401 as any wrong password.
- **Actual:** "Pending admin approval" for a wrong password.
- **Proposed solution:** Check the password first. The state messages stay for a correct password.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Branch:** `fix/auth-session-and-login`

### BE-016: The same vehicle can be booked on two spots at the same time.

- **Service:** Booking
- **File and method:** `BookingService.CreateAsync`
- **Severity:** Medium
- **Source:** Live test B16
- **Root cause:** There is no such rule in the code.
- **Expected:** Depends on the rule you want.
- **Actual:** 201.
- **Proposed solution:** See PD-03.
- **Fix status:** Fixed. Decision PD-03: 1. One active booking per vehicle.
- **What changed:** 409 "This vehicle already has an active booking." Two requests at the same moment are covered too.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/vehicle-booking-rules`

### BE-017: Google sign-in with a bad code returns 500.

- **Service:** Auth
- **File and method:** `GoogleOAuthService.GetUserInfoAsync`
- **Severity:** Medium
- **Source:** Live test B17
- **Root cause:** Google's 4xx answer is thrown as an unhandled HTTP error.
- **Expected:** 401.
- **Actual:** 500.
- **Proposed solution:** Treat a 4xx from Google as a refused sign-in. Outages stay server errors.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Branch:** `fix/auth-session-and-login`

### BE-018: The profile picture URL accepts `javascript:` and other schemes.

- **Service:** Auth
- **File and method:** `UpdateProfileRequestValidator`
- **Severity:** Medium
- **Source:** Live test B18
- **Root cause:** Any absolute URI passes.
- **Expected:** 422, http and https only.
- **Actual:** 200.
- **Proposed solution:** Check the scheme.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Branch:** `fix/request-validation-gaps`

### BE-019: `totalSpots` is not enforced, and availability starts from the declared total, not real spots.

- **Service:** Spot, ParkingLot
- **File and method:** `SpotService.CreateAsync`, `ParkingLotEntity.Create`
- **Severity:** Medium
- **Source:** Live test B19
- **Root cause:** The two services never compare numbers.
- **Expected:** Depends on the rule you want.
- **Actual:** 18 spots in a lot of 10. Availability shown for spots that do not exist.
- **Proposed solution:** See PD-06.
- **Fix status:** Fixed. Decision PD-06: 2. Calculate total and availability from real spots.
- **What changed:** `totalSpots` and `availableSpots` are counted by Spot. The typed number is optional and only a plan. New column `planned_spots`. Lots show 0 until Spot has started once.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/real-spot-counts`, `fix/lot-form-rules`

### BE-020: Packages with known vulnerabilities.

- **Service:** Booking, Spot, Vehicle, ParkingLot, Notification
- **File and method:** project files
- **Severity:** Medium
- **Source:** Live test B20
- **Root cause:** AutoMapper 16.1.1 (2 high advisories) and MailKit 4.7.1.1 (1 moderate).
- **Expected:** No known vulnerable packages.
- **Actual:** NuGet audit warnings.
- **Proposed solution:** AutoMapper 16.3.0 and MailKit 4.16.0, the first fixed versions in the same major line.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Branch:** `chore/security-package-updates`

### BE-021: `vehicleType` rejects the documented text values.

- **Service:** Vehicle
- **File and method:** `Program.cs` JSON setup
- **Severity:** Low
- **Source:** Live test D1
- **Root cause:** No string enum converter. Spot has one.
- **Expected:** Text accepted, numbers still accepted.
- **Actual:** 422 that shows an internal type name.
- **Proposed solution:** Add the same converter as Spot.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Branch:** `fix/request-validation-gaps`

### BE-022: An address that cannot be found returns 409, the docs say 400.

- **Service:** ParkingLot
- **File and method:** `ParkingLotService.CreateAsync`
- **Severity:** Low
- **Source:** Live test D2
- **Root cause:** The code throws a conflict exception for bad input.
- **Expected:** Code and docs agree.
- **Actual:** 409.
- **Proposed solution:** See PD-12. This is a visible contract change.
- **Fix status:** Fixed. Decision PD-12: 1. Change the code to 400.
- **What changed:** 400 with a hint to add street, city and country.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/lot-input-rules`

### BE-023: Nearby and search accept impossible values.

- **Service:** ParkingLot
- **File and method:** `ParkingLotController.Nearby`, `Search`
- **Severity:** Low
- **Source:** Live test D3
- **Root cause:** Validators exist, but these actions build the request by hand, so the validators never run. Page 0 also gives a negative offset.
- **Expected:** 422.
- **Actual:** 200 with an empty list, or 500.
- **Proposed solution:** Run the existing validators, and require latitude and longitude.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Branch:** `fix/request-validation-gaps`

### BE-024: A closing time before the opening time is accepted.

- **Service:** ParkingLot
- **File and method:** `CreateLotRequestValidator`, `UpdateLotRequestValidator`
- **Severity:** Low
- **Source:** Live test D4
- **Root cause:** No rule. It may be meant for overnight lots.
- **Expected:** Depends on the rule you want.
- **Actual:** 201.
- **Proposed solution:** See PD-04.
- **Fix status:** Fixed. Decision PD-04: 1. Allow overnight, refuse equal times.
- **What changed:** 18:00 to 02:00 is accepted, equal times are refused. A lot that never closes uses 00:00 to 23:59.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/lot-input-rules`, `fix/lot-form-rules`

### BE-025: Cancel without a body returns 415 in a different format.

- **Service:** Booking
- **File and method:** `BookingController.Cancel`
- **Severity:** Low
- **Source:** Live test D5
- **Root cause:** The body is required by default.
- **Expected:** Cancel works, the reason is optional.
- **Actual:** 415.
- **Proposed solution:** Allow an empty body, as lot rejection already does.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Branch:** `fix/request-validation-gaps`

### BE-026: Any manager can read any payment.

- **Service:** Payment
- **File and method:** `PaymentController.GetById`, `GetByBooking`
- **Severity:** Low
- **Source:** Live test D7
- **Root cause:** Managers are treated as privileged. This is documented behaviour.
- **Expected:** Depends on the rule you want.
- **Actual:** 200 for another manager's booking.
- **Proposed solution:** See PD-07.
- **Fix status:** Fixed. Decision PD-07: 1. Limit managers to their own lots.
- **What changed:** 404 for a payment of another manager. 503 if the lot cannot be checked. Payment needs `InternalApi:ServiceKey`.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/manager-payment-access`

### BE-027: A queued or refused payment request uses 2 general tokens.

- **Service:** Gateway
- **File and method:** ASP.NET Core rate limiter
- **Severity:** Low
- **Source:** Live test D10
- **Root cause:** From how the ASP.NET Core rate limiter works: it tries without waiting, then again with waiting, and the token bucket does not give the first token back. Not proven with a test.
- **Expected:** 1 token.
- **Actual:** 2 tokens.
- **Proposed solution:** No change. Small effect, and it only happens when payments are already saturated.
- **Fix status:** No change planned
- **Automated verification:** Not applicable yet
- **Branch:** None

### BE-028: An admin can delete their own account or another admin.

- **Service:** Auth
- **File and method:** `AdminService.DeleteUserAsync`
- **Severity:** Medium
- **Source:** Code audit
- **Root cause:** Suspend refuses both cases, delete has no check.
- **Expected:** Probably the same rule as suspend.
- **Actual:** User is deleted.
- **Proposed solution:** See PD-08.
- **Fix status:** Fixed. Decision PD-08: 1. Same rule as suspend.
- **What changed:** 409 when an admin deletes their own account or another admin.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/admin-delete-protection`

### BE-029: A confirmed booking whose driver never arrives holds the spot forever.

- **Service:** Booking
- **File and method:** `BookingEntity.MarkNoShow`
- **Severity:** High
- **Source:** Code audit
- **Root cause:** The no-show method, event and email exist, but nothing calls them.
- **Expected:** Spot is freed after a grace period.
- **Actual:** Spot stays Reserved until the driver cancels.
- **Proposed solution:** See PD-09.
- **Fix status:** Fixed. Decision PD-09: 2. No-show at the end of the paid hours, no refund.
- **What changed:** A check every minute ends the booking and frees the spot. New column `paid_until`, new field `paidUntil`. Both pages tell the driver the rule before it matters. Older bookings use 4 hours after the start.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `feat/no-show`, `fix/no-show-text`

### BE-030: If RabbitMQ is unavailable when a payment is captured, the paid event is lost.

- **Service:** Payment, Booking
- **File and method:** `PaymentSettlementService.ConfirmAsync`, `RabbitMqEventPublisher`
- **Severity:** High
- **Source:** Code audit
- **Root cause:** The publisher logs the error and carries on, so the webhook answers 200 and Razorpay does not retry. The code comments mention the missing outbox.
- **Expected:** A captured payment always reaches the booking.
- **Actual:** A paid booking can time out and be cancelled, then refunded.
- **Proposed solution:** See PD-11. Found by reading the code, not reproduced.
- **Fix status:** Fixed. Decision PD-11: 1. MassTransit outbox, in Payment.
- **What changed:** The payment and its message are saved together, and sending is repeated until it works. Three new tables in the Payment database. The other services still publish without an outbox, see the note in the record.
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Branch:** `fix/payment-outbox`

### BE-031: Google sign-in does not check that the email is verified.

- **Service:** Auth
- **File and method:** `GoogleOAuthService.GetUserInfoAsync`
- **Severity:** Medium
- **Source:** Code audit
- **Root cause:** `verified_email` is ignored, and an existing account is matched by email.
- **Expected:** 401 unless Google says the email is verified.
- **Actual:** An unverified Google email could open an existing account.
- **Proposed solution:** Read the flag and refuse. Found by reading the code.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Branch:** `fix/auth-session-and-login`

### BE-032: Manager approval is saved in two steps.

- **Service:** Auth
- **File and method:** `AdminService.ApproveManagerAsync`
- **Severity:** Low
- **Source:** Code audit
- **Root cause:** The application is saved before the user is activated. A failure in between leaves an approved application with an inactive user, and it cannot be approved again.
- **Expected:** Both changes or neither.
- **Actual:** Stuck account after a database error.
- **Proposed solution:** Change both before the first save. Both repositories share one DbContext, so one save commits both.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Branch:** `fix/auth-session-and-login`

### BE-033: Editing a spot, including its price, leaves no audit row.

- **Service:** Spot
- **File and method:** `SpotService.UpdateAsync`
- **Severity:** Low
- **Source:** Code audit
- **Root cause:** Only the price endpoint and delete write one.
- **Expected:** Audit row with before and after.
- **Actual:** No trace of the change.
- **Proposed solution:** Write an `UPDATE_SPOT` audit row.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (730 passed). Not live tested.
- **Branch:** `fix/spot-manager-write-rules`

### BE-034: VS Code points to a solution that does not exist.

- **Service:** Repository
- **File and method:** `.vscode/settings.json`
- **Severity:** Low
- **Source:** Code audit
- **Root cause:** Old file name `ParkEase.Auth.sln`.
- **Expected:** `ParkEase.sln`.
- **Actual:** The editor cannot load the solution.
- **Proposed solution:** Correct the name.
- **Fix status:** Fixed
- **Automated verification:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Branch:** `chore/security-package-updates`

### BE-035: A migration that EF never runs.

- **Service:** ParkingLot
- **File and method:** `20260425000000_RemoveImageUrls`
- **Severity:** Low
- **Source:** Live test B2 (related)
- **Root cause:** It has no Designer file, so EF does not see it. The column it drops is never created, so nothing is wrong at runtime.
- **Expected:** No dead migration.
- **Actual:** Dead file.
- **Proposed solution:** No change. Existing migrations must not be deleted. Do not add a Designer file: the migration would then run and fail.
- **Fix status:** No change planned
- **Automated verification:** Not applicable yet
- **Branch:** None

## Checked and not counted as bugs

- Detailed 500 messages appear only in Development mode, by design (live test D6).
- The Node version (D8) and pending development migrations (D9) are setup items, not code.
- A suspended user's access token works until it expires. This is documented and deferred in the code.
- Ownership errors are 401 on Spot, Vehicle and ParkingLot. This is the documented contract, so it was kept.
- Manager registration saves the user and the application separately. A failure in between would leave a user without an application. Not observed, noted for later.
