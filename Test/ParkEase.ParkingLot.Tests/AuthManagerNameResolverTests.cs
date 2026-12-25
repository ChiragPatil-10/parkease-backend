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

    private readonly List<GetUserContactsRequest> _calls = [];
    private readonly Dictionary<Guid, string> _users = [];
    private readonly Guid _asha = Guid.NewGuid(), _bala = Guid.NewGuid();
    private Mock<AuthInternalService.AuthInternalServiceClient> _client = null!;
    private ListLogger _log = null!;
    private AuthManagerNameResolver _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _calls.Clear();
        _users.Clear();
        _users[_asha] = "  Asha Rao ";
        _users[_bala] = "Bala Iyer";
        _client = new Mock<AuthInternalService.AuthInternalServiceClient>();
        AdminListTests.SetupCall(_client, Answer);
        _log = new ListLogger();
        _sut = new AuthManagerNameResolver(_client.Object, _log);
    }

    private AsyncUnaryCall<UserContactsMessage> Answer(GetUserContactsRequest request)
    {
        _calls.Add(request);
        var message = new UserContactsMessage();
        message.Users.AddRange(request.UserIds.Where(id => _users.ContainsKey(Guid.Parse(id))).Select(id =>
            new UserContactMessage { UserId = id, Email = "x@example.test", FullName = _users[Guid.Parse(id)] }));
        return Call(Task.FromResult(message));
    }

    private static AsyncUnaryCall<UserContactsMessage> Call(Task<UserContactsMessage> result) =>
        new(result, Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    [Test]
    public async Task ResolvesAllNames_WithOneCall_AndEachIdOnce()
    {
        var unknown = Guid.NewGuid();

        var result = await _sut.ResolveAsync(new[] { _asha, _bala, _asha, unknown });

        Assert.Multiple(() =>
        {
            Assert.That(result[_asha], Is.EqualTo("Asha Rao"));
            Assert.That(result[_bala], Is.EqualTo("Bala Iyer"));
            Assert.That(result[unknown], Is.Null);
            Assert.That(_calls.Single().UserIds, Has.Count.EqualTo(3).And.Unique);
        });
    }

    [Test]
    public async Task MoreThanTheLimit_IsSentInParts()
    {
        await _sut.ResolveAsync(Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()));

        Assert.That(_calls.Select(c => c.UserIds.Count), Is.EqualTo(new[] { 100, 100, 50 }));
    }

    [TestCase(StatusCode.Unavailable)]
    [TestCase(StatusCode.DeadlineExceeded)]
    [TestCase(StatusCode.Unauthenticated)]
    [TestCase(StatusCode.Unimplemented)] // an older Auth during a deployment
    public async Task RpcFailure_GivesNullNames_AndAWarning(StatusCode code)
    {
        AdminListTests.SetupCall(_client, _ =>
            Call(Task.FromException<UserContactsMessage>(new RpcException(new Status(code, "secret detail")))));

        var result = await _sut.ResolveAsync(new[] { _asha });

        Assert.That(result[_asha], Is.Null);
        var warning = _log.Entries.Single();
        Assert.That(warning.Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(warning.Message, Does.Contain(code.ToString()).And.Not.Contain("secret detail"));
    }

    [Test]
    public async Task UnexpectedException_GivesNullName()
    {
        AdminListTests.SetupCall(_client, _ => throw new InvalidOperationException("secret detail"));

        Assert.That((await _sut.ResolveAsync(new[] { _asha }))[_asha], Is.Null);
        Assert.That(_log.Entries.Single().Message, Does.Not.Contain("secret detail"));
    }

    [Test]
    public async Task BlankFullName_IsNull()
    {
        _users[_asha] = "   ";
        Assert.That((await _sut.ResolveAsync(new[] { _asha }))[_asha], Is.Null);
    }

    [Test]
    public async Task EmptyInput_MakesNoCalls()
    {
        Assert.That(await _sut.ResolveAsync(Array.Empty<Guid>()), Is.Empty);
        Assert.That(_calls, Is.Empty);
    }

    [Test]
    public void CallerCancellation_IsNotSwallowed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        AdminListTests.SetupCall(_client, _ => Call(Task.FromCanceled<UserContactsMessage>(cts.Token)));

        Assert.CatchAsync<OperationCanceledException>(() => _sut.ResolveAsync(new[] { _asha }, cts.Token));
    }

    [Test]
    public async Task TheCall_CarriesADeadline()
    {
        await _sut.ResolveAsync(new[] { _asha });

        _client.Verify(c => c.GetUserContactsAsync(It.IsAny<GetUserContactsRequest>(), It.IsAny<Metadata>(),
            It.Is<DateTime?>(d => d > DateTime.UtcNow && d <= DateTime.UtcNow.AddSeconds(10)), It.IsAny<CancellationToken>()));
    }
}
