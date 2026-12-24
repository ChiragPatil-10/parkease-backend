# Backend fix summary

| | Count |
|---|---|
| Bugs found | 35 |
| Fixed and merged into `dev` | 22 |
| Partly fixed (BE-004, the rest is PD-05) | 1 |
| Waiting for a decision | 10 |
| No change planned | 2 (BE-027, BE-035) |

Last full run on `chore/security-package-updates`, the last code merged: build passed, 784 tests passed, 0 failed, 0 skipped. Nothing has been live tested since the fixes.

## What clients will notice

| Endpoint | Before | Now | Bug |
|---|---|---|---|
| `POST /api/bookings` | Accepted closed, unapproved or deleted lots | 409, or 404 when the lot is gone | BE-004, BE-005 |
| `POST /api/bookings` | A key used by another driver returned that booking | 409 | BE-008 |
| `POST /api/bookings/{id}/checkin` | Second check-in gave 500 | 409 | BE-012 |
| `POST /api/bookings/{id}/cancel` | Body required | Body and reason are optional | BE-025 |
| `POST /api/v1/spots`, `/bulk` | Any manager could add spots | 401 unless the lot is theirs | BE-003 |
| `GET /api/v1/lots/nearby`, `/search` | Impossible values gave 200 or 500 | 422 | BE-023 |
| Creating a duplicate spot, plate or email at the same moment | 500 | 409 | BE-013 |
| `vehicleType` when adding a vehicle | Number only | Number or name | BE-021 |
| Profile picture URL | Any scheme | http and https only | BE-018 |
| Login with a wrong password | Could show the account state | Always the same 401 | BE-015 |
| Token refresh for a deactivated account | New tokens | 401 | BE-007 |
| Google sign-in with a bad code or unverified email | 500, or accepted | 401 | BE-017, BE-031 |

## Before you deploy

- `Smtp:FromEmail` is now empty in the Notification settings files, because the file held a real email address. It is kept in user secrets on this computer. Other environments must set `Smtp__FromEmail`.
- ParkingLot has a new migration (BE-002). It removes the unused `row_version` column if it exists.

## Waiting for a decision

- BE-011: A free spot (price 0) can be booked but is always cancelled. (PD-01)
- BE-014: Deleting a vehicle promises to cancel its booking, but does not. (PD-02)
- BE-016: The same vehicle can be booked on two spots at the same time. (PD-03)
- BE-019: `totalSpots` is not enforced, and availability starts from the declared total, not real spots. (PD-06)
- BE-022: An address that cannot be found returns 409, the docs say 400. (PD-12)
- BE-024: A closing time before the opening time is accepted. (PD-04)
- BE-026: Any manager can read any payment. (PD-07)
- BE-028: An admin can delete their own account or another admin. (PD-08)
- BE-029: A confirmed booking whose driver never arrives holds the spot forever. (PD-09)
- BE-030: If RabbitMQ is unavailable when a payment is captured, the paid event is lost. (PD-11)
- BE-004, part 2: what happens to bookings when a lot is deleted (PD-05)

Details: [pending-decisions-master.md](pending-decisions-master.md).
