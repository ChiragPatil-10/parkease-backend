using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using System.Net;

namespace ParkEase.ServiceDefaults;

/// <summary>
/// The addresses a service listens on, from configuration:
///   Endpoints:Host      "localhost" (default), "*" for every network interface, or an IP address
///   Endpoints:RestPort  HTTP/1.1, the REST controllers
///   Endpoints:GrpcPort  HTTP/2 without TLS, internal gRPC
/// REST and gRPC need separate ports: without TLS, Kestrel cannot offer both HTTP versions on one.
/// As environment variables: Endpoints__Host, Endpoints__RestPort, Endpoints__GrpcPort.
/// </summary>
public static class ServiceEndpoints
{
    public static WebApplicationBuilder UseServiceEndpoints(this WebApplicationBuilder builder, int restPort, int grpcPort)
    {
        var section = builder.Configuration.GetSection("Endpoints");
        var host = section["Host"];
        restPort = section.GetValue("RestPort", restPort);
        grpcPort = section.GetValue("GrpcPort", grpcPort);

        builder.WebHost.ConfigureKestrel(options =>
        {
            Listen(options, host, restPort, HttpProtocols.Http1);
            Listen(options, host, grpcPort, HttpProtocols.Http2);
        });
        return builder;
    }

    internal static void Listen(KestrelServerOptions options, string? host, int port, HttpProtocols protocols)
    {
        void Configure(ListenOptions listen) => listen.Protocols = protocols;

        if (string.IsNullOrWhiteSpace(host) || host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            options.ListenLocalhost(port, Configure);
        else if (host is "*" or "+")
            options.ListenAnyIP(port, Configure);
        else if (IPAddress.TryParse(host, out var address))
            options.Listen(address, port, Configure);
        else
            throw new InvalidOperationException($"Endpoints:Host '{host}' must be 'localhost', '*' or an IP address.");
    }
}
