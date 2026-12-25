using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Events;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Infrastructure.Sagas;

/// <summary>
/// Choreography-based saga driving a booking from creation through confirmation,
/// check-in/checkout, and cancellation/compensation. States:
///   Initial → SpotReserving → PaymentPending → Confirmed → CheckedIn → Completing → Completed
///   Cancelling → Cancelled
///
/// CheckIn is NOT a saga step (BookingService.CheckInAsync calls ISpotServiceClient.OccupyAsync
/// synchronously), but the saga still needs to observe Confirmed → CheckedIn so that the
/// later CheckOutBookingCommand has a state to transition out of.
///
/// Delivery guarantees (see BookingSagaDefinition): one message at a time, retried on failure,
/// and everything published inside an activity is held in the outbox until the saga row
/// is saved. That is why activities publish through the consume context (ctx.Publish) and never
/// through IEventPublisher (which resolves a publish endpoint that is not tied to the outbox).
/// </summary>
public sealed class BookingFulfillmentStateMachine : MassTransitStateMachine<BookingState>
{
    /// <summary>A cancel for a still-Pending booking younger than this may be racing its own create.</summary>
    private static readonly TimeSpan CreateInFlightWindow = TimeSpan.FromMinutes(2);

    public State SpotReserving  { get; private set; } = null!;
    public State PaymentPending { get; private set; } = null!;
    public State Confirmed      { get; private set; } = null!;
    public State CheckedIn      { get; private set; } = null!;
    public State Completing     { get; private set; } = null!;
    public State Completed      { get; private set; } = null!;
    public State Cancelling     { get; private set; } = null!;
    public State Cancelled      { get; private set; } = null!;

    public Event<CreateBookingCommand>        CreateBooking         { get; private set; } = null!;
    public Event<SpotReservedEvent>           SpotReserved          { get; private set; } = null!;
    public Event<SpotReservationFailedEvent>  SpotReservationFailed { get; private set; } = null!;
    public Event<PaymentPaidEvent>            PaymentPaid           { get; private set; } = null!;
    public Event<PaymentFailedEvent>          PaymentFailed         { get; private set; } = null!;
    public Event<CheckOutBookingCommand>      CheckOutBooking       { get; private set; } = null!;
    public Event<CancelBookingCommand>        CancelBooking         { get; private set; } = null!;
    public Event<MarkNoShowCommand>           MarkNoShow            { get; private set; } = null!;

