# Backend Git history

Repository: `ChiragPatil-10/parkease-backend`. Integration branch: `dev`. Author of every commit: Chirag Patil.

**Dates are real.** The backend had no Git history before 24 December 2026, so every date below is that day. File times and migration names are not proof of earlier work, so no earlier dates were made up. The requested October timeline was decided against: see PD-13 in [pending-decisions-master.md](pending-decisions-master.md).

`main` holds the base commit dfa6e0e (shared protos, infrastructure, scripts, documentation). Nothing after it has been merged into `main`.

## Service branches

All were pushed and merged into `dev` in this order, with a build after each merge.

| Service | Branch | Commit | Merge | Build | Tests |
|---|---|---|---|---|---|
| Auth | `feature/auth-service` | 3f3b880 | 7eaa267 | Passed | 106 passed, 0 skipped |
| ParkingLot | `feature/parkinglot-service` | e77751f | 6d4211c | Passed | 79 passed, 0 skipped |
| Spot | `feature/spot-service` | 9f20b99 | 5e8187c | Passed | No test project |
| Vehicle | `feature/vehicle-service` | 87edcf8 | 75db7ab | Passed | 36 passed, 0 skipped |
| Booking | `feature/booking-service` | ef8fca7 | eba7731 | Passed | 131 passed, 0 skipped |
| Payment | `feature/payment-service` | 7451779 | 6851649 | Passed | 60 passed, 2 skipped |
| Notification | `feature/notification-service` | 1a8387c | 86c8050 | Passed | 175 passed, 0 skipped |
| Gateway | `feature/gateway-service` | 6c890d6 | 2be095e | Passed | No test project |
| Solution | `chore/solution-and-correctness-tests` | 9564725 | 73df742 | Passed | 709 passed, 2 skipped (all projects) |

## Bug and documentation branches

All were pushed and merged into `dev`. Each fix branch was built and tested in full before its merge.

| Branch | Bugs | Commit | Merge | Tests passed |
|---|---|---|---|---|
| `docs/backend-audit` | Bug report | 4e7b129 | 46ef583 | Documentation only |
| `fix/booking-checkin-spot-holder` | BE-001, BE-012 | e7dfeb1 | e8065a7 | All, count not recorded |
| `fix/parkinglot-row-version-migration` | BE-002 | ffd73c8 | b7c79b8 | All, count not recorded |
| `fix/parkinglot-availability-counter` | BE-010 | 9b89d79 | 8692460 | 727 |
| `fix/spot-manager-write-rules` | BE-003, BE-033 | 800ed11 | adde6e7 | 730 |
| `fix/booking-creation-lot-rules` | BE-004, BE-005 | a7f1b3a | 5e01604 | 734 |
| `fix/booking-idempotency` | BE-008, BE-009 | 3b0f24b | 185c63e | 737 |
| `fix/unique-conflict-responses` | BE-013 | 6813698 | 4e2ca2d | 746 |
| `fix/gateway-user-rate-limit` | BE-006 | 1d2c1cd | c5976b1 | 750 |
| `fix/auth-session-and-login` | BE-007, BE-015, BE-017, BE-031, BE-032 | 4e1c072 | e70f475 | 760 |
| `fix/request-validation-gaps` | BE-018, BE-021, BE-023, BE-025 | 338716c | 4490fc1 | 784 |
| `chore/security-package-updates` | BE-020, BE-034 | 847d844 | 9e0666d | 784 |
| `docs/backend-fix-results` | Fix results | This commit | See `git log dev` | Documentation only |
| `fix/price-required` | BE-011 (PD-01) | 47368d8 | b731c93 | All, count not recorded |
| `fix/lot-input-rules` | BE-022, BE-024 (PD-04, PD-12) | fda677c | b178176 | 794 |
| `fix/not-owner-forbidden` | FE-018 (PD-14) | 049d61e | 5713eaa | 794 |
| `fix/admin-delete-protection` | BE-028 (PD-08) | 0c313b3 | f1ee245 | All, count not recorded |
| `fix/vehicle-booking-rules` | BE-014, BE-016 (PD-02, PD-03) | 1adf520 | 918cbbf | 806 |
| `fix/lot-check-required` | BE-005 (PD-10) | fc02116 | 4d5007a | 806 |
| `feat/no-show` | BE-029 (PD-09) | 7648ae6 | cf2a068 | 814 |
| `fix/real-spot-counts` | BE-019 (PD-06) | d461338 | 5098a1c | 827 |
| `fix/lot-archive` | BE-004 (PD-05) | caf7f4c | aa88c74 | 833 |
| `fix/manager-payment-access` | BE-026 (PD-07) | 0acc601 | e9f904c | 840 |
| `fix/payment-outbox` | BE-030 (PD-11) | fb769ee | f675571 | 844 |
| `docs/decision-results` | Decision results | This commit | See `git log dev` | 844 |

The messages of caf7f4c, d461338, 0acc601 and fb769ee name a wrong bug ID. This table has the right ones.

No branch was deleted and nothing was force pushed.
