using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ParkEase.ServiceDefaults;

/// <summary>
/// The RabbitMQ connection, from RabbitMq:Host, Port, VirtualHost, Username, Password and UseTls.
/// "guest" is only a fallback for a plain local broker. RabbitMQ itself refuses that account from other machines.
/// </summary>
public static class ServiceBroker
{
    public static void UseServiceHost(this IRabbitMqBusFactoryConfigurator bus, IConfiguration config)
    {
        var section = config.GetSection("RabbitMq");
        var tls = section.GetValue("UseTls", false);

        bus.Host(
            section["Host"] ?? "localhost",
            section.GetValue<ushort>("Port", tls ? (ushort)5671 : (ushort)5672),
            section["VirtualHost"] ?? "/",
            host =>
            {
                host.Username(section["Username"] ?? "guest");
                host.Password(section["Password"] ?? "guest");
                if (tls)
                    host.UseSsl(ssl => ssl.ServerName = section["Host"]);
            });
    }

    /// <summary>A broker that is away is reported, but it does not take the service out of the Gateway.</summary>
    public static void ReportBrokerAsDegraded(this IBusRegistrationConfigurator bus)
        => bus.ConfigureHealthCheckOptions(options => options.MinimalFailureStatus = HealthStatus.Degraded);
}
