# Skipped messages (audit item 25)

## What was wrong

All services shared one Redis key per message (`idempotency:<message id>`). Payment and Notification both listen to `BookingCreated` and `BookingCancelled`. Whichever came first marked the message as done, and **the other one skipped it silently**.

| Skipped by | Effect |
|---|---|
| Payment, on cancellation | A paid booking was cancelled and **not refunded** |
| Payment, on creation | No payment order. The booking timed out |
| Notification | The email was missing |

The local logs show it for certain: Payment skipped four cancellations on 27 October 2026, and Notification skipped one message on 24 October 2026. These were development data. The project has no production logs to check.

## What changed

- Payment has no Redis filter any more. Its database inbox (MassTransit) recognises a repeated message, in the same transaction as the payment.
- Only Notification still uses the filter, with keys of its own: `idempotency:notification:<consumer>:<message id>`.
- `MessageIdempotencyTests` publish one message to several services and require each to handle it once.
- Booking and Auth now write events to an outbox in the same transaction as the change.

## Was a real customer affected?

Run this on any environment that used the old version with real payments. **Both queries only read.** Nothing is corrected automatically.

1. In `parkease_payments`, paid and not refunded:

   ```sql
   SELECT booking_id, payment_id, razorpay_payment_id, amount, status, paid_at
   FROM payments
   WHERE status IN ('Captured', 'RefundFailed')
   ORDER BY paid_at;
   ```

2. In `parkease_bookings`, cancelled bookings among them (paste the booking ids from step 1):

   ```sql
   SELECT booking_id, created_at, updated_at, cancel_reason
   FROM bookings
   WHERE status = 'Cancelled' AND booking_id IN ('<id>', '<id>');
   ```

3. For each result, open the payment in the Razorpay Dashboard. Someone may have refunded it by hand.
4. If it was not refunded, refund it **in the Dashboard**, once, and write down who did it and when.

A no-show booking keeps its payment on purpose (PD-09), so it is not in step 2.
