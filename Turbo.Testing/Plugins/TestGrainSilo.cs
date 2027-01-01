using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Orleans;
using Orleans.Hosting;
using Turbo.Plugins.Grains;

namespace Turbo.Testing;

/// <summary>
/// The Orleans silo one plugin's grains run in, in this process: a server registers them with its
/// own as it starts, and a test hotel has none until a plugin with grains is loaded. A call to a
/// grain of the hotel's from one of them goes to the hotel's stand-ins.
/// </summary>
internal sealed class TestGrainSilo : IAsyncDisposable
{
    private readonly IHost _host;

    private TestGrainSilo(PluginGrains plugin, IHost host)
    {
        Plugin = plugin;
        _host = host;
        Grains = host.Services.GetRequiredKeyedService<IGrainFactory>(typeof(TestGrainSilo));
    }

    public PluginGrains Plugin { get; }

    /// <summary>The silo's own grain factory.</summary>
    public IGrainFactory Grains { get; }

    public static async Task<TestGrainSilo> StartAsync(
        PluginGrains plugin,
        PluginGrainHost plugins,
        IGrainFactory hotel,
        ILoggerProvider logs,
        ILogger logger,
        CancellationToken ct
    )
    {
        var cluster = "test-" + Guid.NewGuid().ToString("N");
        var host = new HostBuilder()
            .ConfigureLogging(x => x.SetMinimumLevel(LogLevel.Error).AddProvider(logs))
            .ConfigureServices(services => services.AddPluginGrains(plugins, [plugin], logger))
            .UseOrleans(silo =>
                // No gateway: the silo's own grain factory is the only client.
                silo.UseLocalhostClustering(
                    TestPorts.Free(),
                    gatewayPort: 0,
                    serviceId: cluster,
                    clusterId: cluster
                )
            )
            .ConfigureServices(services =>
            {
                var own = services.Last(x => x.ServiceType == typeof(IGrainFactory));

                services.AddKeyedSingleton<IGrainFactory>(typeof(TestGrainSilo), (sp, _) =>
                    (IGrainFactory)own.ImplementationFactory!(sp)
                );
                services.AddSingleton<IGrainFactory>(sp => new TestGrainFactory(
                    sp.GetRequiredKeyedService<IGrainFactory>(typeof(TestGrainSilo)),
                    type => IsHotelGrain(type) ? hotel : null
                ));
            })
            .Build();

        try
        {
            await host.StartAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            host.Dispose();

            throw;
        }

        return new TestGrainSilo(plugin, host);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync().ConfigureAwait(false);
        _host.Dispose();
    }

    /// <summary>A grain interface of core's, which plugins build on (Turbo.Primitives).</summary>
    private static bool IsHotelGrain(Type type) =>
        type.Assembly == typeof(Turbo.Primitives.Orleans.OrleansStorageNames).Assembly;
}
