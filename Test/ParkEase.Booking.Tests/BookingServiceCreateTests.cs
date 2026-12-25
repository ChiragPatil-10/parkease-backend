using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Exceptions;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Services;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Exceptions;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Tests;

/// <summary>
/// Wires the real BookingService and BookingCreationValidator against mocked
/// collaborators (repository, Spot/Vehicle clients, saga trigger, cache).
/// </summary>
[TestFixture]
public class BookingServiceCreateTests
{
    private static readonly DateTime Now      = new(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid     DriverId = Guid.NewGuid();
    private static readonly Guid     LotId    = Guid.NewGuid();
    private static readonly Guid     SpotId   = Guid.NewGuid();
    private static readonly Guid     VehicleId = Guid.NewGuid();

    private Mock<IBookingRepository>    _repo    = null!;
    private Mock<ISpotServiceClient>    _spots   = null!;
    private Mock<IVehicleServiceClient> _vehicles = null!;
    private Mock<ILotServiceClient>     _lots    = null!;
    private Mock<ISagaTrigger>          _saga    = null!;
    private Mock<IDistributedCache>     _cache   = null!;
    private BookingService              _service = null!;
    private SpotDto                     _spot    = null!;

    [SetUp]
    public void SetUp()
    {
        _repo     = new Mock<IBookingRepository>();
        _spots    = new Mock<ISpotServiceClient>();
        _vehicles = new Mock<IVehicleServiceClient>();
        _lots     = new Mock<ILotServiceClient>();
        _saga     = new Mock<ISagaTrigger>();
        _cache    = new Mock<IDistributedCache>();

        // Moq returns an empty array (not null) by default, which would read as a cache hit.
        _cache.Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((byte[]?)null);

        _spot = new SpotDto(SpotId, LotId, Guid.NewGuid(), "A2", 1, "Standard", "FourWheeler",
            "Available", false, false, 12.50m, Now, Now);

        _spots.Setup(s => s.GetSpotAsync(SpotId, It.IsAny<CancellationToken>()))
              .ReturnsAsync(() => _spot);
        _vehicles.Setup(v => v.ValidateAsync(VehicleId, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new VehicleValidationDto(VehicleId, DriverId, "FourWheeler", false, true, "MH12AB1234"));
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new LotDto(LotId, Guid.NewGuid(), true, true, 10, 5, "Central Plaza"));

        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<BookingProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new BookingService(
            _repo.Object, _spots.Object, _vehicles.Object, _lots.Object, _saga.Object, _cache.Object, mapper,
            NullLogger<BookingService>.Instance,
            new BookingCreationValidator(new BookingRulesOptions(), new FixedClock(Now)),
            new BookingRulesOptions());
    }

    private static CreateBookingRequest Request(
        decimal total = 25m, DateTime? start = null, Guid? lotId = null, string key = "key-1") =>
        new(lotId ?? LotId, SpotId, VehicleId, start ?? Now.AddMinutes(15), total, key);

    private void AssertNothingCreated()
    {
        _repo.Verify(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()), Times.Never);
        _saga.Verify(s => s.SendAsync(It.IsAny<CreateBookingCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        // A rejected request must not reserve its idempotency key.
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ValidRequest_CreatesBooking_AndStartsSaga()
    {
        var (booking, wasReplay) = await _service.CreateAsync(DriverId, Request(total: 25m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(wasReplay, Is.False);
            Assert.That(booking.TotalAmount, Is.EqualTo(25m));
        });
        _repo.Verify(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()), Times.Once);
        _saga.Verify(s => s.SendAsync(It.IsAny<CreateBookingCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The outbox only stores a command that was published before the save, and drops it when the save fails
    /// (BookingOutboxTests.ARefusedBooking_LeavesNoCommandBehind). After the save it would never be sent.
    /// </summary>
    [Test]
    public async Task TheSagaCommand_IsPublishedBeforeTheBookingIsSaved()
    {
        var steps = new List<string>();
        _saga.Setup(s => s.SendAsync(It.IsAny<CreateBookingCommand>(), It.IsAny<CancellationToken>()))
             .Callback(() => steps.Add("publish")).Returns(Task.CompletedTask);
        _repo.Setup(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()))
             .Callback(() => steps.Add("save")).Returns(Task.CompletedTask);

        await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.That(steps, Is.EqualTo(new[] { "publish", "save" }));
    }

    private BookingEntity? Captured;

    private void CaptureAdded() =>
        _repo.Setup(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()))
             .Callback<BookingEntity, CancellationToken>((b, _) => Captured = b)
             .Returns(Task.CompletedTask);

    [Test]
    public async Task Create_StoresSnapshot_FromSpotVehicleAndLot()
    {
        CaptureAdded();

        var (response, _) = await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(Captured!.LotName, Is.EqualTo("Central Plaza"));
            Assert.That(Captured.SpotNumber, Is.EqualTo("A2"));
            Assert.That(Captured.SpotType, Is.EqualTo("Standard"));
            Assert.That(Captured.PlateNumber, Is.EqualTo("MH12AB1234"));
            Assert.That(response.LotName, Is.EqualTo("Central Plaza"));
            Assert.That(response.SpotNumber, Is.EqualTo("A2"));
            Assert.That(response.SpotType, Is.EqualTo("Standard"));
            Assert.That(response.PlateNumber, Is.EqualTo("MH12AB1234"));
        });
    }

    [Test]
    public void Create_WhenTheLotCannotBeChecked_IsRefused_AndNothingIsCreated()
    {
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
             .ThrowsAsync(new InvalidOperationException("lot service down"));

        var ex = Assert.ThrowsAsync<ServiceUnavailableException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None))!;