    // NOTE: BookingFulfillmentStateMachine is registered by MassTransit as a SINGLETON
    // (state machine instances are stateless/shared, the per-booking state lives in
    // BookingState, not in this class). That means it can never take IBookingRepository or
    // ISpotServiceClient directly in its constructor, since those are scoped/HttpClient-backed
    // services and a singleton consuming a scoped service fails DI container validation at
    // startup. Instead we inject IServiceScopeFactory (itself a singleton-safe service) and open
    // a fresh scope inside every activity that needs one of those dependencies.
    //
    // releasePolicy is optional so existing registrations keep working; it only exists so tests can
    // run the release retries without real delays.
    public BookingFulfillmentStateMachine(
        IServiceScopeFactory scopeFactory,
        ILogger<BookingFulfillmentStateMachine> logger,
        SpotReleaseRetryPolicy? releasePolicy = null)
    {
        var releaseRetry = releasePolicy ?? new SpotReleaseRetryPolicy();

        InstanceState(x => x.CurrentState);

        Event(() => CreateBooking, e => e.CorrelateById(ctx => ctx.Message.BookingId));

        // SpotReserved / SpotReservationFailed with no saga row: the saga was already finalized (for
        // example the booking was cancelled first and the cancel handler released the spot). The event
        // itself is discarded, but the spot is released as a safety net in case that earlier release
        // failed. The release is guarded by the booking id, so it is a no-op unless THIS booking still
        // holds the spot, and it is skipped while the booking is still live (see ReleaseWithoutSagaAsync).
        Event(() => SpotReserved, e =>
        {
            e.CorrelateById(ctx => ctx.Message.BookingId);
            e.OnMissingInstance(m => m.ExecuteAsync(async ctx =>
            {
                logger.LogWarning(
                    "[SAGA] Missing saga instance for SpotReserved of booking {BookingId} (spot {SpotId}); discarding the event " +
                    "and making sure the spot is not left held by this booking.",
                    ctx.Message.BookingId, ctx.Message.SpotId);
                await ReleaseWithoutSagaAsync(scopeFactory, logger, releaseRetry,
                    ctx.Message.BookingId, ctx.Message.SpotId, "SpotReserved without a saga", ctx.CancellationToken);
            }));
        });
        Event(() => SpotReservationFailed, e =>
        {
            e.CorrelateById(ctx => ctx.Message.BookingId);
            e.OnMissingInstance(m => m.ExecuteAsync(async ctx =>
            {
                logger.LogWarning(
                    "[SAGA] Missing saga instance for SpotReservationFailed of booking {BookingId}; discarding the event " +
                    "and making sure the spot is not left held by this booking. Reason: {Reason}",
                    ctx.Message.BookingId, ctx.Message.Reason);
                await ReleaseWithoutSagaAsync(scopeFactory, logger, releaseRetry,
                    ctx.Message.BookingId, null, "SpotReservationFailed without a saga", ctx.CancellationToken);
            }));
        });

        // Payment may repeat PaymentPaidEvent (a verify replay), or deliver it after the saga is
        // gone (cancelled by the timeout), both are harmless and must not fault the saga queue.
        Event(() => PaymentPaid, e =>
        {
            e.CorrelateById(ctx => ctx.Message.BookingId);
            e.OnMissingInstance(m => m.ExecuteAsync(ctx =>
            {
                logger.LogWarning(
                    "[SAGA] Missing saga instance for PaymentPaid of booking {BookingId}; discarding.",
                    ctx.Message.BookingId);
                return Task.CompletedTask;
            }));
        });
        Event(() => PaymentFailed,         e => e.CorrelateById(ctx => ctx.Message.BookingId));
        Event(() => CheckOutBooking,       e => e.CorrelateById(ctx => ctx.Message.BookingId));
        Event(() => CancelBooking, e =>
        {
            e.CorrelateById(ctx => ctx.Message.BookingId);

            // No saga instance: the create command is still in flight, was lost, or the saga already
            // finished and was removed.
            e.OnMissingInstance(m => m.ExecuteAsync(async ctx =>
            {
                using var scope = OpenScope(ctx, scopeFactory);
                var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();

                var booking = await bookingRepo.GetByIdAsync(ctx.Message.BookingId, ctx.CancellationToken);
                if (booking is null || booking.Status != BookingStatus.Pending)
                {
                    logger.LogWarning(
                        "[SAGA] Missing saga instance for CancelBooking of booking {BookingId}; booking is {Status}, nothing to cancel.",
                        ctx.Message.BookingId, booking?.Status.ToString() ?? "not found");
                    return;
                }

                // A young Pending booking may still be inside its CreateBooking activity (spot being
                // reserved, no saga row yet). Cancelling now would leave that spot Reserved forever,
                // so fail this attempt and let the endpoint retry find the saga row.
                var age = DateTime.UtcNow - booking.CreatedAt;
                if (age < CreateInFlightWindow)
                {
                    logger.LogWarning(
                        "[SAGA] Missing saga instance for CancelBooking of booking {BookingId} created {AgeSeconds:F1}s ago; " +
                        "create may still be in flight, retrying.",
                        ctx.Message.BookingId, age.TotalSeconds);
                    throw new InvalidOperationException(
                        $"Booking {ctx.Message.BookingId} has no saga instance yet and is only {age.TotalSeconds:F1}s old; " +
                        "its create may still be in flight.");
                }

                // Old Pending booking with no saga: the create command was lost, or the saga row is gone. Without
                // a saga we cannot know whether this booking ever reserved the spot, so the release is the
                // guarded one: Spot only frees the spot if THIS booking is its recorded holder (or it has no
                // holder at all, a legacy row), and it is a no-op for a free spot or one held by another booking.
                logger.LogWarning(
                    "[SAGA] Cancelling booking {BookingId} that has no saga instance: {Reason}",
                    ctx.Message.BookingId, ctx.Message.Reason);

                var spotId   = booking.SpotId;
                var driverId = booking.DriverId;
                var lotId    = booking.LotId;

                await CancelBookingEntityAsync(
                    logger, bookingRepo, ctx, ctx.Message.BookingId, ctx.Message.Reason,
                    ctx.Message.Code ?? CancellationReason.Other, ctx.CancellationToken);

                var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();
                await TryReleaseAsync(logger, spotClient, releaseRetry,
                    ctx.Message.BookingId, spotId, driverId, lotId, "cancel of a booking without a saga", ctx.CancellationToken);
            }));
        });

        // No saga row (it was lost): the paid booking still has to end and give its spot back.
        Event(() => MarkNoShow, e =>
        {
            e.CorrelateById(ctx => ctx.Message.BookingId);
            e.OnMissingInstance(m => m.ExecuteAsync(async ctx =>
            {
                if (await IsMissedAsync(ctx, scopeFactory, ctx.Message.BookingId, ctx.CancellationToken))
                    await EndAsNoShowAsync(scopeFactory, logger, releaseRetry, ctx, ctx.Message.BookingId, ctx.CancellationToken);
            }));
        });

        // ── Initial → SpotReserving ─────────────────────────────────────────────
        Initially(
            When(CreateBooking)
                .Then(ctx =>
                {
                    Step(logger, ctx.Saga, "Initial", "CreateBooking");
                    ctx.Saga.DriverId = ctx.Message.DriverId;
                    ctx.Saga.SpotId   = ctx.Message.SpotId;
                    ctx.Saga.LotId    = ctx.Message.LotId;
                    ctx.Saga.Amount   = ctx.Message.TotalAmount;
                })
                .ThenAsync(async ctx =>
                {
                    using var scope = OpenScope(ctx, scopeFactory);
                    var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

                    var reserved = false;
                    string? failure = null;
                    try
                    {
                        await spotClient.ReserveAsync(ctx.Message.SpotId, ctx.Message.DriverId, ctx.Message.BookingId, ctx.CancellationToken);
                        reserved = true;
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Spot reservation failed for booking {BookingId}", ctx.Message.BookingId);
                        failure = ex.Message;
                    }

                    // Published outside the try so a publish problem is never reported as a failed
                    // reservation (which would leave a reserved spot behind). Both are held by the
                    // outbox until the saga row is saved.
                    if (reserved)
                    {
                        logger.LogInformation("[SAGA] Booking {BookingId}: spot {SpotId} reserved, publishing SpotReserved",
                            ctx.Message.BookingId, ctx.Message.SpotId);
                        await ctx.Publish(new SpotReservedEvent(ctx.Message.BookingId, ctx.Message.SpotId, ctx.Message.LotId));
                    }
                    else
                    {
                        logger.LogInformation("[SAGA] Booking {BookingId}: reservation failed, publishing SpotReservationFailed",
                            ctx.Message.BookingId);
                        await ctx.Publish(new SpotReservationFailedEvent(ctx.Message.BookingId, failure ?? "Spot reservation failed."));
                    }
                })
                .TransitionTo(SpotReserving));

        // ── SpotReserving → PaymentPending (happy path) ─────────────────────────
        During(SpotReserving,
            When(SpotReserved)
                .IfElseAsync(
                    async ctx =>
                    {
                        Step(logger, ctx.Saga, "SpotReserving", "SpotReserved");

                        using var scope = OpenScope(ctx, scopeFactory);
                        var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
                        var booking = await bookingRepo.GetByIdAsync(ctx.Saga.CorrelationId, ctx.CancellationToken);

                        if (booking is null)
                        {
                            logger.LogWarning(
                                "[SAGA] SpotReserved for booking {BookingId} but the booking does not exist; releasing the spot and finishing the saga.",
                                ctx.Saga.CorrelationId);
                            return false;
                        }
                        if (booking.Status != BookingStatus.Pending)
                        {
                            logger.LogWarning(
                                "[SAGA] SpotReserved for booking {BookingId} but it is already {Status}; releasing the spot, no BookingCreated.",
                                ctx.Saga.CorrelationId, booking.Status);
                            return false;
                        }
                        return true;
                    },
                    pending => pending
                        .ThenAsync(async ctx =>
                        {
                            using var scope = OpenScope(ctx, scopeFactory);
                            var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
                            var booking = await bookingRepo.GetByIdAsync(ctx.Saga.CorrelationId, ctx.CancellationToken);
                            if (booking is null)
                                throw new InvalidOperationException($"Booking {ctx.Saga.CorrelationId} disappeared during SpotReserved.");

                            logger.LogInformation("[SAGA] Booking {BookingId}: publishing BookingCreated, moving to PaymentPending",
                                booking.BookingId);
                            await ctx.Publish(
                                new BookingCreatedEvent(
                                    booking.BookingId, booking.DriverId, booking.LotId, booking.SpotId,
                                    booking.VehicleType, booking.TotalAmount, DateTime.UtcNow,
                                    booking.LotName, booking.SpotNumber),
                                ctx.CancellationToken);
                        })
                        .TransitionTo(PaymentPending),
                    notPending => notPending
                        .ThenAsync(async ctx =>
                        {
                            using var scope = OpenScope(ctx, scopeFactory);
                            var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();
                            await TryReleaseAsync(logger, spotClient, releaseRetry, ctx.Saga, "SpotReserved for a booking that is no longer Pending", ctx.CancellationToken);
                        })
                        .TransitionTo(Cancelled)
                        .Finalize()),

            // ── SpotReserving → Cancelled (nothing to compensate, spot never reserved) ──
            When(SpotReservationFailed)
                .ThenAsync(async ctx =>
                {
                    Step(logger, ctx.Saga, "SpotReserving", "SpotReservationFailed");

                    using var scope = OpenScope(ctx, scopeFactory);
                    var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
                    var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

                    await CancelBookingEntityAsync(logger, bookingRepo, ctx, ctx.Saga.CorrelationId, ctx.Message.Reason, CancellationReason.SpotUnavailable, ctx.CancellationToken);

                    // The reserve call failed or timed out, but Spot may have committed it (the reply was lost
                    // or late), which would leave the spot Reserved for a cancelled booking. The release is
                    // guarded by the booking id: it frees the spot only if THIS booking holds it, so it is
                    // harmless when the spot was never reserved or belongs to someone else (the usual reason
                    // for a failed reserve). It retries because the reserve may still be finishing on Spot.
                    await TryReleaseAsync(logger, spotClient, releaseRetry, ctx.Saga, "reservation failed or timed out", ctx.CancellationToken);
                })
                .TransitionTo(Cancelled)
                .Finalize());

        // ── PaymentPending → Confirmed (the driver paid) / → Cancelling (order failed) ──
        // The booking stays Pending in PaymentPending until PaymentPaidEvent arrives (published
        // by Payment once a payment is verified or the Razorpay webhook reports it), or until
        // the sweeper's CancelBookingCommand cancels it.
        During(PaymentPending,
            When(PaymentPaid)
                .ThenAsync(async ctx =>
                {
                    Step(logger, ctx.Saga, "PaymentPending", "PaymentPaid");

                    using var scope = OpenScope(ctx, scopeFactory);
                    var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();

                    var booking = await bookingRepo.GetByIdAsync(ctx.Saga.CorrelationId, ctx.CancellationToken);
                    if (booking is not null)
                    {
                        booking.Confirm();
                        await bookingRepo.UpdateAsync(booking, ctx.CancellationToken);
                        await ctx.Publish(
                            new BookingConfirmedEvent(booking.BookingId, DateTime.UtcNow),
                            ctx.CancellationToken);
                    }
                    else
                    {
                        logger.LogWarning("[SAGA] PaymentPaid for booking {BookingId} but the booking does not exist.", ctx.Saga.CorrelationId);
                    }
                })
                .TransitionTo(Confirmed),

            When(PaymentFailed)
                .TransitionTo(Cancelling)
                .ThenAsync(async ctx =>
                {
                    Step(logger, ctx.Saga, "PaymentPending", "PaymentFailed");

                    using var scope = OpenScope(ctx, scopeFactory);
                    var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
                    var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

                    // Compensate: release the spot reservation. Spot Service adds the slot back to the lot's
                    // AvailableSpots as part of the release, so the saga must NOT call the lot service too.
                    // (doing both incremented the counter twice).
                    await TryReleaseAsync(logger, spotClient, releaseRetry, ctx.Saga, "PaymentFailed compensation", ctx.CancellationToken);

                    await CancelBookingEntityAsync(logger, bookingRepo, ctx, ctx.Saga.CorrelationId, ctx.Message.Reason, CancellationReason.PaymentFailed, ctx.CancellationToken);
                })
                .TransitionTo(Cancelled)
                .Finalize());

        // A repeated PaymentPaidEvent in any other live state is a no-op.
        During(SpotReserving, Confirmed, CheckedIn, Completing,
            Ignore(PaymentPaid));
        During(Cancelling,
            Ignore(PaymentPaid));

        // A repeated or late SpotReserved / SpotReservationFailed in a later live state is a no-op.
        During(PaymentPending, Confirmed, CheckedIn, Completing,
            Ignore(SpotReserved),
            Ignore(SpotReservationFailed));
        During(Cancelling,
            Ignore(SpotReserved),
            Ignore(SpotReservationFailed));

        // ── Confirmed → CheckedIn ────────────────────────────────────────────────
        // CheckIn itself happens synchronously via BookingService.CheckInAsync (outside
        // the saga); there is no event here to drive the transition automatically, the
        // saga simply accepts a CheckOutBookingCommand once the entity is already CheckedIn
        // (validated by BookingService before sending the command), so no explicit
        // During(Confirmed, ...) handler is required for check-in.

        // ── Confirmed → NoShow (the driver never arrived) ───────────────────────
        // The saga does not see a check-in, so the booking itself decides: one that was checked in just now
        // stays as it is and waits for its check-out.
        During(Confirmed,
            When(MarkNoShow)
                .IfAsync(ctx => IsMissedAsync(ctx, scopeFactory, ctx.Saga.CorrelationId, ctx.CancellationToken),
                    missed => missed
                        .ThenAsync(ctx =>
                        {
                            Step(logger, ctx.Saga, "Confirmed", "MarkNoShow");
                            return EndAsNoShowAsync(scopeFactory, logger, releaseRetry, ctx, ctx.Saga.CorrelationId, ctx.CancellationToken);
                        })
                        .Finalize()));

        During(SpotReserving, PaymentPending, CheckedIn, Completing, Ignore(MarkNoShow));
        During(Cancelling, Ignore(MarkNoShow));

        // ── CheckedIn → Completing → Completed ──────────────────────────────────
        During(Confirmed, CheckedIn,
            When(CheckOutBooking)
                .TransitionTo(Completing)
                .ThenAsync(async ctx =>
                {
                    Step(logger, ctx.Saga, "Confirmed/CheckedIn", "CheckOutBooking");

                    using var scope = OpenScope(ctx, scopeFactory);
                    var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
                    var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

                    var booking = await bookingRepo.GetByIdAsync(ctx.Saga.CorrelationId, ctx.CancellationToken);
                    if (booking is not null)
                    {
                        booking.Complete(ctx.Message.FinalAmount);
                        await bookingRepo.UpdateAsync(booking, ctx.CancellationToken);

                        await TryReleaseAsync(logger, spotClient, releaseRetry, ctx.Saga, "checkout", ctx.CancellationToken);

                        await ctx.Publish(
                            new BookingCompletedEvent(
                                booking.BookingId, DateTime.UtcNow, booking.TotalAmount, DateTime.UtcNow),
                            ctx.CancellationToken);
                    }
                    else
                    {
                        logger.LogWarning("[SAGA] CheckOutBooking for booking {BookingId} but the booking does not exist.", ctx.Saga.CorrelationId);
                    }
                })
                .TransitionTo(Completed)
                .Finalize());

        // ── Cancellation/compensation from any non-terminal state ───────────────
        During(SpotReserving, PaymentPending, Confirmed, CheckedIn,
            When(CancelBooking)
                .TransitionTo(Cancelling)
                .ThenAsync(async ctx =>
                {
                    Step(logger, ctx.Saga, "SpotReserving/PaymentPending/Confirmed/CheckedIn", "CancelBooking");

                    using var scope = OpenScope(ctx, scopeFactory);
                    var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
                    var spotClient = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

                    await TryReleaseAsync(logger, spotClient, releaseRetry, ctx.Saga, "cancel", ctx.CancellationToken);

                    await CancelBookingEntityAsync(logger, bookingRepo, ctx, ctx.Saga.CorrelationId, ctx.Message.Reason, ctx.Message.Code ?? CancellationReason.Other, ctx.CancellationToken);
                })
                .TransitionTo(Cancelled)
                .Finalize());

        SetCompletedWhenFinalized();
    }

