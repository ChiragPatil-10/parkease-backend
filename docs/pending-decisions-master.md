# Pending decisions (master list)

This is the only place where decisions are recorded. Other documents link here.
Nothing below has been implemented. Reply with the ID and the option you want, for example "PD-01: option 1".

| ID | Bug | Area | Topic | Recommended |
|---|---|---|---|---|
| PD-01 | BE-011 | Backend | Free spots look bookable but never are. | Do not allow price 0, unless free parking is a real feature. |
| PD-02 | BE-014 | Backend | The message is untrue. | Refuse deletion while a booking is active. |
| PD-03 | BE-016 | Backend | One car cannot be in two places, but bookings have no end time to compare. | One active booking per vehicle. |
| PD-04 | BE-024 | Backend | It is either a typo or an overnight lot. | Allow overnight lots. Note that opening hours are not enforced on bookings today. |
| PD-05 | BE-004 | Backend | Drivers can lose access to a place they paid for, and the spots remain in the Spot database. | Refuse while active bookings exist, and archive instead of deleting. |
| PD-06 | BE-019 | Backend | Drivers see availability for spots that do not exist. | Calculate from real spots. |
| PD-07 | BE-026 | Backend | Managers can see payments of other businesses. | Limit managers to their own lots. |
| PD-08 | BE-028 | Backend | The last admin could be removed by mistake. | Same rule as suspend. |
| PD-09 | BE-029 | Backend | Spots are lost, and nothing ever ends the booking. | No-show at the end of the paid hours, no refund. |
| PD-10 | BE-005 | Backend | During an outage a closed lot could be booked. | Refuse. Outages are short, a wrong paid booking is harder to undo. |
| PD-11 | BE-030 | Backend | A paid booking can be cancelled when RabbitMQ is down at the wrong moment. | Outbox in Payment first, then the others. |
| PD-12 | BE-022 | Backend | Code and docs disagree. | Change the code to 400. |
| PD-13 | None | Backend | You asked for an October timeline with at least seven days between services. | Keep the real dates. |
| PD-14 | FE-018 | Backend and frontend | The frontend cannot tell the two apart and logs the manager out. | Answer 403. |
| PD-15 | FE-019 | Frontend | The driver types name, email and phone again. | Fill them if your privacy text covers it. |
| PD-16 | FE-020 | Frontend | Drivers may think the markers are real lots. | Remove the markers now, add a real map later. |

## PD-01

- **Related bug:** BE-011
- **Area:** Backend
- **Service or module:** Booking, Payment, Spot
- **Affected file and functionality:** `BookingCreationValidator`, `BookingCreatedEventConsumer`, spot create and edit
- **Current behaviour:** A spot can cost 0. Booking it works, then payment setup fails and the booking is cancelled.
- **Problem:** Free spots look bookable but never are.
- **Why a decision is needed:** Whether ParkEase offers free parking is a business choice.
- **Recommended approach:** Do not allow price 0, unless free parking is a real feature.
- **Dependencies and impact:** Affects spot validation, and the frontend forms.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Do not allow price 0 | Small change, no payment change | Existing free spots must be given a price |
| 2. Confirm free bookings without payment | Supports free parking | New path through the saga, needs its own tests |

## PD-02

- **Related bug:** BE-014
- **Area:** Backend
- **Service or module:** Vehicle, Booking
- **Affected file and functionality:** `VehicleService.DeleteAsync`
- **Current behaviour:** The API warns that deleting a vehicle cancels its booking. The booking stays active.
- **Problem:** The message is untrue.
- **Why a decision is needed:** Cancelling a paid booking triggers a refund.
- **Recommended approach:** Refuse deletion while a booking is active.
- **Dependencies and impact:** Changes the `confirm=true` flow in the vehicles page.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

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
- **Current behaviour:** One vehicle can hold two active bookings at the same time.
- **Problem:** One car cannot be in two places, but bookings have no end time to compare.
- **Why a decision is needed:** Some drivers may book ahead for a later trip.
- **Recommended approach:** One active booking per vehicle.
- **Dependencies and impact:** Error message needed in the booking page.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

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
- **Current behaviour:** A closing time before the opening time is accepted.
- **Problem:** It is either a typo or an overnight lot.
- **Why a decision is needed:** Only you know if overnight lots exist.
- **Recommended approach:** Allow overnight lots. Note that opening hours are not enforced on bookings today.
- **Dependencies and impact:** Frontend lot form must follow the same rule.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Allow overnight, refuse equal times | Supports 18:00 to 06:00 | Typos are not caught |
| 2. Refuse closing before opening | Catches typos | No overnight lots |