        Assert.That(ex.Message, Is.EqualTo(BookingService.LotUnknownMessage));
        AssertNothingCreated();
    }

    [Test]
    public void Create_WhenTheLotWasDeleted_IsRefused_AndNothingIsCreated()
    {
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>())).ReturnsAsync((LotDto?)null);

        Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None));
        AssertNothingCreated();
    }

    [TestCase(true, false, "This parking lot is closed.")]
    [TestCase(false, true, "This parking lot is not available for booking.")]
    [TestCase(false, false, "This parking lot is not available for booking.")]
    public void Create_WhenTheLotIsClosedOrNotApproved_IsRefused_AndNothingIsCreated(
        bool approved, bool open, string message)
    {
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new LotDto(LotId, Guid.NewGuid(), approved, open, 10, 5, "Central Plaza"));

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None))!;

        Assert.That(ex.Message, Is.EqualTo(message));
        AssertNothingCreated();
    }

    [TestCase("")]
    [TestCase(null)]
    public async Task Create_WhenLotNameIsEmpty_StillCreatesBooking_WithNullLotName(string? name)
    {
        CaptureAdded();
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new LotDto(LotId, Guid.NewGuid(), true, true, 10, 5, name));

        await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.That(Captured!.LotName, Is.Null);
    }

    [TestCase("")]
    [TestCase(null)]
    public async Task Create_EmptyPlate_BecomesNull(string? plate)
    {
        CaptureAdded();
        _vehicles.Setup(v => v.ValidateAsync(VehicleId, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new VehicleValidationDto(VehicleId, DriverId, "FourWheeler", false, true, plate));

        await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.That(Captured!.PlateNumber, Is.Null);
    }

    [Test]
    public void LotMismatch_IsRejected_AndNothingIsCreated()
    {
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => _service.CreateAsync(DriverId, Request(lotId: Guid.NewGuid()), CancellationToken.None))!;

        Assert.That(ex.Message, Is.EqualTo("The lot does not match the selected spot."));
        AssertNothingCreated();
    }

    [Test]
    public void StartTimeInThePast_IsRejected_AndNothingIsCreated()
    {
        Assert.ThrowsAsync<ArgumentException>(
            () => _service.CreateAsync(DriverId, Request(start: Now.AddMinutes(-3)), CancellationToken.None));
        AssertNothingCreated();
    }

    [Test]
    public void WrongAmount_IsRejected_AndNothingIsCreated()
    {
        Assert.ThrowsAsync<ArgumentException>(
            () => _service.CreateAsync(DriverId, Request(total: 20m), CancellationToken.None));
        AssertNothingCreated();
    }

    [Test]
    public void SpotNotAvailable_IsRejected_As409_AndNothingIsCreated()
    {
        _spot = _spot with { Status = "Reserved" };

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None))!;

        Assert.That(ex.Message, Is.EqualTo("This spot is not available."));
        AssertNothingCreated();
    }

    [Test]
    public async Task Replay_ReturnsOriginalBooking_EvenIfSpotIsNowReserved_AndInputsNowInvalid()
    {
        var original = BookingEntity.Create(
            DriverId, LotId, SpotId, VehicleId, VehicleType.FourWheeler, Now.AddMinutes(15), 25m, "key-1");
        _repo.Setup(r => r.GetByIdempotencyKeyAsync(DriverId, "key-1", It.IsAny<CancellationToken>()))
             .ReturnsAsync(original);

        // The first booking holds the spot (Reserved) and the start time has since
        // passed — a replay must still return the original, not 409/400.
        _spot = _spot with { Status = "Reserved" };
        var replay = Request(total: 25m, start: Now.AddMinutes(-30));

        var (booking, wasReplay) = await _service.CreateAsync(DriverId, replay, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(wasReplay, Is.True);
            Assert.That(booking.BookingId, Is.EqualTo(original.BookingId));
        });
        _spots.Verify(s => s.GetSpotAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        AssertNothingCreated();
    }

    // ── Idempotency races and other drivers' keys (BE-008, BE-009) ────────────

    private void InsertHitsTheUniqueIndex() =>
        _repo.Setup(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new DuplicateIdempotencyKeyException(new Exception("23505")));

    [Test]
    public async Task LosingTheRace_ReturnsTheWinnersBooking()
    {
        var winner = BookingEntity.Create(
            DriverId, LotId, SpotId, VehicleId, VehicleType.FourWheeler, Now.AddMinutes(15), 25m, "key-1");
        _repo.SetupSequence(r => r.GetByIdempotencyKeyAsync(DriverId, "key-1", It.IsAny<CancellationToken>()))
             .ReturnsAsync((BookingEntity?)null)
             .ReturnsAsync(winner);
        InsertHitsTheUniqueIndex();

        var (booking, wasReplay) = await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(wasReplay, Is.True);
            Assert.That(booking.BookingId, Is.EqualTo(winner.BookingId));
        });
    }

    [Test]
    public void AKeyUsedByAnotherDriver_IsAConflict_ThatRevealsNothing()
    {
        InsertHitsTheUniqueIndex(); // the lookup for this driver finds nothing

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None))!;

        Assert.That(ex.Message, Is.EqualTo("This idempotency key cannot be used. Send a new key for each booking."));
    }

    [Test]
    public void AFailedInsert_FreesTheKey_SoARetryIsPossible()
    {
        _repo.Setup(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new TimeoutException());

        Assert.ThrowsAsync<TimeoutException>(() => _service.CreateAsync(DriverId, Request(), CancellationToken.None));

        _cache.Verify(c => c.RemoveAsync($"idempotency:http:{DriverId}:key-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── One active booking per vehicle (PD-03, BE-016) ────────────────────────

    private void VehicleIsBusy() =>
        _repo.Setup(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new VehicleAlreadyBookedException());

    [Test]
    public void AVehicleWithAnActiveBooking_IsAConflict_AndTheKeyCanBeUsedAgain()
    {
        VehicleIsBusy();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None))!;

        Assert.That(ex.Message, Is.EqualTo("This vehicle already has an active booking. Finish or cancel that booking first."));
        _cache.Verify(c => c.RemoveAsync($"idempotency:http:{DriverId}:key-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ADoubleClick_IsAReplay_NotABusyVehicle()
    {
        var winner = BookingEntity.Create(
            DriverId, LotId, SpotId, VehicleId, VehicleType.FourWheeler, Now.AddMinutes(15), 25m, "key-1");
        _repo.SetupSequence(r => r.GetByIdempotencyKeyAsync(DriverId, "key-1", It.IsAny<CancellationToken>()))
             .ReturnsAsync((BookingEntity?)null)
             .ReturnsAsync(winner);
        VehicleIsBusy();

        var (booking, wasReplay) = await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.That((booking.BookingId, wasReplay), Is.EqualTo((winner.BookingId, true)));
    }

    // ── Vehicle type of the spot vs the vehicle ─────────────────────────────────

    [TestCase("TwoWheeler",  "Heavy",       "Heavy")]
    [TestCase("FourWheeler", "TwoWheeler",  "Two Wheeler")]
    [TestCase("Heavy",       "FourWheeler", "Four Wheeler")]
    public void Create_WhenTheSpotIsForAnotherVehicleType_IsRefused_WithTheExactMessage(
        string vehicleType, string spotVehicleType, string words)
    {
        _vehicles.Setup(v => v.ValidateAsync(VehicleId, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new VehicleValidationDto(VehicleId, DriverId, vehicleType, false, true, "MH12AB1234"));
        _spot = _spot with { VehicleType = spotVehicleType };

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(DriverId, Request(), CancellationToken.None));

        Assert.That(ex!.Message,
            Is.EqualTo($"This spot is for {words} vehicles. Choose a spot that matches your vehicle."));
        AssertNothingCreated();
    }

    [Test]
    public async Task Create_WhenTheSpotMatchesTheVehicleType_IsAccepted()
    {
        _spot = _spot with { VehicleType = "FourWheeler" };

        var (_, wasReplay) = await _service.CreateAsync(DriverId, Request(), CancellationToken.None);

        Assert.That(wasReplay, Is.False);
        _repo.Verify(r => r.AddAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Check-out before the booked start ───────────────────────────────────────

    [Test]
    public void Complete_BeforeTheStartTime_StoresEndTimeEqualToStartTime()
    {
        var start = DateTime.UtcNow.AddHours(2);
        var b = BookingEntity.Create(DriverId, LotId, SpotId, VehicleId, VehicleType.FourWheeler, start, 20m, "k-complete");
        b.Confirm();
        b.CheckIn();

        b.Complete(20m);

        Assert.That(b.EndTime, Is.EqualTo(start));
    }

    [Test]
    public void Complete_AfterTheStartTime_StoresNow()
    {
        var start = DateTime.UtcNow.AddHours(-2);
        var b = BookingEntity.Create(DriverId, LotId, SpotId, VehicleId, VehicleType.FourWheeler, start, 20m, "k-complete-2");
        b.Confirm();
        b.CheckIn();

        b.Complete(20m);

        Assert.That(b.EndTime, Is.GreaterThan(start));
    }
}
