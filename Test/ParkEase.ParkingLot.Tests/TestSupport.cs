using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ParkingLot.Application.Mappings;
using ParkEase.ParkingLot.Application.Services;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Domain.Events;
using ParkEase.ParkingLot.Infrastructure.Data;
using ParkEase.ParkingLot.Infrastructure.Data.Repositories;

namespace ParkEase.ParkingLot.Tests;

internal sealed class RecordingEvents : IEventPublisher
{
    public List<IDomainEvent> Published { get; } = new();

    public Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
    {
        Published.Add(domainEvent);
        return Task.CompletedTask;
    }
}

internal sealed class FakeGeocoder : INominatimService
{
    /// <summary>False: the map service knows no such address.</summary>
    public bool Finds { get; set; } = true;

    public Task<GeocodeResult?> GeocodeAsync(string address, CancellationToken ct = default)
        => Task.FromResult(Finds ? new GeocodeResult(12.97, 77.59, address) : null);
}

internal sealed class FakeNames : IManagerNameResolver
{
    public Dictionary<Guid, string?> Names { get; } = new();
    public List<List<Guid>> Calls { get; } = new();

    public Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(
        IEnumerable<Guid> managerIds, CancellationToken ct = default)
    {
        Calls.Add(managerIds.ToList());
        return Task.FromResult<IReadOnlyDictionary<Guid, string?>>(Names);
    }
}

internal sealed class FakeBookings : ILotBookingsClient
{
    public int Active { get; set; }
    public Exception? Failure { get; set; }

    public Task<int> CountActiveAsync(Guid lotId, CancellationToken ct = default) =>
        Failure is null ? Task.FromResult(Active) : Task.FromException<int>(Failure);
}

/// <summary>The real service over the real repository on an EF in-memory database.</summary>
internal sealed class Harness : IDisposable
{
    public ParkingLotDbContext Db { get; }
    public ParkingLotRepository Repo { get; }
    public RecordingEvents Events { get; } = new();
    public FakeNames Names { get; } = new();
    public FakeBookings Bookings { get; } = new();
    public FakeGeocoder Geocoder { get; } = new();
    public ParkingLotService Service { get; }

    public Harness()
    {
        Db = new ParkingLotDbContext(new DbContextOptionsBuilder<ParkingLotDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Repo = new ParkingLotRepository(Db);

        var mapper = new MapperConfiguration(c => c.AddMaps(typeof(ParkingLotProfile).Assembly),
            NullLoggerFactory.Instance).CreateMapper();

        Service = new ParkingLotService(
            Repo, Geocoder, Mock.Of<IDistributedCache>(), Events, mapper, Names, Bookings,
            NullLogger<ParkingLotService>.Instance);
    }

    public static CreateLotRequest NewLotRequest(string name = "Central Lot") => new(
        name, "123 MG Road, Bangalore, India", "Bangalore", 20, 10m, 50m,
        new TimeOnly(6, 0), new TimeOnly(22, 0), "desc");

    public static UpdateLotRequest NewUpdate(string name = "Renamed Lot") => new(
        name, "123 MG Road, Bangalore, India", "Bangalore", 20, 10m, 50m,
        new TimeOnly(6, 0), new TimeOnly(22, 0), "desc");

    /// <summary>A lot saved straight into the database (never auto-approved).</summary>
    public async Task<ParkingLotEntity> SeedPendingAsync(Guid? managerId = null, string name = "Seeded Lot")
    {
        var lot = ParkingLotEntity.Create(name, "123 MG Road, Bangalore", "Bangalore", 12.97, 77.59,
            10, 10m, 20m, new TimeOnly(6, 0), new TimeOnly(22, 0), managerId ?? Guid.NewGuid());
        lot.SetSpotCounts(10, 10);
        await Repo.AddAsync(lot);
        return lot;
    }

    public void Dispose() => Db.Dispose();
}
