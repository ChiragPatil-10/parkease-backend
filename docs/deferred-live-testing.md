# Deferred live testing

75 tests for the backend and the frontend. LT-41 to LT-55 cover the decisions PD-01 to PD-16. LT-56 and later cover the technical audit. **Run on 27 and 28 December 2026:** 66 passed, 2 partly, 6 failed, 1 not run. Details: [live test report](LIVE_TEST_REPORT_2026-12-27.md).

| Test | Bug | Module | Result |
|---|---|---|---|
| LT-01 | BE-001 | Booking, Spot | Passed |
| LT-02 | BE-002 | ParkingLot | Passed |
| LT-03 | BE-003 | Spot | Passed |
| LT-04 | BE-004 | ParkingLot, Booking | Passed |
| LT-05 | BE-005 | Booking | Passed |
| LT-06 | BE-006 | Gateway | Failed |
| LT-07 | BE-007 | Auth | Passed |
| LT-08 | BE-008 | Booking | Passed |
| LT-09 | BE-009 | Booking | Passed |
| LT-10 | BE-010 | ParkingLot | Passed |
| LT-11 | BE-012 | Booking, Spot | Passed |
| LT-12 | BE-013 | Spot, Vehicle, Auth | Passed |
| LT-13 | BE-015 | Auth | Passed |
| LT-14 | BE-017 | Auth | Passed |
| LT-15 | BE-018 | Auth | Passed |
| LT-16 | BE-020 | Booking, Spot, Vehicle, ParkingLot, Notification | Passed |
| LT-17 | BE-021 | Vehicle | Passed |
| LT-18 | BE-023 | ParkingLot | Passed |
| LT-19 | BE-025 | Booking | Passed |
| LT-20 | BE-031 | Auth | Not run |
| LT-21 | BE-032 | Auth | Passed |
| LT-22 | BE-033 | Spot | Passed |
| LT-23 | BE-034 | Repository | Partly |
| LT-24 | FE-001 | Find lots (driver) | Passed |
| LT-25 | FE-002 | My Lots (manager) | Passed |
| LT-26 | FE-003 | Lot detail (driver) | Passed |
| LT-27 | FE-004 | Bulk create spots (manager) | Passed |
| LT-28 | FE-005 | Spots (manager) | Passed |
| LT-29 | FE-006 | Booking detail (driver) | Passed |
| LT-30 | FE-007 | Lot detail, Spots | Passed |
| LT-31 | FE-008 | Create and edit lot (manager) | Passed |
| LT-32 | FE-009 | All pages | Passed |
| LT-33 | FE-010 | Spots (manager) | Passed |
| LT-34 | FE-011 | Spots (manager) | Passed |
| LT-35 | FE-012 | Find lots (driver) | Passed |
| LT-36 | FE-013 | Approval queue (admin) | Passed |
| LT-37 | FE-014 | Booking review (driver) | Passed |
| LT-38 | FE-015 | 13 pages and dialogs with error boxes, Find lots | Passed |
| LT-39 | FE-016 | Register driver, Register manager | Passed |
| LT-40 | FE-017 | Find lots, Lot detail | Passed |
| LT-41 | BE-011 (PD-01) | Spot, Lot form | Passed |
| LT-42 | BE-014 (PD-02) | My Vehicles | Passed |
| LT-43 | BE-016 (PD-03) | Booking review | Passed |
| LT-44 | BE-024 (PD-04) | Create lot | Passed |
| LT-45 | BE-004 (PD-05) | ParkingLot, Booking | Passed |
| LT-46 | BE-019 (PD-06) | My Lots, Find lots | Passed |
| LT-47 | BE-026 (PD-07) | Payment | Passed |
| LT-48 | BE-028 (PD-08) | Auth | Passed |
| LT-49 | BE-029 (PD-09) | Booking detail, Booking, Spot | Passed |
| LT-50 | BE-005 (PD-10) | Booking review | Passed |
| LT-51 | BE-030 (PD-11) | Payment, Booking | Passed |
| LT-52 | BE-022 (PD-12) | Create lot | Passed |
| LT-53 | FE-018 (PD-14) | Edit lot (manager) | Failed |
| LT-54 | FE-019 (PD-15) | Booking review, Razorpay | Passed |
| LT-55 | FE-020 (PD-16) | Find lots (driver) | Partly |
| LT-56 | Audit 19 | Sign-in session | Passed |
| LT-57 | Audit 19 | Sign-in session, two tabs | Passed |
| LT-58 | Audit 19 | Changed, reset or suspended account | Passed |
| LT-59 | Audit 18 | Login protection | Passed |
| LT-60 | Audit 18 | Limits behind a proxy | Passed |
| LT-61 | Audit 5 | My bookings | Passed |
| LT-62 | Audit 5 | Bulk spots | Passed |
| LT-63 | Audit 6 | Admin lists | Passed |
| LT-64 | Audit 7 and 19 | nginx, compression and content policy | Passed |
| LT-65 | Audit 8 and 10 | Loading placeholders | Failed |
| LT-66 | Audit 11 and 12 | Phone layout and empty states | Passed |
| LT-67 | Audit 13 | Scroll position and motion | Passed |
| LT-68 | Audit 16 | Lots that are not approved | Passed |
| LT-69 | Audit 20 and 31 | Containers | Failed |
| LT-70 | Audit 21 | Outbox | Passed |
| LT-71 | Audit 21 and 24 | Email and payment retries | Passed |
| LT-72 | Audit 23 and 29 | Health and timeouts | Failed |
| LT-73 | Audit 25 | Cancel and refund | Failed |
| LT-74 | Audit 26 | Backup and restore | Passed |
| LT-75 | Audit 27, 28 and 32 | Logs, traces and alerts | Passed |

