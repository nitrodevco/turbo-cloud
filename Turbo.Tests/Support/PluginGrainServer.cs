using System.Collections.Concurrent;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orleans.Hosting;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Extensions;
using Turbo.Primitives.Plugins;
using Turbo.Runtime.AssemblyProcessing;
using Xunit;

namespace Turbo.Tests.Support;

/// <summary>A server's silo and plugin manager, started in the server's own order (Program.cs).</summary>
internal sealed class PluginGrainServer : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IHost _host;

    private PluginGrainServer(IHost host, PluginConfig config, CapturingLogger<PluginManager> log)
    {
        _host = host;
        Log = log;
        Plugins = new PluginManager(
            host.Services,
            new AssemblyProcessor([]),
            Options.Create(config),
            log
        );
        Administration = new PluginAdministration(
            Plugins,
            new Turbo.Plugins.Data.PluginTables(
                new SqliteDb(),
                TestDatabaseDump.Create(),
                new CapturingLogger<Turbo.Plugins.Data.PluginTables>()
            ),
            [],
            new CapturingLogger<PluginAdministration>()
        );
    }

    public PluginManager Plugins { get; }

    public PluginAdministration Administration { get; }

    public CapturingLogger<PluginManager> Log { get; }

    /// <summary>The plugins' grain calls, by plugin.</summary>
    public ConcurrentDictionary<string, Func<string, Task<int>>> Adders { get; } = new();

    /// <summary>
    /// Starts a server on a plugin folder; <paramref name="whileStarting"/> runs between the
    /// plugins' code being loaded and the silo being built.
    /// </summary>
    public static async Task<PluginGrainServer> StartAsync(
        string folder,
        ConcurrentDictionary<string, int> saved,
        int? grainStopWaitMs = null,
        Func<Task>? whileStarting = null
    )
    {
        var builder = new HostApplicationBuilder(
            new HostApplicationBuilderSettings { DisableDefaults = true }
        );
        var cluster = "grains-" + Guid.NewGuid().ToString("N");
        var log = new CapturingLogger<PluginManager>(keepExceptions: false);
        var section = PluginConfig.SECTION_NAME;

        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [$"{section}:{nameof(PluginConfig.PluginFolderPath)}"] = folder,
                [$"{section}:{nameof(PluginConfig.UploadEnabled)}"] = "true",
                [$"{section}:{nameof(PluginConfig.GrainStopWaitMs)}"] = (
                    grainStopWaitMs ?? 10000
                ).ToString(System.Globalization.CultureInfo.InvariantCulture),
            }
        );

        await builder.AddTurboPluginGrainsAsync(
            new CapturingLogger<PluginGrainServer>(keepExceptions: false),
            Ct
        );

        if (whileStarting is not null)
            await whileStarting();

        builder.UseOrleans(silo =>
            silo.UseLocalhostClustering(
                TestPorts.Free(),
                gatewayPort: 0,
                serviceId: cluster,
                clusterId: cluster
            )
        );
        builder.Services.AddSingleton(saved);

        PluginGrainServer? server = null;

        builder.Services.AddSingleton(_ => server!.Adders);

        var host = builder.Build();

        await host.StartAsync(Ct);
        server = new PluginGrainServer(
            host,
            builder.Configuration.GetSection(section).Get<PluginConfig>()!,
            log
        );
        await server.Plugins.LoadAllAsync(ct: Ct);

        return server;
    }

    public PluginSnapshot Loaded(string key)
    {
        var plugin = Plugins.Snapshot().Single(x => x.Key == key);

        plugin.State.Should().Be(PluginStateType.Loaded, plugin.Error);

        return plugin;
    }

    public Task<int> AddAsync(string plugin, string key) => Adders[plugin](key);

    private bool _stopped;

    public async ValueTask DisposeAsync()
    {
        if (_stopped)
            return;

        _stopped = true;
        await Plugins.UnloadAllAsync(CancellationToken.None);
        await _host.StopAsync(CancellationToken.None);
        _host.Dispose();
    }

    /// <summary>
    /// A plugin whose <c>&lt;name&gt;Grain</c> adds <paramref name="step"/> a call, reads its value
    /// through a service of the plugin's as it activates and saves it as it deactivates. It gives
    /// the test its call under the plugin's key.
    /// </summary>
    public static string Counter(string name, int step = 1, int deactivateMs = 0) => $$"""
        using System;
        using System.Collections.Concurrent;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Orleans;
        using Orleans.Runtime;
        using Turbo.Contracts.Plugins;

        public sealed class CounterPlugin : TurboPlugin
        {
            protected override void Services(IServiceCollection services) =>
                services.AddSingleton<Ledger>().AddSingleton<Calls>();

            protected override Task StartingAsync(IPluginContext ctx, CancellationToken ct)
            {
                var grains = ctx.Host<IGrainFactory>();

                ctx.Services.GetRequiredService<Calls>().Of[Key] = key =>
                    grains.GetGrain<I{{name}}Grain>(key).AddAsync(CancellationToken.None);

                return Task.CompletedTask;
            }
        }

        public sealed class Calls(ConcurrentDictionary<string, Func<string, Task<int>>> of)
        {
            public ConcurrentDictionary<string, Func<string, Task<int>>> Of { get; } = of;
        }

        public sealed class Ledger(ConcurrentDictionary<string, int> saved) : IDisposable
        {
            private bool _gone;

            public int Read(string key) => saved.GetValueOrDefault(key);

            public void Save(string key, int value)
            {
                ObjectDisposedException.ThrowIf(_gone, this);
                saved[key] = value;
            }

            public void Dispose() => _gone = true;
        }

        public interface I{{name}}Grain : IGrainWithStringKey
        {
            Task<int> AddAsync(CancellationToken ct);
        }

        internal sealed class {{name}}Grain(Ledger ledger, IGrainContext context)
            : Grain,
                I{{name}}Grain
        {
            private readonly string _key = context.GrainId.Key.ToString()!;
            private int _value;

            public override Task OnActivateAsync(CancellationToken ct)
            {
                _value = ledger.Read(_key);

                return Task.CompletedTask;
            }

            public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken ct)
            {
                await Task.Delay({{deactivateMs}}, CancellationToken.None);
                ledger.Save(_key, _value);
            }

            public Task<int> AddAsync(CancellationToken ct) => Task.FromResult(_value += {{step}});
        }
        """;
}
