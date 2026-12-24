# Pending decisions (master list)

This is the only place where decisions are recorded. Other documents link here.
All 16 are decided and none is open. On 24 December 2026 you asked for the best option from the point of view of a customer, so the options below were chosen for you. Nothing has been live tested. To change one, reply with the ID and another option.

| ID | Bug | Chosen option | Why |
|---|---|---|---|
| PD-01 | BE-011 | 1. Do not allow price 0 | A driver should never see a spot that can be chosen but not paid for. |
| PD-02 | BE-014 | 1. Refuse deletion while a booking is active | No surprise cancellation and no surprise refund. The driver decides about the booking first. |
| PD-03 | BE-016 | 1. One active booking per vehicle | One car can stand in one place. It also stops people holding several spots. |
| PD-04 | BE-024 | 1. Allow overnight, refuse equal times | Overnight parking is normal. Equal times are always a mistake. |
| PD-05 | BE-004 | 1 and 2 together: refuse while bookings are active, then archive | A driver who paid keeps the place. History and receipts keep the lot name. |
| PD-06 | BE-019 | 2. Calculate total and availability from real spots | A driver should only see spots that exist. |
| PD-07 | BE-026 | 1. Limit managers to their own lots | Payment data of a driver should be seen only by the business that was paid. |
| PD-08 | BE-028 | 1. Same rule as suspend | Nobody can lock everyone out by mistake. |
| PD-09 | BE-029 | 2. No-show at the end of the paid hours, no refund | The driver may arrive late and still use the time they paid for. After that the spot is free for others. |
| PD-10 | BE-005 | 2. Refuse with 503 | Trying again in a minute is better than paying for a closed lot. |
| PD-11 | BE-030 | 1. MassTransit outbox, in Payment | A driver who paid must never lose the booking because a message was lost. |
| PD-12 | BE-022 | 1. Change the code to 400 | It is wrong input, not a conflict. |
| PD-13 | None | 1. Keep the real dates | There is no proof for other dates. |
| PD-14 | FE-018 | 1. Answer 403 for "not the owner" | A manager should read "not yours", not be logged out. |
| PD-15 | FE-019 | 1. Fill name, email and phone | Less typing when paying on a phone. Razorpay asks for the same data anyway. |
| PD-16 | FE-020 | 2. Remove the map area until then | A driver must not walk to a marker that is not a real lot. |

## PD-01

- **Related bug:** BE-011
- **Area:** Backend
- **Service or module:** Booking, Payment, Spot
- **Affected file and functionality:** `BookingCreationValidator`, `BookingCreatedEventConsumer`, spot create and edit
- **Behaviour before:** A spot can cost 0. Booking it works, then payment setup fails and the booking is cancelled.
- **Problem:** Free spots look bookable but never are.
- **Why a decision is needed:** Whether ParkEase offers free parking is a business choice.
- **Recommended approach:** Do not allow price 0, unless free parking is a real feature.
- **Dependencies and impact:** Affects spot validation, and the frontend forms.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Do not allow price 0
- **Reason:** A driver should never see a spot that can be chosen but not paid for.
- **What changed:** Price must be above 0 for spots and lots, in the API and in the forms. Existing spots with price 0 need a price.
- **Backend:** `fix/price-required` 47368d8
- **Frontend:** `fix/lot-form-rules` 18957c3

| Option | Pros | Cons |
|---|---|---|
| 1. Do not allow price 0 | Small change, no payment change | Existing free spots must be given a price |
| 2. Confirm free bookings without payment | Supports free parking | New path through the saga, needs its own tests |

## PD-02

- **Related bug:** BE-014
- **Area:** Backend
- **Service or module:** Vehicle, Booking
- **Affected file and functionality:** `VehicleService.DeleteAsync`
- **Behaviour before:** The API warns that deleting a vehicle cancels its booking. The booking stays active.
- **Problem:** The message is untrue.
- **Why a decision is needed:** Cancelling a paid booking triggers a refund.
- **Recommended approach:** Refuse deletion while a booking is active.
- **Dependencies and impact:** Changes the `confirm=true` flow in the vehicles page.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Refuse deletion while a booking is active
- **Reason:** No surprise cancellation and no surprise refund. The driver decides about the booking first.
- **What changed:** 409 with the reason, whatever `confirm` says. 503 if the bookings cannot be checked. The page has no "Delete anyway" any more.
- **Backend:** `fix/vehicle-booking-rules` 1adf520
- **Frontend:** `fix/vehicle-delete-refusal` 4d47421

