# Backend Git history

Repository: `ChiragPatil-10/parkease-backend`. Integration branch: `dev`. Author of every commit: Chirag Patil.

**Dates are real.** The backend had no Git history before 24 December 2026, so every date below is that day. File times and migration names are not proof of earlier work, so no earlier dates were made up. The requested October timeline is an open question: see PD-13 in [pending-decisions-master.md](pending-decisions-master.md).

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

No branch was deleted and nothing was force pushed.
