using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ParkEase.ServiceDefaults;

namespace ParkEase.Correctness.Tests;

[TestFixture]
public class ServiceDefaultsTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    private static CallOptions OptionsAfterInterceptor(CallOptions options, params (string, string)[] extra)
    {
        var config = Config(extra.Append((InternalKey.ConfigKey, "k")).ToArray());
        var marshaller = Marshallers.Create(_ => Array.Empty<byte>(), _ => "");
        var method = new Method<string, string>(MethodType.Unary, "s", "m", marshaller, marshaller);

        CallOptions seen = default;
        new InternalKeyClientInterceptor(config).BlockingUnaryCall("",
            new ClientInterceptorContext<string, string>(method, null, options),
            (_, context) => { seen = context.Options; return ""; });
        return seen;
    }

    [Test]
    public void InternalCalls_WithoutADeadline_GetOne()
    {
        var seen = OptionsAfterInterceptor(new CallOptions());

        Assert.That(seen.Deadline, Is.EqualTo(DateTime.UtcNow.AddSeconds(5)).Within(TimeSpan.FromSeconds(2)));
        Assert.That(seen.Headers!.GetValue(InternalKey.Header), Is.EqualTo("k"));
    }

    [Test]
    public void InternalCalls_KeepTheirOwnDeadline()
    {
        var own = DateTime.UtcNow.AddSeconds(42);
        Assert.That(OptionsAfterInterceptor(new CallOptions(deadline: own)).Deadline, Is.EqualTo(own));
    }

    [TestCase("secret", "secret", true)]
    [TestCase("secret", "Secret", false)]
    [TestCase("secret", "", false)]
    [TestCase("secret", null, false)]
    [TestCase("", "", false)]
    [TestCase(null, null, false)]
    public void InternalKey_Matches(string? expected, string? provided, bool result)
        => Assert.That(InternalKey.Matches(expected, provided), Is.EqualTo(result));

    [Test]
    public void ConnectionString_GetsAPoolLimit_UnlessItHasOne()
    {
        const string key = "ConnectionStrings:DefaultConnection";

        static int Pool(IConfiguration c) => new NpgsqlConnectionStringBuilder(ServiceDatabase.ConnectionString(c)).MaxPoolSize;

        Assert.Multiple(() =>
        {
            Assert.That(Pool(Config((key, "Host=h;Database=d"))), Is.EqualTo(ServiceDatabase.DefaultMaxPoolSize));
            Assert.That(Pool(Config((key, "Host=h;Database=d"), ("Database:MaxPoolSize", "30"))), Is.EqualTo(30));
            Assert.That(Pool(Config((key, "Host=h;Database=d;Maximum Pool Size=50"))), Is.EqualTo(50));
            Assert.Throws<InvalidOperationException>(() => ServiceDatabase.ConnectionString(Config()));
        });
    }
}
