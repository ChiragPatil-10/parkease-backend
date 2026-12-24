using System.Text.Json;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Auth.Grpc;
using ParkEase.ParkingLot.API.GrpcClients;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Domain.Enums;

namespace ParkEase.ParkingLot.Tests;

[TestFixture]
public class AdminListTests
{
    private Harness _h = null!;

    [SetUp] public void SetUp() => _h = new Harness();
    [TearDown] public void TearDown() => _h.Dispose();

    // ── pending list ─────────────────────────────────────────────────────────

    [Test]
    public async Task Pending_ExcludesRejectedAndApproved_OldestFirst()
    {
        var older = await _h.SeedPendingAsync(name: "Older");
        await Task.Delay(5);
        var rejected = await _h.SeedPendingAsync(name: "Rejected");
        await Task.Delay(5);
        var newer = await _h.SeedPendingAsync(name: "Newer");
        await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest("Approved"));
        await _h.Service.RejectAsync(rejected.LotId, new RejectLotRequest("no"));

        var result = (await _h.Service.GetPendingAsync()).ToList();

        Assert.That(result.Select(r => r.LotId), Is.EqualTo(new[] { older.LotId, newer.LotId }));
        Assert.That(result.Select(r => r.ApprovalStatus), Is.All.EqualTo("Pending"));
    }

    [Test]
    public async Task Pending_ResubmittedLotComesBack()
    {
        var lot = await _h.SeedPendingAsync();
        await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("fix"));
        Assert.That(await _h.Service.GetPendingAsync(), Is.Empty);

        await _h.Service.UpdateAsync(lot.LotId, lot.ManagerId, Harness.NewUpdate());

        Assert.That((await _h.Service.GetPendingAsync()).Select(l => l.LotId), Is.EqualTo(new[] { lot.LotId }));
    }

    // ── manager names: admin endpoints ───────────────────────────────────────

    [Test]
    public async Task Pending_FillsManagerName()
    {
        var managerA = Guid.NewGuid();
        var managerB = Guid.NewGuid();
        await _h.SeedPendingAsync(managerA, "A1");
        await _h.SeedPendingAsync(managerB, "B1");
        _h.Names.Names[managerA] = "Asha Rao";
        _h.Names.Names[managerB] = "Bala Iyer";

        var result = (await _h.Service.GetPendingAsync()).ToDictionary(l => l.ManagerId);

        Assert.That(result[managerA].ManagerName, Is.EqualTo("Asha Rao"));
        Assert.That(result[managerB].ManagerName, Is.EqualTo("Bala Iyer"));
    }

    [Test]
    public async Task All_FillsManagerName_AndKeepsPagingFields()
    {
        var manager = Guid.NewGuid();
        await _h.SeedPendingAsync(manager);
        _h.Names.Names[manager] = "Asha Rao";

        var page = await _h.Service.GetAllAsync(1, 10);

        Assert.That(page.Items.Single().ManagerName, Is.EqualTo("Asha Rao"));
        Assert.That((page.TotalCount, page.Page, page.PageSize, page.TotalPages), Is.EqualTo((1, 1, 10, 1)));
    }

    [Test]
    public async Task UnresolvedManager_GetsNullName_ButTheListStillReturns()
    {
        var known = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        await _h.SeedPendingAsync(known, "Known");
        await _h.SeedPendingAsync(unknown, "Unknown");
        _h.Names.Names[known] = "Asha Rao";
        _h.Names.Names[unknown] = null;

        var result = (await _h.Service.GetAllAsync(1, 10)).Items.ToDictionary(l => l.Name);

        Assert.That(result["Known"].ManagerName, Is.EqualTo("Asha Rao"));
        Assert.That(result["Unknown"].ManagerName, Is.Null);
        Assert.That(result, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task AuthDown_RealResolver_ListStillReturnsWithNullNames()
    {
        await _h.SeedPendingAsync();
        var client = new Mock<AuthInternalService.AuthInternalServiceClient>();
        SetupCall(client, _ => throw new RpcException(new Status(StatusCode.Unavailable, "down")));
        var resolver = new AuthManagerNameResolver(client.Object, NullLogger<AuthManagerNameResolver>.Instance);
        var service = ServiceWith(resolver);

        var result = (await service.GetPendingAsync()).ToList();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].ManagerName, Is.Null);
    }

    [Test]
    public async Task DistinctManagers_AreLookedUpOnce_EachListCall()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await _h.SeedPendingAsync(a, "A1");
        await _h.SeedPendingAsync(a, "A2");
        await _h.SeedPendingAsync(a, "A3");
        await _h.SeedPendingAsync(b, "B1");

        await _h.Service.GetAllAsync(1, 10);

        var call = _h.Names.Calls.Single();
        Assert.That(call, Is.EquivalentTo(new[] { a, b }));
        Assert.That(call, Is.Unique);
    }

    [Test]
    public async Task EmptyList_DoesNotCallAuth()
    {
        await _h.Service.GetPendingAsync();
        await _h.Service.GetAllAsync(1, 10);

        Assert.That(_h.Names.Calls, Is.Empty);
    }

    // ── manager names: never on non-admin endpoints ──────────────────────────

    [Test]
    public async Task NonAdminEndpoints_NeverCarryManagerName_AndNeverCallAuth()
    {
        var manager = Guid.NewGuid();
        _h.Names.Names[manager] = "Asha Rao";
        var created = await _h.Service.CreateAsync(manager, Harness.NewLotRequest());

        var byId = await _h.Service.GetByIdAsync(created.LotId);
        var byManager = (await _h.Service.GetByManagerAsync(manager)).ToList();
        var search = (await _h.Service.SearchByCityAsync(new SearchLotsRequest("bangalore"))).Items.ToList();
        var updated = await _h.Service.UpdateAsync(created.LotId, manager, Harness.NewUpdate());
        var toggled = await _h.Service.ToggleOpenAsync(created.LotId, manager);

        Assert.Multiple(() =>
        {
            Assert.That(created.ManagerName, Is.Null);
            Assert.That(byId.ManagerName, Is.Null);
            Assert.That(byManager, Has.Count.EqualTo(1));
            Assert.That(byManager[0].ManagerName, Is.Null);
            Assert.That(search, Has.Count.EqualTo(1));
            Assert.That(search[0].ManagerName, Is.Null);
            Assert.That(updated.ManagerName, Is.Null);
            Assert.That(toggled.ManagerName, Is.Null);
            Assert.That(_h.Names.Calls, Is.Empty);
        });
    }

    [Test]
    public async Task ApproveAndReject_Responses_HaveNoManagerName()
    {
        var manager = Guid.NewGuid();
        _h.Names.Names[manager] = "Asha Rao";
        var a = await _h.SeedPendingAsync(manager, "A");
        var r = await _h.SeedPendingAsync(manager, "R");

        var approved = await _h.Service.ApproveAsync(a.LotId, new ApproveLotRequest());
        var rejected = await _h.Service.RejectAsync(r.LotId, new RejectLotRequest());

        Assert.That(approved.ManagerName, Is.Null);
        Assert.That(rejected.ManagerName, Is.Null);
    }

    [Test]
    public void NearbyResponse_HasNoManagerFields()
        => Assert.That(typeof(NearbyLotResponse).GetProperties().Select(p => p.Name),
            Has.None.Contains("Manager"));

    [Test]
    public async Task Json_UsesCamelCase_ApprovalStatusIsAString_ManagerNameIsNullWhenAbsent()
    {
        var lot = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(lot, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.That(doc.RootElement.GetProperty("approvalStatus").GetString(), Is.EqualTo("Approved"));
        Assert.That(doc.RootElement.GetProperty("managerName").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(doc.RootElement.GetProperty("isApproved").GetBoolean(), Is.True);
    }

    // ── paging clamp on /all ─────────────────────────────────────────────────

    [TestCase(0, 10, 1, 10)]
    [TestCase(-3, 10, 1, 10)]
    [TestCase(2, 0, 2, 1)]
    [TestCase(2, -5, 2, 1)]
    [TestCase(1, 51, 1, 50)]
    [TestCase(1, 100000, 1, 50)]
    [TestCase(3, 50, 3, 50)]
    [TestCase(1, 1, 1, 1)]
    public async Task All_ClampsPageAndPageSize(int page, int pageSize, int expectedPage, int expectedSize)
    {
        var result = await _h.Service.GetAllAsync(page, pageSize);

        Assert.That((result.Page, result.PageSize), Is.EqualTo((expectedPage, expectedSize)));
    }

    [Test]
    public async Task All_TotalPagesIsComputedAfterClamping_AndDoesNotDivideByZero()
    {
        for (var i = 0; i < 120; i++)
            _h.Db.ParkingLots.Add(ParkingLotEntity.Create($"Lot {i}", "123 MG Road, Bangalore", "Bangalore",
                1, 1, 5, 1m, 2m, new TimeOnly(6, 0), new TimeOnly(22, 0), Guid.NewGuid()));
        await _h.Db.SaveChangesAsync();

        var tooBig = await _h.Service.GetAllAsync(1, 1000);   // -> 50 -> 3 pages, not 1
        var zero = await _h.Service.GetAllAsync(1, 0);         // -> 1  -> 120 pages, no exception
        var secondPage = await _h.Service.GetAllAsync(2, 50);

        Assert.Multiple(() =>
        {
            Assert.That(tooBig.PageSize, Is.EqualTo(50));
            Assert.That(tooBig.TotalPages, Is.EqualTo(3));
            Assert.That(tooBig.Items.Count(), Is.EqualTo(50));
            Assert.That(zero.TotalPages, Is.EqualTo(120));
            Assert.That(zero.Items.Count(), Is.EqualTo(1));
            Assert.That(secondPage.Items.Count(), Is.EqualTo(50));
            Assert.That(secondPage.TotalCount, Is.EqualTo(120));
        });
    }

    [Test]
    public async Task All_DefaultPageSizeOf10_IsUnchanged()
    {
        for (var i = 0; i < 25; i++)
            await _h.SeedPendingAsync(name: $"L{i}");

        var result = await _h.Service.GetAllAsync(1, 10);

        Assert.That((result.PageSize, result.TotalPages, result.Items.Count()), Is.EqualTo((10, 3, 10)));
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private Application.Services.ParkingLotService ServiceWith(Application.Interfaces.IManagerNameResolver resolver)
        => new(_h.Repo, new FakeGeocoder(), Mock.Of<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(),
            _h.Events,
            new AutoMapper.MapperConfiguration(
                c => c.AddMaps(typeof(Application.Mappings.ParkingLotProfile).Assembly),
                NullLoggerFactory.Instance).CreateMapper(),
            resolver, _h.Bookings, NullLogger<Application.Services.ParkingLotService>.Instance);

    internal static void SetupCall(
        Mock<AuthInternalService.AuthInternalServiceClient> client,
        Func<GetUserContactRequest, AsyncUnaryCall<UserContactMessage>> handler)
        => client.Setup(c => c.GetUserContactAsync(
                It.IsAny<GetUserContactRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((GetUserContactRequest r, Metadata? _, DateTime? _, CancellationToken _) => handler(r));
}
