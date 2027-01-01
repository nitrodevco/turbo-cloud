using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Catalog.Vault;
using Turbo.Commands;
using Turbo.Contracts.Hotel;
using Turbo.Database.Configuration;
using Turbo.Database.Migrations;
using Turbo.Gamedata;
using Turbo.Gamedata.ClientModules;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Plugins;
using Turbo.Gamedata.Texts;
using Turbo.Messages.PluginMessages;
using Turbo.Messages.Registry;
using Turbo.Networking.Extensions;
using Turbo.Operations.Scheduling;
using Turbo.Players.Permissions;
using Turbo.Players.Policies;
using Turbo.Plugins;
using Turbo.Plugins.Approvals;
using Turbo.Plugins.Configuration;
using Turbo.Primitives.ClientModules;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Settings;
using Turbo.Primitives.Texts;
using Turbo.Rooms;
using Turbo.Rooms.Object.Logic;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Testing;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel's plugin host with the registries a plugin's pieces go to: modules, messages, texts,
/// settings, web routes, MCP tools, approval handlers, commands, permission nodes, furni logic, room and achievement fact listeners, income reward sources, scheduled tasks
/// (<see cref="Schedules"/>, reaching the scheduler grain through the fake grain factory), and a migrator
/// with migrations off (asked for each context, touching no database).
/// </summary>
internal sealed class PluginTestHost
{
    private readonly Fakes _fakes;

    /// <param name="environment">The host's environment (<c>Development</c>, <c>Production</c>); none by default.</param>
    public PluginTestHost(SqliteDb db, Fakes fakes, string? environment = null)
    {
        _fakes = fakes;

        var config = Options.Create(new GamedataConfig());
        var files = fakes.Create<IGamedataFileService>();
        var packets = new ExtensionPacketRegistry();

        // Migrations off: the migrator is asked for each context and touches no database.
        var database = Options.Create(
            new DatabaseConfig
            {
                ConnectionString = "Server=127.0.0.1;Port=1;Database=none;Connect Timeout=1",
                ServerVersion = "8.0.0-mysql",
                Migrate = MigrationMode.Off,
            }
        );

        Texts = new GamedataTextService(
            db,
            config,
            files,
            new GamedataWriteLock(),
            TimeProvider.System,
            fakes.Create<IHotelTextProvider>(),
            NullLogger<GamedataTextService>.Instance
        );
        Modules = new ClientModuleRegistry(
            new TestOptionsMonitor<GamedataConfig>(new GamedataConfig()),
            NullLogger<ClientModuleRegistry>.Instance
        );
        Messages = new PluginMessageDirectory(packets);
        Schedules = new ScheduledTaskHost(
            fakes.Create<Orleans.IGrainFactory>(),
            TimeProvider.System,
            NullLogger<ScheduledTaskHost>.Instance
        );
        Reports = new ClientExtensionReports(ReportsLog, TimeProvider.System);
        FactListeners = new AchievementFactListenerRegistry(FactListenersLog);
        var services = new ServiceCollection()
            .AddSingleton<IHotel>(Hotel)
            .AddSingleton<IPluginStopping>(Schedules)
            .AddSingleton<IClientExtensionReports>(Reports)
            .AddSingleton<IClientModuleDirectory>(Modules)
            .AddSingleton<IExtensionPacketRegistry>(packets)
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(fakes.Create<IPluginSettingSections>())
            .AddSingleton(WebRoutes)
            .AddSingleton(sp => new McpTools(sp, McpLog))
            .AddSingleton(sp => new ApprovalHandlers([
                new McpToolApprovalHandler(sp.GetRequiredService<McpTools>()),
            ]))
            .AddSingleton(sp => new HotelApprovals(
                db,
                sp.GetRequiredService<ApprovalHandlers>(),
                sp,
                TimeProvider.System,
                ApprovalsLog
            ))
            .AddSingleton(database)
            .AddSingleton(
                new DatabaseMigrator(database, fakes.Create<IMigrationLock>(), MigratorLog)
            )
            .AddSingleton<IPluginGamedataSeeds>(
                new PluginGamedataSeeds(
                    db,
                    fakes.Create<IGamedataVariableService>(),
                    Texts,
                    files,
                    Loaded,
                    Modules,
                    NullLogger<PluginGamedataSeeds>.Instance
                )
            );

        if (environment is not null)
            services.AddSingleton<IHostEnvironment>(
                new Microsoft.Extensions.Hosting.Internal.HostingEnvironment
                {
                    EnvironmentName = environment,
                }
            );

        Services = services.BuildServiceProvider();
        Processors =
        [
            new PluginMessageFeatureProcessor(
                new MessageRegistry(Services, NullLogger<MessageRegistry>.Instance),
                Messages,
                NullLoggerFactory.Instance,
                Services
            ),
            (IAssemblyFeatureProcessor)
                Activator.CreateInstance(
                    typeof(SuggestionSourceRegistry).Assembly.GetType(
                        "Turbo.Commands.CommandFeatureProcessor",
                        throwOnError: true
                    )!,
                    fakes.Create<ICommandRegistryProvider>(),
                    new SuggestionSourceRegistry(),
                    new CommandArgumentParserRegistry()
                )!,
            new PermissionNodeFeatureProcessor(fakes.Create<IPermissionRegistryProvider>()),
            new RoomObjectLogicFeatureProcessor(fakes.Create<IRoomObjectLogicProvider>()),
            new Turbo.Rooms.Object.Logic.Plugins.PluginLogicFeatureProcessor(
                fakes.Create<IRoomObjectLogicProvider>()
            ),
            new RoomEventListenerFeatureProcessor(fakes.Create<IRoomEventListenerRegistry>()),
            new AchievementFactListenerFeatureProcessor(FactListeners),
            new IncomeRewardSourceFeatureProcessor(IncomeSources),
            new ScheduledTaskFeatureProcessor(Schedules),
            new GamePolicyFeatureProcessor(Policies),
        ];
    }

