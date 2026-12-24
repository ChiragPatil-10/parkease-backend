using Grpc.Core;
using Microsoft.Extensions.Logging;
using Moq;
using ParkEase.Auth.Grpc;
using ParkEase.ParkingLot.API.GrpcClients;

namespace ParkEase.ParkingLot.Tests;

[TestFixture]
public class AuthManagerNameResolverTests
{
    private sealed class ListLogger : ILogger<AuthManagerNameResolver>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    private static AsyncUnaryCall<UserContactMessage> Ok(GetUserContactRequest r, string name, string email = "x@example.test")
        => new(Task.FromResult(new UserContactMessage { UserId = r.UserId, Email = email, FullName = name }),
            Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private static AsyncUnaryCall<UserContactMessage> Fail(StatusCode code)
        => new(Task.FromException<UserContactMessage>(new RpcException(new Status(code, "boom"))),
            Task.FromResult(new Metadata()), () => new Status(code, "boom"), () => new Metadata(), () => { });

    private static (AuthManagerNameResolver Sut, Mock<AuthInternalService.AuthInternalServiceClient> Client, ListLogger Log)
        Build(Func<GetUserContactRequest, AsyncUnaryCall<UserContactMessage>> handler)
    {
        var client = new Mock<AuthInternalService.AuthInternalServiceClient>();
        AdminListTests.SetupCall(client, handler);
        var log = new ListLogger();
        return (new AuthManagerNameResolver(client.Object, log), client, log);
    }

    [Test]
    public async Task ResolvesNames_ByManagerId()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var (sut, _, _) = Build(r => Ok(r, r.UserId == a.ToString() ? "  Asha Rao " : "Bala Iyer"));

        var result = await sut.ResolveAsync(new[] { a, b });

        Assert.That(result[a], Is.EqualTo("Asha Rao"));
        Assert.That(result[b], Is.EqualTo("Bala Iyer"));
    }

    [Test]
    public async Task EachDistinctId_IsLookedUpExactlyOnce()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var (sut, client, _) = Build(r => Ok(r, "N"));

        var result = await sut.ResolveAsync(new[] { a, b, a, a, b });

        Assert.That(result.Keys, Is.EquivalentTo(new[] { a, b }));
        client.Verify(c => c.GetUserContactAsync(
            It.Is<GetUserContactRequest>(r => r.UserId == a.ToString()),
            It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Once);
        client.Verify(c => c.GetUserContactAsync(
            It.Is<GetUserContactRequest>(r => r.UserId == b.ToString()),
            It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task NoMoreThanFourCalls_RunAtOnce_ButTheyDoRunInParallel()
    {
        var inFlight = 0;
        var maxInFlight = 0;
        var calls = 0;
        var ids = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToList();

        var (sut, _, _) = Build(r =>
        {
            var now = Interlocked.Increment(ref inFlight);
            int seen;
            while ((seen = Volatile.Read(ref maxInFlight)) < now &&
                   Interlocked.CompareExchange(ref maxInFlight, now, seen) != seen) { }
            Interlocked.Increment(ref calls);

            var task = Task.Run(async () =>
            {
                await Task.Delay(60);
                Interlocked.Decrement(ref inFlight);
                return new UserContactMessage { UserId = r.UserId, FullName = "N" };
            });
            return new AsyncUnaryCall<UserContactMessage>(task, Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess, () => new Metadata(), () => { });
        });

        var result = await sut.ResolveAsync(ids);

        Assert.Multiple(() =>
        {
            Assert.That(result, Has.Count.EqualTo(12));
            Assert.That(calls, Is.EqualTo(12));
            Assert.That(maxInFlight, Is.LessThanOrEqualTo(AuthManagerNameResolver.MaxParallelCalls));
            Assert.That(maxInFlight, Is.GreaterThan(1), "lookups should overlap");
        });
    }

    [TestCase(StatusCode.NotFound)]
    [TestCase(StatusCode.Unavailable)]
    [TestCase(StatusCode.DeadlineExceeded)]
    [TestCase(StatusCode.Unauthenticated)]
    public async Task RpcFailure_GivesNullName_AndAWarningWithoutPersonalData(StatusCode code)
    {
        var id = Guid.NewGuid();
        var (sut, _, log) = Build(_ => Fail(code));

        var result = await sut.ResolveAsync(new[] { id });

        Assert.That(result[id], Is.Null);
        var warning = log.Entries.Single();
        Assert.That(warning.Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(warning.Message, Does.Contain(id.ToString()).And.Contain(code.ToString()));
    }

    [Test]
    public async Task OneFailure_DoesNotAffectTheOthers_AndLogsNoNameOrEmail()
    {
        var good = Guid.NewGuid();
        var bad = Guid.NewGuid();
        var (sut, _, log) = Build(r => r.UserId == bad.ToString()
            ? Fail(StatusCode.NotFound)
            : Ok(r, "Asha Rao", "asha.rao@example.test"));

        var result = await sut.ResolveAsync(new[] { good, bad });

        Assert.That(result[good], Is.EqualTo("Asha Rao"));
        Assert.That(result[bad], Is.Null);
        foreach (var entry in log.Entries)
        {
            Assert.That(entry.Message, Does.Not.Contain("Asha"));
            Assert.That(entry.Message, Does.Not.Contain("@"));
        }
    }

    [Test]
    public async Task UnexpectedException_GivesNullName()
    {
        var id = Guid.NewGuid();
        var (sut, _, log) = Build(_ => throw new InvalidOperationException("secret detail"));

        var result = await sut.ResolveAsync(new[] { id });

        Assert.That(result[id], Is.Null);
        Assert.That(log.Entries.Single().Message, Does.Not.Contain("secret detail"));
    }

    [Test]
    public async Task BlankFullName_IsNull()
    {
        var id = Guid.NewGuid();
        var (sut, _, _) = Build(r => Ok(r, "   "));

        Assert.That((await sut.ResolveAsync(new[] { id }))[id], Is.Null);
    }

    [Test]
    public async Task EmptyInput_MakesNoCalls()
    {
        var (sut, client, _) = Build(r => Ok(r, "N"));

        var result = await sut.ResolveAsync(Array.Empty<Guid>());

        Assert.That(result, Is.Empty);
        client.Verify(c => c.GetUserContactAsync(
            It.IsAny<GetUserContactRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public void CallerCancellation_IsNotSwallowed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var (sut, _, _) = Build(r => Ok(r, "N"));

        Assert.CatchAsync<OperationCanceledException>(() => sut.ResolveAsync(new[] { Guid.NewGuid() }, cts.Token));
    }

    [Test]
    public async Task EveryCall_CarriesADeadline()
    {
        DateTime? deadline = null;
        var client = new Mock<AuthInternalService.AuthInternalServiceClient>();
        client.Setup(c => c.GetUserContactAsync(
                It.IsAny<GetUserContactRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((GetUserContactRequest r, Metadata? _, DateTime? d, CancellationToken _) =>
            {
                deadline = d;
                return Ok(r, "N");
            });
        var sut = new AuthManagerNameResolver(client.Object, new ListLogger());

        await sut.ResolveAsync(new[] { Guid.NewGuid() });

        Assert.That(deadline, Is.Not.Null);
        Assert.That(deadline!.Value, Is.GreaterThan(DateTime.UtcNow).And.LessThanOrEqualTo(DateTime.UtcNow.AddSeconds(10)));
    }
}