    /// <summary>NoShow counts too: an earlier attempt may have stored the status and failed before it finished.</summary>
    private static async Task<bool> IsMissedAsync(ConsumeContext consume, IServiceScopeFactory scopeFactory, Guid bookingId, CancellationToken ct)
    {
        using var scope = OpenScope(consume, scopeFactory);
        var booking = await scope.ServiceProvider.GetRequiredService<IBookingRepository>().GetByIdAsync(bookingId, ct);
        return booking?.Status is BookingStatus.Confirmed or BookingStatus.NoShow;
    }

    /// <summary>
    /// Stores the no-show first: a check-in saved at the same moment makes that fail (xmin), the message is
    /// retried and then finds a checked-in booking. Only after that is the spot released and the driver told.
    /// </summary>
    private static async Task EndAsNoShowAsync(
        IServiceScopeFactory scopeFactory, ILogger logger, SpotReleaseRetryPolicy retry,
        ConsumeContext consume, Guid bookingId, CancellationToken ct)
    {
        using var scope = OpenScope(consume, scopeFactory);
        var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var spotClient  = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

        var booking = await bookingRepo.GetByIdAsync(bookingId, ct)
            ?? throw new InvalidOperationException($"Booking {bookingId} disappeared while it was ended as a no-show.");

        if (booking.Status == BookingStatus.Confirmed)
        {
            booking.MarkNoShow();
            await bookingRepo.UpdateAsync(booking, ct);
        }

        await TryReleaseAsync(logger, spotClient, retry,
            bookingId, booking.SpotId, booking.DriverId, booking.LotId, "no-show", ct);

        await consume.Publish(new BookingNoShowEvent(bookingId, DateTime.UtcNow), ct);
    }


