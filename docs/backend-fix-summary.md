# Backend fix summary

| | Count |
|---|---|
| Bugs found | 35 |
| Fixed and merged into `dev` | 33 |
| Waiting for a decision | 0 |
| No change planned | 2 (BE-027, BE-035) |

Last full run on `fix/payment-outbox`, the last code merged: build passed, 844 tests passed, 0 failed, 0 skipped. Nothing has been live tested since the fixes.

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

## After the decisions

These changes came from PD-01 to PD-14. The reasons are in [pending-decisions-master.md](pending-decisions-master.md).

| Endpoint | Before | Now | Decision |
|---|---|---|---|
| Create or edit a spot or lot | Price 0 accepted | 422 | PD-01 |
| `DELETE /api/vehicles/{id}` | 409 warning, `confirm=true` deleted anyway | 409 while a booking is active, `confirm` has no effect. 503 if it cannot be checked | PD-02 |
| `POST /api/bookings` | Second active booking for the same vehicle accepted | 409 | PD-03 |
| `POST /api/bookings` | Booked without a lot check when ParkingLot was down | 503 | PD-10 |
| Create or edit a lot | Equal opening and closing time accepted | 422 | PD-04 |
| Create or edit a lot | Unknown address gave 409 | 400 | PD-12 |
| Create or edit a lot | `totalSpots` required | Optional, only a plan | PD-06 |
| Lot responses | `totalSpots` was the typed number | `totalSpots` and `availableSpots` count the real spots | PD-06 |
| `DELETE /api/v1/lots/{id}` | Deleted at once | 409 while bookings are active, 503 if it cannot be checked, otherwise archived | PD-05 |
| Payment lookups by a manager | Any payment | Own lots only, otherwise 404. 503 if it cannot be checked | PD-07 |
| Delete a user | Own account and other admins allowed | 409 | PD-08 |
| Booking responses | No end of the paid time | New optional field `paidUntil` | PD-09 |
| Check in or cancel after the paid time | Accepted | 409, and the booking ends as NoShow | PD-09 |
| "Not the owner" in ParkingLot, Spot, Vehicle, Booking | 401 | 403 | PD-14 |

## Before you start the services again

1. Run `scripts/Set-DevSecrets.ps1` once. Payment now needs the internal service key. Existing values are kept. Without it only managers who open a payment get a 503.
2. Start Spot. It counts the spots and sends the numbers to ParkingLot. Until then every lot shows 0 spots.
3. Give existing spots with price 0 a price.

Migrations run by themselves when a service starts:

| Service | Migration | Effect |
|---|---|---|
| Booking | `AddPaidUntil` | New empty column |
| ParkingLot | `CountRealSpots` | The typed number moves to `planned_spots`, the counts start at 0 |
| ParkingLot | `AddLotArchivedAt` | New empty column |
| Payment | `AddMessageOutbox` | Three new tables |

## Limits to know

- An archived lot disappears for its manager too, with its bookings and payments. There is no screen to bring it back.
- The outbox protects payment messages only. The other services still publish directly. For Booking this means a refund message can still be lost if the service stops at the wrong moment (PD-11).
- `scripts/Test-Migrations.ps1` reports FAIL for ParkingLot and Booking, for two older reasons: EF never runs `RemoveImageUrls` in ParkingLot (BE-035), and `parkease_bookings_dev` has a migration `AddPaymentTimeoutTokenId` that is not in this repository. The new migrations were applied without errors to empty databases and to copies of the development databases.
- The API pages in the frontend repository (`docs/api`) do not contain these changes yet. They have edits of yours that are not committed, so they were left alone. The table above is the list to copy from.
- Four commit messages name a wrong bug ID. Correct are: caf7f4c is BE-004, d461338 is BE-019, 0acc601 is BE-026, and fb769ee is BE-030. The history was not rewritten.