| Option | Pros | Cons |
|---|---|---|
| 1. Refuse deletion while a booking is active | Simple and safe, no surprise refunds | Driver must cancel first |
| 2. Really cancel the bookings | Matches the message | Booking needs a new consumer, refunds happen automatically |
| 3. Only correct the text | Smallest change | Bookings can point to a deleted vehicle |

## PD-03

- **Related bug:** BE-016
- **Area:** Backend
- **Service or module:** Booking
- **Affected file and functionality:** `BookingService.CreateAsync`
- **Behaviour before:** One vehicle can hold two active bookings at the same time.
- **Problem:** One car cannot be in two places, but bookings have no end time to compare.
- **Why a decision is needed:** Some drivers may book ahead for a later trip.
- **Recommended approach:** One active booking per vehicle.
- **Dependencies and impact:** Error message needed in the booking page.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. One active booking per vehicle
- **Reason:** One car can stand in one place. It also stops people holding several spots.
- **What changed:** 409 "This vehicle already has an active booking." Two requests at the same moment are covered too.
- **Backend:** `fix/vehicle-booking-rules` 1adf520
- **Frontend:** No change, the page shows the reason

| Option | Pros | Cons |
|---|---|---|
| 1. One active booking per vehicle | Simple, no overlap logic | No booking ahead while parked |
| 2. Block only overlapping times | More flexible | Needs a planned end time on bookings |
| 3. Allow it | No work | Spots can be held without use |

## PD-04

- **Related bug:** BE-024
- **Area:** Backend
- **Service or module:** ParkingLot
- **Affected file and functionality:** Lot create and update validators
- **Behaviour before:** A closing time before the opening time is accepted.
- **Problem:** It is either a typo or an overnight lot.
- **Why a decision is needed:** Only you know if overnight lots exist.
- **Recommended approach:** Allow overnight lots. Note that opening hours are not enforced on bookings today.
- **Dependencies and impact:** Frontend lot form must follow the same rule.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Allow overnight, refuse equal times
- **Reason:** Overnight parking is normal. Equal times are always a mistake.
- **What changed:** 18:00 to 02:00 is accepted, equal times are refused. A lot that never closes uses 00:00 to 23:59.
- **Backend:** `fix/lot-input-rules` fda677c
- **Frontend:** `fix/lot-form-rules` 18957c3

| Option | Pros | Cons |
|---|---|---|
| 1. Allow overnight, refuse equal times | Supports 18:00 to 06:00 | Typos are not caught |
| 2. Refuse closing before opening | Catches typos | No overnight lots |

## PD-05

- **Related bug:** BE-004
- **Area:** Backend
- **Service or module:** ParkingLot, Booking, Spot
- **Affected file and functionality:** `ParkingLotService.DeleteAsync`
- **Behaviour before:** A lot can be deleted while it has paid bookings. New bookings on it are now refused.
- **Problem:** Drivers can lose access to a place they paid for, and the spots remain in the Spot database.
- **Why a decision is needed:** It needs a rule and a new call between services.
- **Recommended approach:** Refuse while active bookings exist, and archive instead of deleting.
- **Dependencies and impact:** New gRPC method or a schema change.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1 and 2 together: refuse while bookings are active, then archive
- **Reason:** A driver who paid keeps the place. History and receipts keep the lot name.
- **What changed:** 409 while bookings are active, 503 if that cannot be checked. A deleted lot is hidden, not erased. New column `archived_at`.
- **Backend:** `fix/lot-archive` caf7f4c
- **Frontend:** None, no page deletes lots yet

| Option | Pros | Cons |
|---|---|---|
| 1. Refuse while active bookings exist, then delete the spots too | Protects drivers | ParkingLot must ask Booking, new gRPC method |
| 2. Soft delete (archive) | Keeps history and lot names | New column, all queries must filter |
| 3. Delete and refund everyone | Lot disappears at once | Many refunds, poor experience |

