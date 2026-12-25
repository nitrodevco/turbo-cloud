using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Turbo.Main.Configuration;
using Turbo.Main.Extensions;
using Xunit;

namespace Turbo.Tests.Networking;

public sealed class OrleansEndpointTests
{
    // Installed on a bare server 2026-12-25: both ports answered on every address it had, and a
    // gateway takes a call to any grain from whoever reaches it.
    [Fact]
    public void ConfiguredPortsAreListenedOnAtThisMachineOnly()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Turbo:Orleans:SiloAddress"] = "127.0.0.1",
                ["Turbo:Orleans:SiloPort"] = "12111",
                ["Turbo:Orleans:GatewayPort"] = "3200",
            }
        );
        builder.AddOrleans();
        using var host = builder.Build();
        var endpoints = host.Services.GetRequiredService<IOptions<EndpointOptions>>().Value;
        Assert.Equal(12111, endpoints.SiloPort);
        Assert.Equal(3200, endpoints.GatewayPort);
        // With no address of its own to listen at, each listens at the one it advertises.
        Assert.Null(endpoints.SiloListeningEndpoint);
        Assert.Null(endpoints.GatewayListeningEndpoint);
        Assert.Equal(IPAddress.Loopback, endpoints.AdvertisedIPAddress);
    }

    // Installed from nothing 2026-10-29: the gateway's default, 3000, is the port the client's dev
    // server takes (nitro-next's docs/development.md), so the silo refused to start beside it.
    [Fact]
    public void TheDefaultGatewayPortIsNotTheClientsDevServerPort()
    {
        var config = new OrleansConfig();

        Assert.NotEqual(3000, config.GatewayPort);
        Assert.Equal(30001, config.GatewayPort);

        var builder = Host.CreateApplicationBuilder();
        builder.AddOrleans();
        using var host = builder.Build();
        var endpoints = host.Services.GetRequiredService<IOptions<EndpointOptions>>().Value;
        Assert.Equal(config.GatewayPort, endpoints.GatewayPort);
    }
}