    /// <summary>
    /// The scope this message is handled in, so the booking is saved in the saga's own transaction (see
    /// BookingSagaDefinition): if the saga cannot be saved, the booking change is undone with it.
    /// A test without such a scope gets a new one.
    /// </summary>
    private static ActivityScope OpenScope(ConsumeContext context, IServiceScopeFactory scopeFactory)
    {
        if (context.TryGetPayload(out IServiceProvider? current) && current is not null)
            return new ActivityScope(current, null);

        var own = scopeFactory.CreateScope();
        return new ActivityScope(own.ServiceProvider, own);
    }

    private readonly record struct ActivityScope(IServiceProvider ServiceProvider, IDisposable? Owned) : IDisposable
    {
        public void Dispose() => Owned?.Dispose();
    }

    private static void Step(ILogger logger, BookingState saga, string state, string step)
        => logger.LogInformation("[SAGA] Booking {BookingId} state {State} step {Step}",
            saga.CorrelationId, saga.CurrentState ?? state, step);

    private static Task TryReleaseAsync(
        ILogger logger, ISpotServiceClient spotClient, SpotReleaseRetryPolicy retry, BookingState saga, string why, CancellationToken ct)
        => TryReleaseAsync(logger, spotClient, retry, saga.CorrelationId, saga.SpotId, saga.DriverId, saga.LotId, why, ct);