## PD-06

- **Related bug:** BE-019
- **Area:** Backend
- **Service or module:** Spot, ParkingLot
- **Affected file and functionality:** `SpotService.CreateAsync`, `ParkingLotEntity`
- **Behaviour before:** `totalSpots` is a typed number. The real spots are not compared with it.
- **Problem:** Drivers see availability for spots that do not exist.
- **Why a decision is needed:** Two services own two versions of the same number.
- **Recommended approach:** Calculate from real spots.
- **Dependencies and impact:** Changes the lot form, the counter and search results.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 2. Calculate total and availability from real spots
- **Reason:** A driver should only see spots that exist.
- **What changed:** `totalSpots` and `availableSpots` are counted by Spot. The typed number is optional and only a plan. New column `planned_spots`. Lots show 0 until Spot has started once.
- **Backend:** `fix/real-spot-counts` d461338
- **Frontend:** `fix/lot-form-rules` 18957c3

| Option | Pros | Cons |
|---|---|---|
| 1. Refuse spots beyond the total | Small change | Availability is still wrong until all spots exist |
| 2. Calculate total and availability from real spots | Always correct | Larger change, the typed total loses its meaning |

## PD-07

- **Related bug:** BE-026
- **Area:** Backend
- **Service or module:** Payment
- **Affected file and functionality:** `PaymentController`
- **Behaviour before:** Any manager can read any payment by id.
- **Problem:** Managers can see payments of other businesses.
- **Why a decision is needed:** It is documented behaviour, so changing it is a contract change.
- **Recommended approach:** Limit managers to their own lots.
- **Dependencies and impact:** The frontend does not appear to use the manager lookup.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Limit managers to their own lots
- **Reason:** Payment data of a driver should be seen only by the business that was paid.
- **What changed:** 404 for a payment of another manager. 503 if the lot cannot be checked. Payment needs `InternalApi:ServiceKey`.
- **Backend:** `fix/manager-payment-access` 0acc601
- **Frontend:** None, no manager page reads payments

| Option | Pros | Cons |
|---|---|---|
| 1. Limit managers to their own lots | Better privacy | Payment must look up the lot of a booking |
| 2. Admin only | Simple | Managers lose access |
| 3. Keep | No work | Privacy gap |

## PD-08

- **Related bug:** BE-028
- **Area:** Backend
- **Service or module:** Auth
- **Affected file and functionality:** `AdminService.DeleteUserAsync`
- **Behaviour before:** An admin can delete themselves or another admin.
- **Problem:** The last admin could be removed by mistake.
- **Why a decision is needed:** Suspend has this rule, but nobody stated it for delete.
- **Recommended approach:** Same rule as suspend.
- **Dependencies and impact:** Small change with tests.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Same rule as suspend
- **Reason:** Nobody can lock everyone out by mistake.
- **What changed:** 409 when an admin deletes their own account or another admin.
- **Backend:** `fix/admin-delete-protection` 0c313b3
- **Frontend:** None, no page deletes users

| Option | Pros | Cons |
|---|---|---|
| 1. Same rule as suspend | Consistent and safe | Admins must be removed in the database |
| 2. Protect only yourself and the last admin | More flexible | Slightly more code |
| 3. Keep | No work | Lockout risk |

## PD-09

- **Related bug:** BE-029
- **Area:** Backend
- **Service or module:** Booking, Spot, Payment
- **Affected file and functionality:** `BookingEntity.MarkNoShow`
- **Behaviour before:** A driver who never arrives keeps the spot reserved without limit.
- **Problem:** Spots are lost, and nothing ever ends the booking.
- **Why a decision is needed:** Needs a grace period and a refund rule.
- **Recommended approach:** No-show at the end of the paid hours, no refund.
- **Dependencies and impact:** A background job like `PendingBookingSweeper`, and a saga transition.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 2. No-show at the end of the paid hours, no refund
- **Reason:** The driver may arrive late and still use the time they paid for. After that the spot is free for others.
- **What changed:** A check every minute ends the booking and frees the spot. New column `paid_until`, new field `paidUntil`. Both pages tell the driver the rule before it matters. Older bookings use 4 hours after the start.
- **Backend:** `feat/no-show` 7648ae6
- **Frontend:** `fix/no-show-text` 5fc8d29