## PD-05

- **Related bug:** BE-004
- **Area:** Backend
- **Service or module:** ParkingLot, Booking, Spot
- **Affected file and functionality:** `ParkingLotService.DeleteAsync`
- **Current behaviour:** A lot can be deleted while it has paid bookings. New bookings on it are now refused.
- **Problem:** Drivers can lose access to a place they paid for, and the spots remain in the Spot database.
- **Why a decision is needed:** It needs a rule and a new call between services.
- **Recommended approach:** Refuse while active bookings exist, and archive instead of deleting.
- **Dependencies and impact:** New gRPC method or a schema change.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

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
- **Current behaviour:** `totalSpots` is a typed number. The real spots are not compared with it.
- **Problem:** Drivers see availability for spots that do not exist.
- **Why a decision is needed:** Two services own two versions of the same number.
- **Recommended approach:** Calculate from real spots.
- **Dependencies and impact:** Changes the lot form, the counter and search results.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Refuse spots beyond the total | Small change | Availability is still wrong until all spots exist |
| 2. Calculate total and availability from real spots | Always correct | Larger change, the typed total loses its meaning |

## PD-07

- **Related bug:** BE-026
- **Area:** Backend
- **Service or module:** Payment
- **Affected file and functionality:** `PaymentController`
- **Current behaviour:** Any manager can read any payment by id.
- **Problem:** Managers can see payments of other businesses.
- **Why a decision is needed:** It is documented behaviour, so changing it is a contract change.
- **Recommended approach:** Limit managers to their own lots.
- **Dependencies and impact:** The frontend does not appear to use the manager lookup.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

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
- **Current behaviour:** An admin can delete themselves or another admin.
- **Problem:** The last admin could be removed by mistake.
- **Why a decision is needed:** Suspend has this rule, but nobody stated it for delete.
- **Recommended approach:** Same rule as suspend.
- **Dependencies and impact:** Small change with tests.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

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
- **Current behaviour:** A driver who never arrives keeps the spot reserved without limit.
- **Problem:** Spots are lost, and nothing ever ends the booking.
- **Why a decision is needed:** Needs a grace period and a refund rule.
- **Recommended approach:** No-show at the end of the paid hours, no refund.
- **Dependencies and impact:** A background job like `PendingBookingSweeper`, and a saga transition.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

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
- **Current behaviour:** If the ParkingLot service cannot be reached, the booking continues without the open and approved check. This is the behaviour that existed before.
- **Problem:** During an outage a closed lot could be booked.
- **Why a decision is needed:** An existing test says a lot problem must never fail a booking.
- **Recommended approach:** Refuse. Outages are short, a wrong paid booking is harder to undo.
- **Dependencies and impact:** Changes an existing tested behaviour.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Continue | Bookings survive an outage | Rule can be missed |
| 2. Refuse with 503 | Rule always applies | ParkingLot becomes required for booking |

## PD-11

- **Related bug:** BE-030
- **Area:** Backend
- **Service or module:** Payment, and the other publishers
- **Affected file and functionality:** `RabbitMqEventPublisher`, `PaymentSettlementService`
- **Current behaviour:** A failed publish is logged and forgotten.
- **Problem:** A paid booking can be cancelled when RabbitMQ is down at the wrong moment.
- **Why a decision is needed:** Architecture choice, affects several services.
- **Recommended approach:** Outbox in Payment first, then the others.
- **Dependencies and impact:** Schema change in Payment.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. MassTransit outbox | Reliable, standard solution | New tables in each service that uses it |
| 2. Payment only: let the webhook fail so Razorpay retries | Small change | Covers only this event |