    /// <summary>
    /// Releases the spot on behalf of a booking, guarded by the booking id (Spot only frees a spot that
    /// this booking holds). Retries a failed call up to the policy's attempt count with a short delay.
    /// "Not held by this booking" and "already available" count as success: there was nothing to free.
    /// If every attempt fails it logs at Error with the booking and spot ids and returns false; it never
    /// throws, so a release problem can never fault or stall the saga.
    /// </summary>
    private static async Task<bool> TryReleaseAsync(
        ILogger logger, ISpotServiceClient spotClient, SpotReleaseRetryPolicy retry,
        Guid bookingId, Guid spotId, Guid driverId, Guid lotId, string why, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await spotClient.ReleaseAsync(spotId, driverId, bookingId, ct);
                logger.LogInformation("[SAGA] Booking {BookingId}: released spot {SpotId} ({Why}, attempt {Attempt})",
                    bookingId, spotId, why, attempt);
                return true;
            }
            catch (SpotNotHeldException)
            {
                logger.LogInformation(
                    "[SAGA] Booking {BookingId}: spot {SpotId} is held by another booking, nothing to release ({Why}).",
                    bookingId, spotId, why);
                return true;
            }
            catch (Exception ex) when (IsAlreadyAvailable(ex))
            {
                logger.LogInformation(
                    "[SAGA] Booking {BookingId}: spot {SpotId} is already available, nothing to release ({Why}).",
                    bookingId, spotId, why);
                return true;
            }
            catch (Exception ex)
            {
                var finalAttempt = attempt >= retry.MaxAttempts || ct.IsCancellationRequested;
                if (finalAttempt)
                {
                    logger.LogError(ex,
                        "[SAGA] Booking {BookingId}: releasing spot {SpotId} failed after {Attempts} attempt(s) ({Why}); " +
                        "the spot may be left held and needs a manual check (lot {LotId}).",
                        bookingId, spotId, attempt, why, lotId);
                    return false;
                }

                logger.LogWarning(ex,
                    "[SAGA] Booking {BookingId}: releasing spot {SpotId} failed ({Why}), attempt {Attempt} of {Max}; retrying.",
                    bookingId, spotId, why, attempt, retry.MaxAttempts);

                try
                {
                    await Task.Delay(retry.Delays[attempt - 1], ct);
                }
                catch (OperationCanceledException)
                {
                    logger.LogError(
                        "[SAGA] Booking {BookingId}: releasing spot {SpotId} abandoned, the consumer was cancelled ({Why}); " +
                        "the spot may be left held and needs a manual check (lot {LotId}).",
                        bookingId, spotId, why, lotId);
                    return false;
                }
            }
        }
    }

    // A Spot that predates the idempotent Release answers an already-free spot with an error; treat it as done.
    private static bool IsAlreadyAvailable(Exception ex)
        => ex.Message.Contains("already available", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A booking whose saga row is gone. Releases the spot (guarded by the booking id) only when the booking
    /// is finished (Cancelled, Completed, NoShow) or no longer exists: then it must not hold a spot, so this
    /// is a safety net for an earlier release that failed. A booking that is still live (Pending, Confirmed,
    /// CheckedIn) is left alone; freeing its spot would be wrong.
    /// </summary>
    private static async Task ReleaseWithoutSagaAsync(
        IServiceScopeFactory scopeFactory, ILogger logger, SpotReleaseRetryPolicy retry,
        Guid bookingId, Guid? spotIdHint, string why, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var bookingRepo = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var spotClient  = scope.ServiceProvider.GetRequiredService<ISpotServiceClient>();

        var booking = await bookingRepo.GetByIdAsync(bookingId, ct);

        if (booking is not null && booking.Status is BookingStatus.Pending or BookingStatus.Confirmed or BookingStatus.CheckedIn)
        {
            logger.LogWarning(
                "[SAGA] Booking {BookingId} has no saga instance but is still {Status}; not releasing its spot ({Why}).",
                bookingId, booking.Status, why);
            return;
        }

        var spotId = spotIdHint ?? booking?.SpotId;
        if (spotId is null)
        {
            logger.LogWarning("[SAGA] Booking {BookingId}: cannot release, no spot id is known ({Why}).", bookingId, why);
            return;
        }

        await TryReleaseAsync(logger, spotClient, retry, bookingId, spotId.Value,
            booking?.DriverId ?? Guid.Empty, booking?.LotId ?? Guid.Empty, why, ct);
    }

    /// <summary>
    /// Cancels the booking entity and publishes BookingCancelledEvent through the consume context
    /// (so the outbox holds it until the saga row is saved). A booking that is already finished
    /// (Cancelled, Completed, NoShow) is skipped quietly; BookingEntity.Cancel would throw for it.
    /// </summary>
    private static async Task CancelBookingEntityAsync(
        ILogger            logger,
        IBookingRepository bookingRepo,
        ConsumeContext     consume,
        Guid               bookingId,
        string             reason,
        CancellationReason code,
        CancellationToken  ct)
    {
        var booking = await bookingRepo.GetByIdAsync(bookingId, ct);
        if (booking is null)
        {
            logger.LogWarning("[SAGA] Cannot cancel booking {BookingId}: not found.", bookingId);
            return;
        }
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
        {
            logger.LogInformation("[SAGA] Booking {BookingId} is already {Status}; skipping cancel.", bookingId, booking.Status);
            return;
        }

        booking.Cancel(reason, code);
        await bookingRepo.UpdateAsync(booking, ct);

        await consume.Publish(
            new BookingCancelledEvent(
                booking.BookingId, reason, DateTime.UtcNow,
                booking.CancelReason?.ToString(), // the code the entity stored (= BookingResponse.CancelReason)
                booking.DriverId, booking.LotName, booking.SpotNumber, booking.TotalAmount),
            ct);
    }
}
