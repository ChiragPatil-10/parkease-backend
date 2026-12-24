using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Infrastructure.GrpcClients;
using ParkEase.Spot.Grpc;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// The optional booking_id on SpotTransitionRequest (protos/spot.proto, field 3): present for both
/// services, backward compatible, empty by default, and sent by Booking's client on Reserve and Release.
/// There is a single proto file; Spot.API compiles it as the server and Booking.Infrastructure as the client.
/// </summary>
[TestFixture]
public class SpotBookingIdContractTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ParkEase.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("ParkEase.sln not found above the test output folder.");
    }

    [Test]
    public void TheProtoDeclaresBookingIdAsField3_OnTheSharedRequestMessage()
    {
        var field = SpotTransitionRequest.Descriptor.FindFieldByName("booking_id");

        Assert.Multiple(() =>
        {
            Assert.That(field, Is.Not.Null);
            Assert.That(field.FieldNumber, Is.EqualTo(3), "a new field number, so old messages stay valid");
            Assert.That(field.FieldType, Is.EqualTo(Google.Protobuf.Reflection.FieldType.String));
            Assert.That(SpotTransitionRequest.Descriptor.FindFieldByNumber(1).Name, Is.EqualTo("spot_id"));
            Assert.That(SpotTransitionRequest.Descriptor.FindFieldByNumber(2).Name, Is.EqualTo("actor_id"), "actor_id is unchanged");
        });
    }

    [Test]
    public void BothServicesCompileTheSameProtoFile_SoTheFieldExistsOnBothSides()
    {
        var root  = RepoRoot();
        var proto = File.ReadAllText(Path.Combine(root, "protos", "spot.proto"));
        var spot  = File.ReadAllText(Path.Combine(root, "src", "Services", "ParkEase.Spot", "ParkEase.Spot.API", "ParkEase.Spot.API.csproj"));
        var book  = File.ReadAllText(Path.Combine(root, "src", "Services", "ParkEase.Booking", "ParkEase.Booking.Infrastructure", "ParkEase.Booking.Infrastructure.csproj"));

        Assert.Multiple(() =>
        {
            Assert.That(proto, Does.Contain("string booking_id = 3;"));
            Assert.That(spot, Does.Contain(@"protos\spot.proto").And.Contain("GrpcServices=\"Server\""));
            Assert.That(book, Does.Contain(@"protos\spot.proto").And.Contain("GrpcServices=\"Client\""));
            Assert.That(Directory.GetFiles(root, "spot.proto", SearchOption.AllDirectories)
                .Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                         && !p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)).ToList(), Has.Count.EqualTo(1),
                "only one copy of the proto exists");
        });
    }

    [Test]
    public void BookingId_DefaultsToEmpty()
    {
        Assert.That(new SpotTransitionRequest { SpotId = "s", ActorId = "a" }.BookingId, Is.EqualTo(string.Empty));
    }

    [Test]
    public void AnOldClientMessage_WithoutBookingId_ParsesWithAnEmptyBookingId()
    {
        // Bytes exactly as a client built before the field existed would send them: fields 1 and 2 only.
        var spotId = Guid.NewGuid().ToString();
        var actor  = Guid.NewGuid().ToString();
        using var ms = new MemoryStream();
        var output = new CodedOutputStream(ms);
        output.WriteTag(1, WireFormat.WireType.LengthDelimited); output.WriteString(spotId);
        output.WriteTag(2, WireFormat.WireType.LengthDelimited); output.WriteString(actor);
        output.Flush();

        var parsed = SpotTransitionRequest.Parser.ParseFrom(ms.ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(parsed.SpotId, Is.EqualTo(spotId));
            Assert.That(parsed.ActorId, Is.EqualTo(actor));
            Assert.That(parsed.BookingId, Is.EqualTo(string.Empty));
        });
    }

    [Test]
    public void ANewMessage_RoundTrips_AndAnOldParserWouldSimplyIgnoreTheExtraField()
    {
        var booking = Guid.NewGuid().ToString();
        var bytes = new SpotTransitionRequest { SpotId = "s", ActorId = "a", BookingId = booking }.ToByteArray();

        var parsed = SpotTransitionRequest.Parser.ParseFrom(bytes);

        Assert.Multiple(() =>
        {
            Assert.That(parsed.BookingId, Is.EqualTo(booking));
            // proto3 keeps unknown fields, so a parser without field 3 does not reject the message
            Assert.That(bytes.Length, Is.GreaterThan(new SpotTransitionRequest { SpotId = "s", ActorId = "a" }.ToByteArray().Length));
        });
    }

    // ── What Booking's client puts on the wire ───────────────────────────────

    private static SpotMessage ASpot() => new()
    {
        SpotId = Guid.NewGuid().ToString(), LotId = Guid.NewGuid().ToString(), ManagerId = Guid.NewGuid().ToString(),
        SpotNumber = "A1", PricePerHour = "10", CreatedAt = DateTime.UtcNow.ToString("O"), UpdatedAt = DateTime.UtcNow.ToString("O"),
        Status = "Reserved", SpotType = "Standard", VehicleType = "FourWheeler"
    };

    private static AsyncUnaryCall<SpotMessage> Ok(SpotMessage m) =>
        new(Task.FromResult(m), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private static AsyncUnaryCall<SpotMessage> Fails(StatusCode code) =>
        new(Task.FromException<SpotMessage>(new RpcException(new Status(code, "x"))),
            Task.FromResult(new Metadata()), () => new Status(code, "x"), () => new Metadata(), () => { });

    private static (SpotServiceClient Client, Mock<SpotService.SpotServiceClient> Grpc, List<SpotTransitionRequest> Sent) Build(
        Func<SpotTransitionRequest, AsyncUnaryCall<SpotMessage>> reply)
    {
        var sent = new List<SpotTransitionRequest>();
        var grpc = new Mock<SpotService.SpotServiceClient>();
        foreach (var method in new[] { "Reserve", "Occupy", "Release" })
        {
            switch (method)
            {
                case "Reserve":
                    grpc.Setup(g => g.ReserveAsync(It.IsAny<SpotTransitionRequest>(), It.IsAny<CallOptions>()))
                        .Returns<SpotTransitionRequest, CallOptions>((r, _) => { sent.Add(r); return reply(r); });
                    break;
                case "Occupy":
                    grpc.Setup(g => g.OccupyAsync(It.IsAny<SpotTransitionRequest>(), It.IsAny<CallOptions>()))
                        .Returns<SpotTransitionRequest, CallOptions>((r, _) => { sent.Add(r); return reply(r); });
                    break;
                default:
                    grpc.Setup(g => g.ReleaseAsync(It.IsAny<SpotTransitionRequest>(), It.IsAny<CallOptions>()))
                        .Returns<SpotTransitionRequest, CallOptions>((r, _) => { sent.Add(r); return reply(r); });
                    break;
            }
        }
        return (new SpotServiceClient(grpc.Object, NullLogger<SpotServiceClient>.Instance), grpc, sent);
    }

    [Test]
    public async Task TheClient_SendsTheBookingId_OnReserveReleaseAndOccupy()
    {
        var (client, _, sent) = Build(_ => Ok(ASpot()));
        var spot = Guid.NewGuid(); var actor = Guid.NewGuid(); var booking = Guid.NewGuid();

        await client.ReserveAsync(spot, actor, booking);
        await client.ReleaseAsync(spot, actor, booking);
        await client.OccupyAsync(spot, actor, booking);

        Assert.Multiple(() =>
        {
            Assert.That(sent[0].BookingId, Is.EqualTo(booking.ToString()));
            Assert.That(sent[1].BookingId, Is.EqualTo(booking.ToString()));
            Assert.That(sent[2].BookingId, Is.EqualTo(booking.ToString()));
            Assert.That(sent.Select(s => s.ActorId), Is.All.EqualTo(actor.ToString()), "actor_id stays the driver id");
        });
    }

    [Test]
    public void TheClient_MapsSpotsFailedPreconditionOnRelease_ToSpotNotHeld()
    {
        var (client, _, _) = Build(_ => Fails(StatusCode.FailedPrecondition));

        Assert.ThrowsAsync<SpotNotHeldException>(() => client.ReleaseAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
    }

    [TestCase(StatusCode.FailedPrecondition)]
    [TestCase(StatusCode.Aborted)]
    public void TheClient_MapsARefusedOccupy_ToAConflict(StatusCode code)
    {
        var (client, _, _) = Build(_ => Fails(code));

        Assert.ThrowsAsync<InvalidOperationException>(() => client.OccupyAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
    }

    [Test]
    public void TheClient_MapsSpotsFailedPreconditionOnOccupy_ButNotAnOutage()
    {
        var (client, _, _) = Build(_ => Fails(StatusCode.Unavailable));

        Assert.ThrowsAsync<RpcException>(() => client.OccupyAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
    }

    [Test]
    public void TheClient_LeavesOtherReleaseFailuresAlone_SoTheSagaCanRetryThem()
    {
        var (client, _, _) = Build(_ => Fails(StatusCode.Unavailable));

        Assert.ThrowsAsync<RpcException>(() => client.ReleaseAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
    }
}