## LT-01: BE-001

- **Module:** Booking, Spot
- **Branch and commit:** `fix/booking-checkin-spot-holder`, e7dfeb1, merged as e8065a7
- **Original issue:** A refused check-in still takes the spot and can block another driver who has paid.
- **Changes made:** Check the booking status first, send the booking id, let Spot refuse anyone but the holder, and make a repeat by the holder safe.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Driver A holds a confirmed booking on a spot. Driver B has a booking on the same spot that is cancelled or already finished. Driver B calls check-in, then driver A checks in.
- **Expected result:** B gets 409, the spot does not change, A checks in.
- **Actual result:** Passed. B got 409, A checked in.

## LT-02: BE-002

- **Module:** ParkingLot
- **Branch and commit:** `fix/parkinglot-row-version-migration`, ffd73c8, merged as b7c79b8
- **Original issue:** Lots cannot be created on a fresh database.
- **Changes made:** New migration that drops the unused column only if it exists.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge. The migrations were also run on an empty PostgreSQL database. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Start ParkingLot on an empty database and create a lot.
- **Expected result:** 201.
- **Actual result:** Passed. Fresh database, lot created with 201.

## LT-03: BE-003

- **Module:** Spot
- **Branch and commit:** `fix/spot-manager-write-rules`, 800ed11, merged as adde6e7
- **Original issue:** Any manager can add spots to another manager's lot.
- **Changes made:** Check ownership in both methods before anything is created.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (730 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Manager B adds one spot, then a bulk list, to manager A's lot.
- **Expected result:** 401 both times, no spot created.
- **Actual result:** Passed. Refused both times, with 403 instead of the 401 written above.

## LT-04: BE-004

- **Module:** ParkingLot, Booking
- **Branch and commit:** `fix/booking-creation-lot-rules`, a7f1b3a, merged as 5e01604
- **Original issue:** A lot with paid bookings can be deleted, and its spots stay bookable.
- **Changes made:** Part 1: refuse new bookings on a missing lot. Part 2: deletion policy, see PD-05.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (734 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Delete a lot, then book one of its spots through the API.
- **Expected result:** 404, no booking.
- **Actual result:** Passed. Booking in the deleted lot was refused.

## LT-05: BE-005

- **Module:** Booking
- **Branch and commit:** `fix/booking-creation-lot-rules`, a7f1b3a, merged as 5e01604
- **Original issue:** A closed or unapproved lot can be booked through the API.
- **Changes made:** Check the lot before reserving the idempotency key.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (734 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Book a spot in a closed lot, then in an unapproved lot.
- **Expected result:** 409 both times.
- **Actual result:** Passed. Closed and unapproved lot both gave 409.

## LT-06: BE-006

- **Module:** Gateway
- **Branch and commit:** `fix/gateway-user-rate-limit`, 1d2c1cd, merged as c5976b1
- **Original issue:** The per-user rate limit is really per IP.
- **Changes made:** Use the user id claim, with separate prefixes for users and IPs.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (750 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Two signed-in users on the same network. User A sends requests until 429, then user B sends one.
- **Expected result:** User B is served.
- **Actual result:** Failed. User B got 429 too. See F2. Fixed on 28 December 2026 and checked in containers.

## LT-07: BE-007

- **Module:** Auth
- **Branch and commit:** `fix/auth-session-and-login`, 4e1c072, merged as e70f475
- **Original issue:** A deactivated account can keep getting new tokens.
- **Changes made:** Do both.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Log in, suspend the user as admin, then refresh the token.
- **Expected result:** 401.
- **Actual result:** Passed. 401.

## LT-08: BE-008

- **Module:** Booking
- **Branch and commit:** `fix/booking-idempotency`, 3b0f24b, merged as 185c63e
- **Original issue:** An idempotency key can return another driver's booking.
- **Changes made:** Look up by driver and key, and scope the Redis key. A key already used by someone else gives 409 with no details.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (737 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Driver 1 books with a key. Driver 2 sends the same key.
- **Expected result:** 409 with no details of driver 1's booking.
- **Actual result:** Passed. 409 without details.

## LT-09: BE-009

- **Module:** Booking
- **Branch and commit:** `fix/booking-idempotency`, 3b0f24b, merged as 185c63e
- **Original issue:** Parallel requests with the same idempotency key return 500.
- **Changes made:** Turn the unique violation into a replay, and free the Redis key when the insert fails.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (737 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Send five identical booking requests with one key at the same time.
- **Expected result:** One booking. No 500.
- **Actual result:** Passed. One booking, no 500.

## LT-10: BE-010

- **Module:** ParkingLot
- **Branch and commit:** `fix/parkinglot-availability-counter`, 9b89d79, merged as 8692460
- **Original issue:** The available-spot counter drifts when a manager saves the lot while bookings change.
- **Changes made:** Add the xmin concurrency token already used by Spot, Vehicle and Booking, and retry on conflict.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (727 passed). Includes a parallel update test on a real PostgreSQL database. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Save a lot repeatedly while bookings are made and cancelled on it. Compare the counter with the free spots.
- **Expected result:** They match.
- **Actual result:** Passed. Counter and free spots match after 12 saves and 2 bookings at once.

## LT-11: BE-012

- **Module:** Booking, Spot
- **Branch and commit:** `fix/booking-checkin-spot-holder`, e7dfeb1, merged as e8065a7
- **Original issue:** Checking in twice returns 500.
- **Changes made:** Map the conflict on both sides of the call.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Check in twice on the same booking.
- **Expected result:** Second call gives 409.
- **Actual result:** Passed. 409.

## LT-12: BE-013

- **Module:** Spot, Vehicle, Auth
- **Branch and commit:** `fix/unique-conflict-responses`, 6813698, merged as 4e2ca2d
- **Original issue:** Duplicates return 500 instead of 409.
- **Changes made:** Translate the unique violation in each repository.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (746 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Send the same new spot, plate or email twice at the same moment.
- **Expected result:** One 201 and one 409.
- **Actual result:** Passed. One 201 and one 409 for spot, plate and email.

## LT-13: BE-015

- **Module:** Auth
- **Branch and commit:** `fix/auth-session-and-login`, 4e1c072, merged as e70f475
- **Original issue:** Login reveals the account state without a correct password.
- **Changes made:** Check the password first. The state messages stay for a correct password.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Log in to a pending manager account with a wrong password, then with the right one.
- **Expected result:** Plain 401 first, then the pending message.
- **Actual result:** Passed. Plain 401 first, then the pending message.

## LT-14: BE-017

- **Module:** Auth
- **Branch and commit:** `fix/auth-session-and-login`, 4e1c072, merged as e70f475
- **Original issue:** Google sign-in with a bad code returns 500.
- **Changes made:** Treat a 4xx from Google as a refused sign-in. Outages stay server errors.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Send a made-up code to the Google sign-in endpoint.
- **Expected result:** 401.
- **Actual result:** Passed. 401.

## LT-15: BE-018

- **Module:** Auth
- **Branch and commit:** `fix/request-validation-gaps`, 338716c, merged as 4490fc1
- **Original issue:** The profile picture URL accepts `javascript:` and other schemes.
- **Changes made:** Check the scheme.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Save a profile picture URL that starts with `javascript:`.
- **Expected result:** 422.
- **Actual result:** Passed. 422.

## LT-16: BE-020

- **Module:** Booking, Spot, Vehicle, ParkingLot, Notification
- **Branch and commit:** `chore/security-package-updates`, 847d844, merged as 9e0666d
- **Original issue:** Packages with known vulnerabilities.
- **Changes made:** AutoMapper 16.3.0 and MailKit 4.16.0, the first fixed versions in the same major line.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Trigger one email and open pages that list lots and bookings.
- **Expected result:** Email arrives, data is unchanged.
- **Actual result:** Passed. Emails arrive, lists are correct.

## LT-17: BE-021

- **Module:** Vehicle
- **Branch and commit:** `fix/request-validation-gaps`, 338716c, merged as 4490fc1
- **Original issue:** `vehicleType` rejects the documented text values.
- **Changes made:** Add the same converter as Spot.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Add a vehicle with `"FourWheeler"`, then one with `1`.
- **Expected result:** 201 both times.
- **Actual result:** Passed. 201 with text and with a number.

## LT-18: BE-023

- **Module:** ParkingLot
- **Branch and commit:** `fix/request-validation-gaps`, 338716c, merged as 4490fc1
- **Original issue:** Nearby and search accept impossible values.
- **Changes made:** Run the existing validators, and require latitude and longitude.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Search nearby with latitude 200, then with no latitude.
- **Expected result:** 422 both times.
- **Actual result:** Passed. 422 both times.

## LT-19: BE-025

- **Module:** Booking
- **Branch and commit:** `fix/request-validation-gaps`, 338716c, merged as 4490fc1
- **Original issue:** Cancel without a body returns 415 in a different format.
- **Changes made:** Allow an empty body, as lot rejection already does.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Cancel a booking with no request body.
- **Expected result:** The booking is cancelled.
- **Actual result:** Passed. Booking cancelled.

## LT-20: BE-031

- **Module:** Auth
- **Branch and commit:** `fix/auth-session-and-login`, 4e1c072, merged as e70f475
- **Original issue:** Google sign-in does not check that the email is verified.
- **Changes made:** Read the flag and refuse. Found by reading the code.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Sign in with a Google account whose email is not verified.
- **Expected result:** 401.
- **Actual result:** Not run. Needs a Google account with an unverified email.

## LT-21: BE-032

- **Module:** Auth
- **Branch and commit:** `fix/auth-session-and-login`, 4e1c072, merged as e70f475
- **Original issue:** Manager approval is saved in two steps.
- **Changes made:** Change both before the first save. Both repositories share one DbContext, so one save commits both.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (760 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Approve a manager application, then log in as that manager.
- **Expected result:** Login works, the application shows Approved.
- **Actual result:** Passed. Login works after the approval.

## LT-22: BE-033

- **Module:** Spot
- **Branch and commit:** `fix/spot-manager-write-rules`, 800ed11, merged as adde6e7
- **Original issue:** Editing a spot, including its price, leaves no audit row.
- **Changes made:** Write an `UPDATE_SPOT` audit row.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (730 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Change a spot's price and look at the audit table.
- **Expected result:** An `UPDATE_SPOT` row with old and new values.
- **Actual result:** Passed. UPDATE_SPOT row found.

## LT-23: BE-034

- **Module:** Repository
- **Branch and commit:** `chore/security-package-updates`, 847d844, merged as 9e0666d
- **Original issue:** VS Code points to a solution that does not exist.
- **Changes made:** Correct the name.
- **Verification so far:** Passed. Build and all 7 test projects ran on the branch before the merge (784 passed). Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open the backend folder in VS Code.
- **Expected result:** `ParkEase.sln` loads.
- **Actual result:** Partly. The setting names ParkEase.sln and dotnet can list its projects. VS Code itself was not opened.

## LT-24: FE-001

- **Module:** Find lots (driver)
- **Branch and commit:** `fix/phone-layout`, 9f47523, frontend repository, merged as 27e4247
- **Original issue:** City results and the location banner are squeezed on phones.
- **Changes made:** One column on phones, two from `sm`, three from `lg`. The banner stacks below `sm`.
- **Verification so far:** Passed. All 1034 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open Find lots at 375 px without location access and search a city.
- **Expected result:** One card per row, banner text is readable.
- **Actual result:** Passed. 360 px, no location allowed: one card per row.

## LT-25: FE-002

- **Module:** My Lots (manager)
- **Branch and commit:** `fix/phone-layout`, 9f47523, frontend repository, merged as 27e4247
- **Original issue:** Lot buttons run past the card on phones.
- **Changes made:** Stop shrinking only from `sm` upwards.
- **Verification so far:** Passed. All 1034 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open My Lots at 375 px with an approved lot.
- **Expected result:** Buttons stay inside the card.
- **Actual result:** Passed. Checked at 360 px.

## LT-26: FE-003

- **Module:** Lot detail (driver)
- **Branch and commit:** `fix/phone-layout`, 9f47523, frontend repository, merged as 27e4247
- **Original issue:** The vehicle dropdown is wider than the summary card.
- **Changes made:** Add `min-w-0` to the value cell.
- **Verification so far:** Passed. All 1034 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** As a driver with two cars, open a lot at 375 px.
- **Expected result:** The dropdown stays inside the card.
- **Actual result:** Passed. 360 px: dropdown stays inside the card.

## LT-27: FE-004

- **Module:** Bulk create spots (manager)
- **Branch and commit:** `fix/bulk-create-dropdowns`, 7d0855b, frontend repository, merged as 0a195c3
- **Original issue:** The vehicle type dropdown can show a different value from the one that is sent.
- **Changes made:** Mark the chosen option with `[selected]`.
- **Verification so far:** Passed. All 1035 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open bulk create, enter a number and price, and create without touching the dropdowns.
- **Expected result:** The page shows Four Wheeler and the saved spot is Four Wheeler.
- **Actual result:** Passed. Saved type is the one the page showed.

## LT-28: FE-005

- **Module:** Spots (manager)
- **Branch and commit:** `fix/manager-spots-lot-selection`, 4086558, frontend repository, merged as 409bb65
- **Original issue:** After bulk create the page opens the first lot, not the one just edited.
- **Changes made:** Read `?lotId=` and send it from bulk create.
- **Verification so far:** Passed. All 1032 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** With two lots, bulk create spots in the second one. Repeat with Cancel.
- **Expected result:** The second lot opens.
- **Actual result:** Passed. After Create and after Cancel the edited lot opens.

## LT-29: FE-006

- **Module:** Booking detail (driver)
- **Branch and commit:** `fix/pending-booking-refresh`, 873c705, frontend repository, merged as 3553fe5
- **Original issue:** A booking that waits for payment never updates by itself.
- **Changes made:** Read the booking again every 10 seconds while it is Pending, except while the driver is paying or cancelling.
- **Verification so far:** Passed. All 1038 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Leave a Pending booking open until its payment time ends.
- **Expected result:** It changes to Cancelled without a reload.
- **Actual result:** Passed. Changed to Cancelled without a reload.

## LT-30: FE-007

- **Module:** Lot detail, Spots
- **Branch and commit:** `fix/text-contrast`, a7380fb, frontend repository, merged as 471d669
- **Original issue:** White spot numbers are hard to read on the coloured tiles.
- **Changes made:** Use the existing `ink` colour: 7.83:1, 9.88:1 and 4.56:1.
- **Verification so far:** Passed. All 1039 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Look at available, reserved and occupied tiles in both grids.
- **Expected result:** All numbers are easy to read.
- **Actual result:** Passed. Available, reserved and occupied tiles, driver and manager grid: 4.5 or more.

## LT-31: FE-008

- **Module:** Create and edit lot (manager)
- **Branch and commit:** `fix/ui-wording`, 49fa98f, frontend repository, merged as a589151
- **Original issue:** A design label is shown above the page.
- **Changes made:** Remove it.
- **Verification so far:** Passed. All 1041 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open Create lot.
- **Expected result:** No design label at the top.
- **Actual result:** Passed.

## LT-32: FE-009

- **Module:** All pages
- **Branch and commit:** `fix/ui-wording`, 49fa98f, frontend repository, merged as a589151
- **Original issue:** The browser tab says "ParkeaseFrontend".
- **Changes made:** Change the title.
- **Verification so far:** Passed. All 1041 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Look at the browser tab.
- **Expected result:** ParkEase.
- **Actual result:** Passed.

## LT-33: FE-010

- **Module:** Spots (manager)
- **Branch and commit:** `fix/manager-spots-lot-selection`, 4086558, frontend repository, merged as 409bb65
- **Original issue:** Another lot's spots can appear after switching lots.
- **Changes made:** Ignore old answers, clear the grid on a switch, and hide the empty text after an error.
- **Verification so far:** Passed. All 1032 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** On a slow connection, switch quickly between two lots.
- **Expected result:** The grid always belongs to the selected lot.
- **Actual result:** Passed. The grid always matches the chosen lot.

## LT-34: FE-011

- **Module:** Spots (manager)
- **Branch and commit:** `fix/phone-layout`, 9f47523, frontend repository, merged as 27e4247
- **Original issue:** Spot tiles are too narrow on phones.
- **Changes made:** Four columns on phones, eight from `sm`.
- **Verification so far:** Passed. All 1034 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open Spots at 375 px.
- **Expected result:** Numbers fit inside the tiles.
- **Actual result:** Passed. Checked at 360 px.

## LT-35: FE-012

- **Module:** Find lots (driver)
- **Branch and commit:** `fix/location-timeout`, e466765, frontend repository, merged as 7713ee8
- **Original issue:** The page can stay on "Checking location access" forever.
- **Changes made:** Add a 10 second limit. The existing fallback then runs.
- **Verification so far:** Passed. All 1040 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Allow location in the browser but turn it off in the system, then open Find lots.
- **Expected result:** City search appears after about 10 seconds.
- **Actual result:** Passed. City search appears after 10 seconds.

## LT-36: FE-013

- **Module:** Approval queue (admin)
- **Branch and commit:** `fix/approval-queue-last-page`, e24454f, frontend repository, merged as 7849f65
- **Original issue:** The queue looks empty after the last item on a later page is handled.
- **Changes made:** Load the last page instead, as the users and lots pages already do.
- **Verification so far:** Passed. All 1041 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** With 11 pending applications, open page 2 and approve the only one there.
- **Expected result:** Page 1 opens with the other 10.
- **Actual result:** Passed. Page 1 opens with the other 10.

## LT-37: FE-014

- **Module:** Booking review (driver)
- **Branch and commit:** `fix/show-refusal-reasons`, 8d598b5, frontend repository, merged as 63b52af
- **Original issue:** The reason for a refused booking is hidden.
- **Changes made:** Show the 409 message and a link back to the spots.
- **Verification so far:** Passed. All 1039 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open booking review, close the lot as manager, then press Pay.
- **Expected result:** "This parking lot is closed." and a link back.
- **Actual result:** Passed. The reason is shown.

## LT-38: FE-015

- **Module:** 13 pages and dialogs with error boxes, Find lots
- **Branch and commit:** `fix/text-contrast`, a7380fb, frontend repository, merged as 471d669
- **Original issue:** Some error and status text is below AA contrast.
- **Changes made:** Red 700 (5.88:1) and green 700 (4.94:1).
- **Verification so far:** Passed. All 1039 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Cause an error message on login and on My Lots.
- **Expected result:** Darker red text, easy to read.
- **Actual result:** Passed. Login and My Lots errors: 4.5 or more.

## LT-39: FE-016

- **Module:** Register driver, Register manager
- **Branch and commit:** `fix/show-refusal-reasons`, 8d598b5, frontend repository, merged as 63b52af
- **Original issue:** A refused registration only says "Validation failed."
- **Changes made:** Show the first field message.
- **Verification so far:** Passed. All 1039 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Register with a name longer than 100 characters.
- **Expected result:** The message says the name is too long.
- **Actual result:** Passed.

## LT-40: FE-017

- **Module:** Find lots, Lot detail
- **Branch and commit:** `fix/ui-wording`, 49fa98f, frontend repository, merged as a589151
- **Original issue:** Wrong plural for one item.
- **Changes made:** Choose the word by the count.
- **Verification so far:** Passed. All 1041 unit tests ran after the merge. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Search a city with one lot. Set the duration to 1 hour.
- **Expected result:** "1 LOT IN" and "1 hr".
- **Actual result:** Passed. 1 LOT IN and 1 hr.

## LT-41: PD-01, BE-011

- **Module:** Spot, Lot form
- **Branch and commit:** Backend: `fix/price-required` 47368d8. Frontend: `fix/lot-form-rules` 18957c3.
- **Changes made:** Price must be above 0 for spots and lots, in the API and in the forms. Existing spots with price 0 need a price.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Try to save a lot with a minimum price of 0, then a spot with price 0 in bulk create.
- **Expected result:** Both are refused with a clear message.
- **Actual result:** Passed. Lot form, bulk form and API.

## LT-42: PD-02, BE-014

- **Module:** My Vehicles
- **Branch and commit:** Backend: `fix/vehicle-booking-rules` 1adf520. Frontend: `fix/vehicle-delete-refusal` 4d47421.
- **Changes made:** 409 with the reason, whatever `confirm` says. 503 if the bookings cannot be checked. The page has no "Delete anyway" any more.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Delete a vehicle that has a confirmed booking. Cancel the booking, wait until it is cancelled, delete again.
- **Expected result:** First a refusal with only a Close button, then the vehicle is deleted.
- **Actual result:** Passed. Refused with only Close, deleted after the cancel.

## LT-43: PD-03, BE-016

- **Module:** Booking review
- **Branch and commit:** Backend: `fix/vehicle-booking-rules` 1adf520. Frontend: No change, the page shows the reason.
- **Changes made:** 409 "This vehicle already has an active booking." Two requests at the same moment are covered too.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Book a spot, then book another spot with the same vehicle.
- **Expected result:** The second booking is refused with the reason.
- **Actual result:** Passed. The reason is shown on the page.

## LT-44: PD-04, BE-024

- **Module:** Create lot
- **Branch and commit:** Backend: `fix/lot-input-rules` fda677c. Frontend: `fix/lot-form-rules` 18957c3.
- **Changes made:** 18:00 to 02:00 is accepted, equal times are refused. A lot that never closes uses 00:00 to 23:59.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Save a lot with 18:00 to 02:00, then with 18:00 to 18:00.
- **Expected result:** The first is saved, the second is refused on the closing time.
- **Actual result:** Passed.

## LT-45: PD-05, BE-004

- **Module:** ParkingLot, Booking
- **Branch and commit:** Backend: `fix/lot-archive` caf7f4c. Frontend: None, no page deletes lots yet.
- **Changes made:** 409 while bookings are active, 503 if that cannot be checked. A deleted lot is hidden, not erased. New column `archived_at`.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Delete a lot with a confirmed booking through the API. Finish the booking and delete again.
- **Expected result:** 409 first. Then the lot disappears from search, and the old booking still shows its name.
- **Actual result:** Passed.

## LT-46: PD-06, BE-019

- **Module:** My Lots, Find lots
- **Branch and commit:** Backend: `fix/real-spot-counts` d461338. Frontend: `fix/lot-form-rules` 18957c3.
- **Changes made:** `totalSpots` and `availableSpots` are counted by Spot. The typed number is optional and only a plan. New column `planned_spots`. Lots show 0 until Spot has started once.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Create a lot, add 3 spots, book one.
- **Expected result:** "No spots added yet", then 3 spots, and 2 available for drivers.
- **Actual result:** Passed. 3 spots, then 2 available after a booking.

## LT-47: PD-07, BE-026

- **Module:** Payment
- **Branch and commit:** Backend: `fix/manager-payment-access` 0acc601. Frontend: None, no manager page reads payments.
- **Changes made:** 404 for a payment of another manager. 503 if the lot cannot be checked. Payment needs `InternalApi:ServiceKey`.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Read a payment by id as the manager of the lot, then as another manager.
- **Expected result:** 200, then 404.
- **Actual result:** Passed. 200, then 404. Needs the service key in Payment, see the report.

## LT-48: PD-08, BE-028

- **Module:** Auth
- **Branch and commit:** Backend: `fix/admin-delete-protection` 0c313b3. Frontend: None, no page deletes users.
- **Changes made:** 409 when an admin deletes their own account or another admin.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** As admin delete your own account through the API.
- **Expected result:** 409, the account still works.
- **Actual result:** Passed. 409. But the account could still be deactivated, see F3. Fixed on 28 December 2026.

## LT-49: PD-09, BE-029

- **Module:** Booking detail, Booking, Spot
- **Branch and commit:** Backend: `feat/no-show` 7648ae6. Frontend: `fix/no-show-text` 5fc8d29.
- **Changes made:** A check every minute ends the booking and frees the spot. New column `paid_until`, new field `paidUntil`. Both pages tell the driver the rule before it matters. Older bookings use 4 hours after the start.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Book 1 hour, pay, do not check in, wait until the paid time is over.
- **Expected result:** The page names the deadline. Then the booking is No-show, the spot is free, there is no refund, and the email says so.
- **Actual result:** Passed. No-show, spot free, no refund, email sent. The time was moved in the test database.

## LT-50: PD-10, BE-005

- **Module:** Booking review
- **Branch and commit:** Backend: `fix/lot-check-required` fc02116. Frontend: `fix/no-show-text` 5fc8d29.
- **Changes made:** 503 "Nothing was booked or charged." Try again works.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Stop ParkingLot, press Pay, start it again, press Try again.
- **Expected result:** "Nothing was booked or charged", then the payment opens.
- **Actual result:** Passed. Nothing was booked or charged, then Try again opened the payment.

## LT-51: PD-11, BE-030

- **Module:** Payment, Booking
- **Branch and commit:** Backend: `fix/payment-outbox` fb769ee. Frontend: None.
- **Changes made:** The payment and its message are saved together, and sending is repeated until it works. Three new tables in the Payment database. The other services still publish without an outbox, see the note in the record.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Pay with RabbitMQ stopped, then start RabbitMQ again within the payment time.
- **Expected result:** The booking becomes Confirmed by itself.
- **Actual result:** Passed. Confirmed by itself.

## LT-52: PD-12, BE-022

- **Module:** Create lot
- **Branch and commit:** Backend: `fix/lot-input-rules` fda677c. Frontend: No change, the form shows the reason.
- **Changes made:** 400 with a hint to add street, city and country.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Save a lot with an address that does not exist.
- **Expected result:** A message asks for street, city and country. The API answers 400.
- **Actual result:** Passed.

## LT-53: PD-14, FE-018

- **Module:** Edit lot (manager)
- **Branch and commit:** Backend: `fix/not-owner-forbidden` 049d61e. Frontend: `fix/lot-form-rules` 18957c3.
- **Changes made:** ParkingLot, Spot, Vehicle and Booking answer 403. 401 now only means that the login is missing or expired.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open the edit address of another manager's lot.
- **Expected result:** Back to My Lots with "You don't have permission", still logged in.
- **Actual result:** Failed. The form opens. Saving is refused with 403. See F6.

## LT-54: PD-15, FE-019

- **Module:** Booking review, Razorpay
- **Branch and commit:** Backend: None. Frontend: `feat/payment-prefill` 2111159.
- **Changes made:** The Razorpay form is filled in, and the page says so before the driver pays. Your privacy text should mention it too.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Press Pay as a driver with a phone number in the profile.
- **Expected result:** The page mentions the sharing, and the Razorpay form is filled in.
- **Actual result:** Passed. Sharing is mentioned; name, email and phone are filled in. Razorpay leaves out numbers it finds implausible, for example 9876543210.

## LT-55: PD-16, FE-020

- **Module:** Find lots (driver)
- **Branch and commit:** Backend: None. Frontend: `fix/remove-mock-map` 82eca78.
- **Changes made:** Nearby lots use the full page. A real map needs a provider and a key, and stays open as a new feature.
- **Verification so far:** Passed. Unit and integration tests only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Allow location on a phone and on a computer.
- **Expected result:** A list of real nearby lots, one column on a phone and two on a computer, no map.
- **Actual result:** Partly. With a simulated location in the browser.

## LT-56: Audit 19

- **Module:** Sign-in session
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 82e69fc. Frontend: `feature/frontend-technical-audit-remediation` b63fbb1.
- **Changes made:** The refresh token is a cookie; the access token lives in memory.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Sign in. Look at the storage and cookies in the browser tools. Reload the page. Wait 16 minutes and open My bookings.
- **Expected result:** No token in `localStorage`. The cookie is HttpOnly. The reload and the wait do not sign you out.
- **Actual result:** Passed. Still signed in after 16 minutes: the token was renewed and My bookings opened. A reload works too.

## LT-57: Audit 19

- **Module:** Sign-in session, two tabs
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 82e69fc. Frontend: `feature/frontend-technical-audit-remediation` b63fbb1.
- **Changes made:** Sign-out reaches the other tab. Two tabs may refresh at the same moment.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open two tabs. Reload both at once. Then sign out in one.
- **Expected result:** Both stay signed in after the reload. After the sign-out the second tab goes to the login page.
- **Actual result:** Passed.

## LT-58: Audit 19

- **Module:** Changed, reset or suspended account
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 82e69fc. Frontend: `feature/frontend-technical-audit-remediation` b63fbb1.
- **Changes made:** Sessions end on the server.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Sign in on two browsers. Change the password in one. In another run, suspend the user as admin.
- **Expected result:** The other browser asks for a new sign-in within 15 minutes.
- **Actual result:** Passed. The other session cannot be renewed.

## LT-59: Audit 18

- **Module:** Login protection
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 82e69fc. Frontend: None.
- **Changes made:** Ten wrong passwords for one email block that email for a while.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Enter a wrong password ten times, slowly enough for the limit per IP. Then enter the right one.
- **Expected result:** A message to wait, also for the right password. It works again after the time shown.
- **Actual result:** Passed. Page asks to wait. The 15 minutes were moved in the test database. The notice counts in seconds (898) and is gone after about 6 seconds.

## LT-60: Audit 18

- **Module:** Limits behind a proxy
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 82e69fc. Frontend: None.
- **Changes made:** Only a listed proxy may tell the address of the visitor.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Run behind nginx. Use up the login limit from one phone. Sign in from another network.
- **Expected result:** Only the first phone is limited.
- **Actual result:** Passed. Behind nginx: phone A was refused after 5 attempts, also with a faked X-Forwarded-For. Phone B could still try.

## LT-61: Audit 5

- **Module:** My bookings
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` c76d952. Frontend: `feature/frontend-technical-audit-remediation` 7f5523e.
- **Changes made:** Ten bookings per page from the server.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Use a driver with more than 20 bookings. Press Show more until the end. Check in, cancel and open details on a later page.
- **Expected result:** No booking is missing or doubled. All actions work on later pages.
- **Actual result:** Passed. Check-in and cancel on a later page work, list stays complete.

## LT-62: Audit 5

- **Module:** Bulk spots
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` c76d952. Frontend: None.
- **Changes made:** At most 200 spots per request.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Create 200 spots, then try 201.
- **Expected result:** 200 work. 201 shows the reason.
- **Actual result:** Passed.

## LT-63: Audit 6

- **Module:** Admin lists
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` ab56397. Frontend: None.
- **Changes made:** All manager names come with one call.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open the lists of lots as admin, then stop Auth and reload.
- **Expected result:** Names are shown. Without Auth the list still opens, without names.
- **Actual result:** Passed.

## LT-64: Audit 7 and 19

- **Module:** nginx, compression and content policy
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 26dfe45. Frontend: None.
- **Changes made:** One address, gzip and a strict content policy that allows Razorpay.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Run the production build behind the nginx example. Make a payment in Razorpay test mode. Watch the browser console.
- **Expected result:** The payment window opens. No blocked content in the console. Scripts arrive compressed.
- **Actual result:** Passed. Real test-mode payment through nginx and HTTPS. Nothing blocked by the content policy. Files over 1 KB arrive as gzip.

## LT-65: Audit 8 and 10

- **Module:** Loading placeholders
- **Branch and commit:** Backend: None. Frontend: `feature/frontend-technical-audit-remediation` 88cbbe5, a80f311.
- **Changes made:** Seven pages show boxes instead of text.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Slow the network down in the browser tools. Open each page. Run Lighthouse.
- **Expected result:** No jump when the content arrives. Note the CLS value; below 0.1 is good.
- **Actual result:** Failed. Manager bookings at 360 px: 0.163. Others below 0.05. Lighthouse not run. See F7.

## LT-66: Audit 11 and 12

- **Module:** Phone layout and empty states
- **Branch and commit:** Backend: None. Frontend: `feature/frontend-technical-audit-remediation` 88cbbe5.
- **Changes made:** Less padding, wrapping rows, larger buttons, a next step in two empty states.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open lot details, My Vehicles, My Lots and Spots at 360 px. Search for a city without lots. Open Spots as a manager without lots.
- **Expected result:** No sideways scrolling. The buttons lead to the next step.
- **Actual result:** Passed. Checked at 360 px.

## LT-67: Audit 13

- **Module:** Scroll position and motion
- **Branch and commit:** Backend: None. Frontend: `feature/frontend-technical-audit-remediation` a80f311.
- **Changes made:** Back returns to the old place; the device setting for less motion is respected.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Scroll down My bookings, open one, go back. Turn on less motion in the system settings.
- **Expected result:** The list is where it was, or at the top when it had to load again. Placeholders do not pulse.
- **Actual result:** Passed. After Back the list had loaded again and was at the top. No pulsing with less motion.

## LT-68: Audit 16

- **Module:** Lots that are not approved
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` ab56397. Frontend: None.
- **Changes made:** Visitors get 404; feedback is only for the manager and admins.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Open the address of a pending lot as a driver, its manager and an admin.
- **Expected result:** The driver sees "Lot not found". The other two see the lot.
- **Actual result:** Passed.

## LT-69: Audit 20 and 31

- **Module:** Containers
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 26dfe45. Frontend: None.
- **Changes made:** One Dockerfile, a production compose file and a migration step.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Follow `docs/DEPLOYMENT.md` on a test server. Then go back to the version before.
- **Expected result:** All services become ready. The rollback works without data loss.
- **Actual result:** Failed. Migrations ran and all services became ready, but the Gateway answers 502 for every API call (F9 in the report). With a workaround everything works. Going back was tested with Auth, the only service with a new migration: no data lost. F9 was fixed on 28 December 2026 and checked with Gateway, Auth and Payment; the whole setup was not run again.

## LT-70: Audit 21

- **Module:** Outbox
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 4199b8e, 82e69fc. Frontend: None.
- **Changes made:** Events wait in the database while RabbitMQ is down.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Stop RabbitMQ. Register a driver and start a booking. Start RabbitMQ again.
- **Expected result:** The email and the payment order arrive after the restart, once each.
- **Actual result:** Passed. Each once.

## LT-71: Audit 21 and 24

- **Module:** Email and payment retries
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 316deda. Frontend: None.
- **Changes made:** A short outage of the mail server or Razorpay is retried.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Use a wrong mail server address for a minute, then the right one. Do the same with the Razorpay address in test mode.
- **Expected result:** One email arrives. The booking gets its payment order.
- **Actual result:** Passed. Refunds behave differently, see F4.

## LT-72: Audit 23 and 29

- **Module:** Health and timeouts
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 389b964. Frontend: None.
- **Changes made:** Separate live and ready checks; calls between services end after a time limit.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Stop Redis and look at `/health/live` and `/health/ready`. Stop Spot and try to book.
- **Expected result:** Live stays healthy. Booking answers within seconds with a clear message.
- **Actual result:** Failed. Health and Spot are correct. With Redis stopped, booking gives 500. See F5.

## LT-73: Audit 25

- **Module:** Cancel and refund
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 389b964. Frontend: None.
- **Changes made:** Payment and Notification no longer skip each other's messages.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Pay in Razorpay test mode, then cancel. Repeat five times.
- **Expected result:** Every cancellation gives one refund and one email.
- **Actual result:** Failed. Four real payments, one refund each at Razorpay, but one was recorded as failed. See F1. Fixed on 28 December 2026, checked with a stand-in for Razorpay.

## LT-74: Audit 26

- **Module:** Backup and restore
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 26dfe45. Frontend: None.
- **Changes made:** Scripts for a daily backup and a restore test.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Run both scripts on the test server.
- **Expected result:** The restore test succeeds, and the tables hold the expected rows.
- **Actual result:** Passed. On the test databases, with a throw-away key.

## LT-75: Audit 27, 28 and 32

- **Module:** Logs, traces and alerts
- **Branch and commit:** Backend: `feature/backend-technical-audit-remediation` 389b964, 26dfe45. Frontend: None.
- **Changes made:** JSON logs with a trace id, traces and metrics.
- **Verification so far:** Automated tests and builds only. Not live tested.
- **Needs live testing:** The behaviour in the running application.
- **Steps:** Connect a collector. Make one booking. Stop Payment for ten minutes.
- **Expected result:** One trace shows the booking across the services. An alert arrives. No email address or token in the logs.
- **Actual result:** Passed. One trace shows the booking across all 8 services. Payment was stopped for 10 minutes: alert after 2.5 minutes, resolved afterwards. No tokens in the logs; only the admin email when the first admin is created. Some other alerts cannot fire (F10, F11).
