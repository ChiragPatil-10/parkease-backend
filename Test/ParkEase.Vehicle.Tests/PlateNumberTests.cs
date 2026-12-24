using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using AutoMapper;
using Moq;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Application.Interfaces;
using ParkEase.Vehicle.Application.Mappings;
using ParkEase.Vehicle.Application.Services;
using ParkEase.Vehicle.Application.Validators;
using ParkEase.Vehicle.Domain;
using ParkEase.Vehicle.Domain.Entities;
using ParkEase.Vehicle.Domain.Enums;
using ParkEase.Vehicle.Domain.Interfaces;

namespace ParkEase.Vehicle.Tests;

[TestFixture]
public class PlateNumberTests
{
    private const string Message = "Enter a valid vehicle number, for example KA05AB1234.";
    private static readonly Guid Driver = Guid.NewGuid();
    private readonly CreateVehicleRequestValidator _validator = new();

    private static CreateVehicleRequest Req(string plate)
        => new(plate, VehicleType.FourWheeler, "Maruti", "Swift");

    private static VehicleService BuildService(Mock<IVehicleRepository> repo)
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<VehicleProfile>(), NullLoggerFactory.Instance).CreateMapper();
        return new VehicleService(repo.Object, Mock.Of<IBookingServiceClient>(), Mock.Of<IEventPublisher>(),
            mapper, NullLogger<VehicleService>.Instance);
    }

    // ── helper ───────────────────────────────────────────────────────────────

    [TestCase("ka 05 pe 3601", "KA05PE3601")]
    [TestCase("KA-05-PE-3601", "KA05PE3601")]
    [TestCase("  mh12 ab-1234 ", "MH12AB1234")]
    [TestCase("22 bh 1234 ab", "22BH1234AB")]
    public void Normalize_RemovesSpacesAndHyphens_AndUppercases(string raw, string expected)
        => Assert.That(PlateNumberFormat.Normalize(raw), Is.EqualTo(expected));

    [TestCase("KA05PE3601")]
    [TestCase("MH12AB1234")]
    [TestCase("DL1CAB1234")]
    [TestCase("22BH1234AB")]
    [TestCase("22BH1234A")]
    public void IsValid_AcceptsRealPlates(string plate)
        => Assert.That(PlateNumberFormat.IsValid(plate), Is.True);

    [TestCase("AB12")]
    [TestCase("ABC")]
    [TestCase("1234")]
    [TestCase("KA05PE360")]
    [TestCase("KA05PE36012")]
    [TestCase("")]
    [TestCase("22BH1234ABC")]
    public void IsValid_RejectsOthers(string plate)
        => Assert.That(PlateNumberFormat.IsValid(plate), Is.False);

    // ── validator ────────────────────────────────────────────────────────────

    [TestCase("KA05PE3601")]
    [TestCase("ka 05 pe 3601")]
    [TestCase("MH12AB1234")]
    [TestCase("DL1CAB1234")]
    [TestCase("22BH1234AB")]
    public void Validator_AcceptsValidPlates(string plate)
        => Assert.That(_validator.Validate(Req(plate)).IsValid, Is.True);

    [TestCase("AB12")]
    [TestCase("ABC")]
    [TestCase("1234")]
    [TestCase("KA05PE360")]
    [TestCase("KA05 PE 36012")]
    [TestCase("")]
    [TestCase("KA05PE3601 KA05PE3601 KA05")]   // longer than 20
    public void Validator_RefusesBadPlates_WithTheExactMessage(string plate)
    {
        var result = _validator.Validate(Req(plate));

        Assert.That(result.IsValid, Is.False);
        var plateErrors = result.Errors.Where(e => e.PropertyName == nameof(CreateVehicleRequest.PlateNumber)).ToList();
        Assert.That(plateErrors, Is.Not.Empty);
        Assert.That(plateErrors.Select(e => e.ErrorMessage), Is.All.EqualTo(Message));
    }

    [Test]
    public void Validator_RefusesPlateLongerThan20_WithTheExactMessage()
    {
        var result = _validator.Validate(Req(new string('A', 21)));
        Assert.That(result.Errors.Select(e => e.ErrorMessage).Distinct(), Is.EqualTo(new[] { Message }));
    }

    // ── service ──────────────────────────────────────────────────────────────

    [TestCase("KA05PE3601", "KA05PE3601")]
    [TestCase("ka 05 pe 3601", "KA05PE3601")]
    [TestCase("MH12AB1234", "MH12AB1234")]
    [TestCase("DL1CAB1234", "DL1CAB1234")]
    [TestCase("22BH1234AB", "22BH1234AB")]
    public async Task Create_StoresTheNormalizedPlate(string raw, string stored)
    {
        var repo = new Mock<IVehicleRepository>();
        VehicleEntity? added = null;
        repo.Setup(r => r.AddAsync(It.IsAny<VehicleEntity>(), It.IsAny<CancellationToken>()))
            .Callback((VehicleEntity v, CancellationToken _) => added = v)
            .Returns(Task.CompletedTask);

        var response = await BuildService(repo).CreateAsync(Driver, Req(raw));

        Assert.That(added!.PlateNumber, Is.EqualTo(stored));
        Assert.That(response.PlateNumber, Is.EqualTo(stored));
        repo.Verify(r => r.ExistsByPlateNumberAsync(stored, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Create_DuplicateWithDifferentSpacing_GetsTheExistingConflictMessage()
    {
        var repo = new Mock<IVehicleRepository>();
        repo.Setup(r => r.ExistsByPlateNumberAsync("KA05PE3601", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await BuildService(repo).CreateAsync(Driver, Req("KA 05 PE 3601")));

        Assert.That(ex!.Message, Is.EqualTo("A vehicle with plate number 'KA05PE3601' is already registered."));
        repo.Verify(r => r.AddAsync(It.IsAny<VehicleEntity>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void Entity_Create_NormalizesThePlate()
        => Assert.That(VehicleEntity.Create(Driver, "ka-05 pe 3601", VehicleType.FourWheeler, "A", "B").PlateNumber,
            Is.EqualTo("KA05PE3601"));
}
