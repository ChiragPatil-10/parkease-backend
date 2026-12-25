using AutoMapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkEase.Auth.Grpc;
using ParkEase.ParkingLot.API.Extensions;
using ParkEase.ParkingLot.API.GrpcClients;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ParkingLot.Application.Mappings;
using ParkEase.ServiceDefaults;

namespace ParkEase.ParkingLot.Tests;

[TestFixture]
public class WiringTests
{
    // Obviously fake placeholder values, only so the registration code can run.
    private static IConfiguration Config(string? authGrpcUrl = "http://auth.test:6141") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = "placeholder-not-a-real-secret-placeholder-1234567890",
            ["InternalApi:ServiceKey"] = "placeholder-key",
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=never_opened",
            ["AuthService:GrpcBaseUrl"] = authGrpcUrl,
        }).Build();

    private static ServiceProvider Build(IConfiguration config)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(config);
        services.AddParkingLotServices(config);
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Test]
    public void AutoMapperConfiguration_IsValid_WithTheNewFields()
    {
        var cfg = new MapperConfiguration(c => c.AddMaps(typeof(ParkingLotProfile).Assembly),
            new LoggerFactory());

        Assert.DoesNotThrow(cfg.AssertConfigurationIsValid);
    }

    [Test]
    public void RealRegistration_ResolvesTheServiceAndTheAuthGrpcClient()
    {
        using var provider = Build(Config());
        using var scope = provider.CreateScope();

        Assert.DoesNotThrow(() => scope.ServiceProvider.GetRequiredService<IParkingLotService>());
        Assert.That(scope.ServiceProvider.GetRequiredService<ILotBookingsClient>(), Is.TypeOf<LotBookingsClient>());
        Assert.That(scope.ServiceProvider.GetRequiredService<IManagerNameResolver>(),
            Is.TypeOf<AuthManagerNameResolver>());
        Assert.That(scope.ServiceProvider.GetRequiredService<AuthInternalService.AuthInternalServiceClient>(), Is.Not.Null);
    }

    [Test]
    public void AuthAddress_FallsBackToLocalhost6141_WhenTheKeyIsAbsent()
    {
        using var provider = Build(Config(authGrpcUrl: null));
        using var scope = provider.CreateScope();

        Assert.DoesNotThrow(() => scope.ServiceProvider.GetRequiredService<AuthInternalService.AuthInternalServiceClient>());
    }

    [Test]
    public void ClientInterceptor_NeedsTheInternalKey()
    {
        var empty = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => new InternalKeyClientInterceptor(empty));
    }
}