| Option | Pros | Cons |
|---|---|---|
| 1. No-show after a fixed time past the start, no refund | Frees spots, common practice | Drivers who are late lose the money |
| 2. No-show at the end of the paid hours, no refund | Fair, the time was paid for | Spot stays empty longer, booking must store the hours |
| 3. Manager marks it by hand | Human judgement | Depends on the manager |

## PD-10

- **Related bug:** BE-005
- **Area:** Backend
- **Service or module:** Booking
- **Affected file and functionality:** `BookingService.CreateAsync`
- **Behaviour before:** If the ParkingLot service cannot be reached, the booking continues without the open and approved check. This is the behaviour that existed before.
- **Problem:** During an outage a closed lot could be booked.
- **Why a decision is needed:** An existing test says a lot problem must never fail a booking.
- **Recommended approach:** Refuse. Outages are short, a wrong paid booking is harder to undo.
- **Dependencies and impact:** Changes an existing tested behaviour.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 2. Refuse with 503
- **Reason:** Trying again in a minute is better than paying for a closed lot.
- **What changed:** 503 "Nothing was booked or charged." Try again works.
- **Backend:** `fix/lot-check-required` fc02116
- **Frontend:** `fix/no-show-text` 5fc8d29

| Option | Pros | Cons |
|---|---|---|
| 1. Continue | Bookings survive an outage | Rule can be missed |
| 2. Refuse with 503 | Rule always applies | ParkingLot becomes required for booking |

## PD-11

- **Related bug:** BE-030
- **Area:** Backend
- **Service or module:** Payment, and the other publishers
- **Affected file and functionality:** `RabbitMqEventPublisher`, `PaymentSettlementService`
- **Behaviour before:** A failed publish is logged and forgotten.
- **Problem:** A paid booking can be cancelled when RabbitMQ is down at the wrong moment.
- **Why a decision is needed:** Architecture choice, affects several services.
- **Recommended approach:** Outbox in Payment first, then the others.
- **Dependencies and impact:** Schema change in Payment.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. MassTransit outbox, in Payment
- **Reason:** A driver who paid must never lose the booking because a message was lost.
- **What changed:** The payment and its message are saved together, and sending is repeated until it works. Three new tables in the Payment database. The other services still publish without an outbox, see the note in the record.
- **Backend:** `fix/payment-outbox` fb769ee
- **Frontend:** None

| Option | Pros | Cons |
|---|---|---|
| 1. MassTransit outbox | Reliable, standard solution | New tables in each service that uses it |
| 2. Payment only: let the webhook fail so Razorpay retries | Small change | Covers only this event |

**Still open in this area:** Auth, Booking, Spot, Vehicle and ParkingLot publish without an outbox. The one that matters most is Booking: if it stops at the exact moment a paid booking is cancelled, the refund message can still be lost. Adding the outbox to Booking is the recommended next step, and the others follow.

## PD-12

- **Related bug:** BE-022
- **Area:** Backend
- **Service or module:** ParkingLot
- **Affected file and functionality:** `ParkingLotService.CreateAsync`, `UpdateAsync`
- **Behaviour before:** An address that cannot be found gives 409. The API docs say 400.
- **Problem:** Code and docs disagree.
- **Why a decision is needed:** Changing the status changes the API contract.
- **Recommended approach:** Change the code to 400.
- **Dependencies and impact:** The lot form shows the server message for either status, to be checked.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Change the code to 400
- **Reason:** It is wrong input, not a conflict.
- **What changed:** 400 with a hint to add street, city and country.
- **Backend:** `fix/lot-input-rules` fda677c
- **Frontend:** No change, the form shows the reason

| Option | Pros | Cons |
|---|---|---|
| 1. Change the code to 400 | Correct meaning, matches the docs | Contract change |
| 2. Change the docs to 409 | No code risk | 409 is a poor fit for bad input |

## PD-13

