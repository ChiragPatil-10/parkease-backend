using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ParkEase.Gateway.API.Extensions;

/// <summary>
/// Behind a load balancer every request seems to come from the balancer, so all visitors would share one rate
/// limit. X-Forwarded-For fixes that, but anyone can send that header. It is therefore read only when
/// ForwardedHeaders:KnownProxies (addresses) or KnownNetworks (CIDR) name the machines that may set it.
/// </summary>
public static class TrustedProxies
{
    public static void UseTrustedForwardedHeaders(this WebApplication app)
    {
        if (Read(app.Configuration) is { } options)
            app.UseForwardedHeaders(options);
    }

    /// <summary>Null when no proxy is configured: the headers are then ignored.</summary>
    public static ForwardedHeadersOptions? Read(IConfiguration config)
    {
        var section  = config.GetSection("ForwardedHeaders");
        var proxies  = section.GetSection("KnownProxies").Get<string[]>() ?? [];
        var networks = section.GetSection("KnownNetworks").Get<string[]>() ?? [];
        if (proxies.Length + networks.Length == 0)
            return null;

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit     = section.GetValue("ForwardLimit", 1)
        };
        options.KnownProxies.Clear();
        options.KnownNetworks.Clear();

        foreach (var proxy in proxies)
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        foreach (var network in networks)
        {
            var parsed = System.Net.IPNetwork.Parse(network);
            options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(parsed.BaseAddress, parsed.PrefixLength));
        }
        return options;
    }
}