## PD-12

- **Related bug:** BE-022
- **Area:** Backend
- **Service or module:** ParkingLot
- **Affected file and functionality:** `ParkingLotService.CreateAsync`, `UpdateAsync`
- **Current behaviour:** An address that cannot be found gives 409. The API docs say 400.
- **Problem:** Code and docs disagree.
- **Why a decision is needed:** Changing the status changes the API contract.
- **Recommended approach:** Change the code to 400.
- **Dependencies and impact:** The lot form shows the server message for either status, to be checked.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Change the code to 400 | Correct meaning, matches the docs | Contract change |
| 2. Change the docs to 409 | No code risk | 409 is a poor fit for bad input |

## PD-13

- **Related bug:** None
- **Area:** Backend
- **Service or module:** Git history
- **Affected file and functionality:** Repository history
- **Current behaviour:** The history starts in December 2026 with real dates.
- **Problem:** You asked for an October timeline with at least seven days between services.
- **Why a decision is needed:** There was no Git history before. File times and migration dates are not proof of who did what and when.
- **Recommended approach:** Keep the real dates.
- **Dependencies and impact:** None.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Keep the real dates | Honest and simple | History looks short |
| 2. Reconstruct dates from evidence you provide | Shows older work | Needs your explicit approval and proof, and new commits are still reconstructions |

## PD-14

- **Related bug:** FE-018
- **Area:** Backend and frontend
- **Service or module:** ParkingLot, Spot, Vehicle, manager pages
- **Affected file and functionality:** Exception middleware of the three services, 401 handling in the pages
- **Current behaviour:** "Not the owner" answers 401, the same as an expired session.
- **Problem:** The frontend cannot tell the two apart and logs the manager out.
- **Why a decision is needed:** The 401 is written in the API docs, so changing it changes the contract.
- **Recommended approach:** Answer 403.
- **Dependencies and impact:** Three services, their docs and tests, and the manager pages.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Answer 403 for "not the owner" | Correct meaning, no guessing in the frontend | Contract change in three services, frontend must handle 403 |
| 2. Keep 401 | No work | Managers can be logged out by mistake |

## PD-15

- **Related bug:** FE-019
- **Area:** Frontend
- **Service or module:** Payment window
- **Affected file and functionality:** `PaymentCheckoutService.openCheckout`
- **Current behaviour:** Razorpay opens with empty contact fields.
- **Problem:** The driver types name, email and phone again.
- **Why a decision is needed:** Filling them sends personal data to Razorpay before the driver enters it.
- **Recommended approach:** Fill them if your privacy text covers it.
- **Dependencies and impact:** One service and one test.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Fill name, email and phone | Faster payment | Personal data goes to Razorpay every time the window opens |
| 2. Keep them empty | Most private | More typing |

## PD-16

- **Related bug:** FE-020
- **Area:** Frontend
- **Service or module:** Find lots
- **Affected file and functionality:** `MAP_MARKERS`, `driver-lots.html`
- **Current behaviour:** The map area is a drawing with three fixed markers.
- **Problem:** Drivers may think the markers are real lots.
- **Why a decision is needed:** A real map needs a provider, a key and perhaps a cost.
- **Recommended approach:** Remove the markers now, add a real map later.
- **Dependencies and impact:** Layout of the page. A colour token is needed if the area stays.
- **Blocks other fixes:** No
- **Status:** Pending My Decision

| Option | Pros | Cons |
|---|---|---|
| 1. Use a real map | Useful feature | New dependency and key |
| 2. Remove the map area until then | Honest, small change | Differs from the design |
| 3. Keep the drawing | No work | Misleading |