- **Related bug:** None
- **Area:** Backend
- **Service or module:** Git history
- **Affected file and functionality:** Repository history
- **Behaviour before:** The history starts in December 2026 with real dates.
- **Problem:** You asked for an October timeline with at least seven days between services.
- **Why a decision is needed:** There was no Git history before. File times and migration dates are not proof of who did what and when.
- **Recommended approach:** Keep the real dates.
- **Dependencies and impact:** None.
- **Blocks other fixes:** No
- **Status:** Decided and closed
- **Chosen option:** 1. Keep the real dates
- **Reason:** There is no proof for other dates.
- **What changed:** Nothing to change.
- **Backend:** None
- **Frontend:** None

| Option | Pros | Cons |
|---|---|---|
| 1. Keep the real dates | Honest and simple | History looks short |
| 2. Reconstruct dates from evidence you provide | Shows older work | Needs your explicit approval and proof, and new commits are still reconstructions |

## PD-14

- **Related bug:** FE-018
- **Area:** Backend and frontend
- **Service or module:** ParkingLot, Spot, Vehicle, manager pages
- **Affected file and functionality:** Exception middleware of the three services, 401 handling in the pages
- **Behaviour before:** "Not the owner" answers 401, the same as an expired session.
- **Problem:** The frontend cannot tell the two apart and logs the manager out.
- **Why a decision is needed:** The 401 is written in the API docs, so changing it changes the contract.
- **Recommended approach:** Answer 403.
- **Dependencies and impact:** Three services, their docs and tests, and the manager pages.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Answer 403 for "not the owner"
- **Reason:** A manager should read "not yours", not be logged out.
- **What changed:** ParkingLot, Spot, Vehicle and Booking answer 403. 401 now only means that the login is missing or expired.
- **Backend:** `fix/not-owner-forbidden` 049d61e
- **Frontend:** `fix/lot-form-rules` 18957c3

| Option | Pros | Cons |
|---|---|---|
| 1. Answer 403 for "not the owner" | Correct meaning, no guessing in the frontend | Contract change in three services, frontend must handle 403 |
| 2. Keep 401 | No work | Managers can be logged out by mistake |

## PD-15

- **Related bug:** FE-019
- **Area:** Frontend
- **Service or module:** Payment window
- **Affected file and functionality:** `PaymentCheckoutService.openCheckout`
- **Behaviour before:** Razorpay opens with empty contact fields.
- **Problem:** The driver types name, email and phone again.
- **Why a decision is needed:** Filling them sends personal data to Razorpay before the driver enters it.
- **Recommended approach:** Fill them if your privacy text covers it.
- **Dependencies and impact:** One service and one test.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 1. Fill name, email and phone
- **Reason:** Less typing when paying on a phone. Razorpay asks for the same data anyway.
- **What changed:** The Razorpay form is filled in, and the page says so before the driver pays. Your privacy text should mention it too.
- **Backend:** None
- **Frontend:** `feat/payment-prefill` 2111159

| Option | Pros | Cons |
|---|---|---|
| 1. Fill name, email and phone | Faster payment | Personal data goes to Razorpay every time the window opens |
| 2. Keep them empty | Most private | More typing |

## PD-16

- **Related bug:** FE-020
- **Area:** Frontend
- **Service or module:** Find lots
- **Affected file and functionality:** `MAP_MARKERS`, `driver-lots.html`
- **Behaviour before:** The map area is a drawing with three fixed markers.
- **Problem:** Drivers may think the markers are real lots.
- **Why a decision is needed:** A real map needs a provider, a key and perhaps a cost.
- **Recommended approach:** Remove the markers now, add a real map later.
- **Dependencies and impact:** Layout of the page. A colour token is needed if the area stays.
- **Blocks other fixes:** No
- **Status:** Decided and implemented, not live tested
- **Chosen option:** 2. Remove the map area until then
- **Reason:** A driver must not walk to a marker that is not a real lot.
- **What changed:** Nearby lots use the full page. A real map needs a provider and a key, and stays open as a new feature.
- **Backend:** None
- **Frontend:** `fix/remove-mock-map` 82eca78

| Option | Pros | Cons |
|---|---|---|
| 1. Use a real map | Useful feature | New dependency and key |
| 2. Remove the map area until then | Honest, small change | Differs from the design |
| 3. Keep the drawing | No work | Misleading |