    public ServiceProvider Services { get; }

    /// <summary>This server's scheduled tasks.</summary>
    public ScheduledTaskHost Schedules { get; }

    /// <summary>The game policies the plugin's classes registered.</summary>
    public GamePolicies Policies { get; } = GamePolicies.None;

    /// <summary>The achievement fact listeners the plugin's classes registered, and what they logged.</summary>
    public AchievementFactListenerRegistry FactListeners { get; }

    public CapturingLogger<AchievementFactListenerRegistry> FactListenersLog { get; } =
        new(keepExceptions: false);

    /// <summary>The earnings vault's sources the plugin's classes registered.</summary>
    public IncomeRewardSourceRegistry IncomeSources { get; } = new();

    public GamedataTextService Texts { get; }

    /// <summary>The hotel API the host gives every plugin; in memory here.</summary>
    public FakeHotel Hotel { get; } = new();

    public ClientModuleRegistry Modules { get; }

    public PluginMessageDirectory Messages { get; }

    public LoadedPluginGamedata Loaded { get; } = new();

    public PluginWebRoutes WebRoutes { get; } = new();

    /// <summary>The plugins' MCP tools, asking <see cref="Hotel"/>'s permissions, and what they logged.</summary>
    public McpTools Mcp => Services.GetRequiredService<McpTools>();

    public CapturingLogger<McpTools> McpLog { get; } = new();

    /// <summary>The hotel's approvals, in the test's database, and what they logged.</summary>
    public HotelApprovals Approvals => Services.GetRequiredService<HotelApprovals>();

    public CapturingLogger<HotelApprovals> ApprovalsLog { get; } = new();

    /// <summary>What clients report of the plugins' client halves, and what it logged.</summary>
    public ClientExtensionReports Reports { get; }

    public CapturingLogger<ClientExtensionReports> ReportsLog { get; } = new();

    public CapturingLogger<DatabaseMigrator> MigratorLog { get; } = new();

    /// <summary>The settings class the plugin's settings were listed with.</summary>
    public Type? SettingsType =>
        _fakes
            .Log.Of(nameof(IPluginSettingSections.Add))
            .Select(c => ((IReadOnlyList<Type>)c.Args[1]!).Single())
            .LastOrDefault();

    private IAssemblyFeatureProcessor[] Processors { get; }

    public PluginManager Manager(string folder) =>
        new(
            Services,
            new AssemblyProcessor(Processors),
            Options.Create(new PluginConfig { PluginFolderPath = folder }),
            NullLogger<PluginManager>.Instance
        );
}
