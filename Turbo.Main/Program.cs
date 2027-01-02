using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Achievements;
using Turbo.Admin;
using Turbo.Ai;
using Turbo.Authentication;
using Turbo.Catalog;
using Turbo.Commands;
using Turbo.Crypto.Extensions;
using Turbo.Database.Backups;
using Turbo.Database.Extensions;
using Turbo.Database.Migrations;
using Turbo.Events.Extensions;
using Turbo.Furniture;
using Turbo.Gamedata;
using Turbo.Guilds;
using Turbo.Import;
using Turbo.Inventory;
using Turbo.Logging.Extensions;
using Turbo.Main.Console;
using Turbo.Main.Extensions;
using Turbo.Main.Hotel;
using Turbo.Main.Settings;
using Turbo.Main.Startup;
using Turbo.Messages.Extensions;
using Turbo.Navigator;
using Turbo.Networking.Extensions;
using Turbo.Operations;
using Turbo.PacketHandlers;
using Turbo.Packs;
using Turbo.Players;
using Turbo.Plugins;
using Turbo.Plugins.Extensions;
using Turbo.Primitives.Availability;
using Turbo.Protocol.Extensions;
using Turbo.Rooms;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Web;
using Turbo.WebApi;
using Turbo.WebApi.Docs;

namespace Turbo.Main;

internal class Program
{
    public static async Task<int> Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        var bootstrapLogger = LoggerFactory
            .Create(builder =>
            {
                builder.ClearProviders();
                builder.AddTurboConsoleLogger();
            })
            .CreateLogger("Bootstrap");

        // `Turbo.Main migrate ...` migrates the database and exits; nothing else starts.
        var migrate = MigrateCommandLine.IsMigrateCommand(args)
            ? MigrateCommandLine.Parse(args)
            : null;

        if (migrate is { Help: true } or { Error: not null })
        {
            DatabaseStartup.PrintUsage(bootstrapLogger, migrate.Error);

            return migrate.Error is null ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_USAGE;
        }

        // `Turbo.Main setup ...` gets a new hotel ready and exits; nothing else starts.
        var setup = SetupCommandLine.IsSetupCommand(args) ? SetupCommandLine.Parse(args) : null;

        if (setup is { Help: true } or { Error: not null })
        {
            SetupStartup.PrintUsage(bootstrapLogger, setup.Error);

            return setup.Error is null ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_USAGE;
        }

        // `Turbo.Main import ...` copies another emulator's hotel in and exits; nothing else starts.
        var import = ImportCommandLine.IsImportCommand(args) ? ImportCommandLine.Parse(args) : null;

        if (import is { Help: true } or { Error: not null })
        {
            ImportStartup.PrintUsage(bootstrapLogger, import.Error);

            return import.Error is null ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_USAGE;
        }

        // `Turbo.Main backup ...` and `restore ...` write the database to a file, or put it back from
        // one, and exit; nothing else starts.
        var backup = BackupCommandLine.IsBackupCommand(args) ? BackupCommandLine.Parse(args) : null;

        if (backup is { Help: true } or { Error: not null })
        {
            BackupStartup.PrintUsage(bootstrapLogger, backup.Error);

            return backup.Error is null ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_USAGE;
        }

        // `Turbo.Main check-plugins ...` says whether this version takes the plugins installed.
        var plugins = PluginCheckCommandLine.IsCheckCommand(args)
            ? PluginCheckCommandLine.Parse(args)
            : null;

        if (plugins is { Help: true } or { Error: not null })
        {
            PluginCheckStartup.PrintUsage(bootstrapLogger, plugins.Error);

            return plugins.Error is null ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_USAGE;
        }

        // `Turbo.Main api-docs ...` writes the public API's document and exits; nothing else starts.
        var apiDocs = ApiDocsCommandLine.IsApiDocsCommand(args)
            ? ApiDocsCommandLine.Parse(args)
            : null;

        if (apiDocs is { Help: true } or { Error: not null })
        {
            if (apiDocs.Error is not null)
                bootstrapLogger.LogError("{Error}", apiDocs.Error);

            bootstrapLogger.LogInformation("{Usage}", ApiDocsCommandLine.USAGE);

            return apiDocs.Error is null ? DatabaseStartup.EXIT_OK : DatabaseStartup.EXIT_USAGE;
        }

        var hostArgs = migrate?.HostArgs
            ?? setup?.HostArgs
            ?? import?.HostArgs
            ?? backup?.HostArgs
            ?? plugins?.HostArgs
            ?? apiDocs?.HostArgs;
        var command = hostArgs is not null;

        if (!command)
            System.Console.WriteLine(
                @"
     ████████╗██╗   ██╗██████╗ ██████╗  ██████╗ 
     ╚══██╔══╝██║   ██║██╔══██╗██╔══██╗██╔═══██╗
        ██║   ██║   ██║██████╔╝██████╔╝██║   ██║
        ██║   ██║   ██║██╔══██╗██╔══██╗██║   ██║
        ██║   ╚██████╔╝██║  ██║██████╔╝╚██████╔╝
        ╚═╝    ╚═════╝ ╚═╝  ╚═╝╚═════╝  ╚═════╝   
            "
            );

        if (!command)
            bootstrapLogger.LogInformation(
                "Starting {GetProjectName} {GetProductVersion}",
                GetProjectName(),
                GetProjectVersion()
            );

        var builder = Host.CreateApplicationBuilder(hostArgs ?? args);

        builder.Configuration.AddEnvironmentVariables(prefix: "TURBO__");
        // Above appsettings.json, below every environment variable and the command line.
        builder.AddServerSettingsOverrides();

        // It reads the plugins' folder alone, which the configuration names.
        if (plugins is not null)
            return await PluginCheckStartup
                .RunCommandAsync(
                    builder.Configuration,
                    plugins,
                    bootstrapLogger,
                    CancellationToken.None
                )
                .ConfigureAwait(false);

        builder.AddTurboTelemetry();

        if (builder.Environment.IsDevelopment())
        {
            bootstrapLogger.LogInformation("=== Configuration Providers ===");
            foreach (var p in ((IConfigurationRoot)builder.Configuration).Providers)
            {
                if (ServerSettingsConfiguration.Unshadowed(p) is JsonConfigurationProvider jp)
                {
                    var src = (JsonConfigurationSource)jp.Source;
                    var path = src.Path;

                    if (path is not null)
                    {
                        var fileProvider = src.FileProvider
                            ?? builder.Environment.ContentRootFileProvider;
                        var fi = fileProvider?.GetFileInfo(path);
                        var physical = fi?.PhysicalPath ?? "<virtual or unresolved>";

                        bootstrapLogger.LogInformation($"Json: '{path}' -> {physical}");
                    }
                }
            }
            bootstrapLogger.LogInformation("===============================");
        }

        // Plugins' grains, before the silo they are part of; a command starts neither.
        if (!command)
            await builder
                .AddTurboPluginGrainsAsync(bootstrapLogger, CancellationToken.None)
                .ConfigureAwait(false);

        builder.AddOrleans();

        builder.Services.AddTurboLogging(builder);
        builder.Services.AddTurboNetworking(builder);
        builder.Services.AddTurboProtocol();
        builder.Services.AddTurboPlugins(builder);
        builder.Services.AddTurboDatabaseContext(builder);
        builder.Services.AddTurboMovements(builder);
        builder.Services.AddTurboClientTelemetry(builder);
        builder.Services.AddTurboEventSystem();
        builder.Services.AddTurboMessageSystem();
        builder.Services.AddTurboCrypto(builder);

        builder.Services.AddHostPlugin<AuthenticationModule>(builder);
        builder.Services.AddHostPlugin<FurnitureModule>(builder);
        builder.Services.AddHostPlugin<CatalogModule>(builder);
        builder.Services.AddHostPlugin<GamedataModule>(builder);
        builder.Services.AddHostPlugin<PlayerModule>(builder);
        builder.Services.AddHostPlugin<AchievementModule>(builder);
        builder.Services.AddHostPlugin<InventoryModule>(builder);
        builder.Services.AddHostPlugin<NavigatorModule>(builder);
        builder.Services.AddHostPlugin<GuildModule>(builder);
        builder.Services.AddHostPlugin<CommandModule>(builder);
        builder.Services.AddHostPlugin<RoomModule>(builder);
        builder.Services.AddHostPlugin<OperationsModule>(builder);
        builder.Services.AddHostPlugin<PackModule>(builder);
        builder.Services.AddHostPlugin<AiModule>(builder);
        builder.Services.AddHostPlugin<AdminModule>(builder);
        builder.Services.AddHostPlugin<WebModule>(builder);
        builder.Services.AddHostPlugin<WebApiModule>(builder);
        builder.Services.AddHostPlugin<PacketHandlersModule>(builder);

        builder.Services.AddTurboHotel();

        // After every module: the settings are those of the options they registered.
        builder.AddServerSettings();

        builder.Services.AddSingleton<AssemblyProcessor>();
        builder.Services.AddSingleton<ConsoleCommandService>();

        builder.Services.AddHostedService<TurboEmulator>();

        // Before the host is built: the document is read from the route sets the modules
        // registered, over stand-ins, so it needs no database and nothing of the hotel.
        if (apiDocs is not null)
        {
            await ApiDocsCommand
                .WriteAsync(
                    builder.Services,
                    GetProjectVersion().ToString(),
                    apiDocs.OutPath!,
                    CancellationToken.None
                )
                .ConfigureAwait(false);

            return DatabaseStartup.EXIT_OK;
        }

        using var host = builder.Build();

        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        var ct = lifetime.ApplicationStopping;

        if (migrate is not null)
            return await DatabaseStartup
                .RunCommandAsync(host.Services, migrate, bootstrapLogger, ct)
                .ConfigureAwait(false);

        if (backup is not null)
            return await BackupStartup
                .RunCommandAsync(host.Services, backup, bootstrapLogger, ct)
                .ConfigureAwait(false);

        if (setup is not null)
            return await SetupStartup
                .RunCommandAsync(
                    host.Services,
                    setup,
                    StartingData.Folder,
                    new SetupConsole(System.Console.In, System.Console.Out),
                    bootstrapLogger,
                    ct
                )
                .ConfigureAwait(false);

        if (import is not null)
            return await ImportStartup
                .RunCommandAsync(host.Services, import, bootstrapLogger, TimeProvider.System, ct)
                .ConfigureAwait(false);

        return await RunAsync(host, bootstrapLogger, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The server from its tables' migration to its shutdown; returns the process exit code. A
    /// crash ends with a non-zero code, so a host that starts the server again only when it
    /// fails (Supervisor's <c>autorestart=unexpected</c>, systemd's <c>Restart=on-failure</c>)
    /// starts it again.
    /// </summary>
    internal static async Task<int> RunAsync(
        IHost host,
        ILogger bootstrapLogger,
        CancellationToken ct
    )
    {
        try
        {
            // The emulator's own tables first: every provider and grain reads them as it starts.
            // Plugins' tables are migrated as each plugin loads.
            await DatabaseStartup.MigrateAsync(host.Services, ct).ConfigureAwait(false);

            await host.StartAsync(ct).ConfigureAwait(false);

            bootstrapLogger.LogInformation(
                "Started {GetProjectName} {GetProductVersion}",
                GetProjectName(),
                GetProjectVersion()
            );

            host.Services.GetService<ConsoleCommandService>()?.Enable();

            await host.WaitForShutdownAsync(ct).ConfigureAwait(false);

            // A restart from the panel ends with its own code, for the host to start the server
            // again; a shutdown or a signal with 0.
            return host.Services.GetService<IHotelAvailability>()?.ExitCode
                ?? DatabaseStartup.EXIT_OK;
        }
        catch (Exception ex) when (MigrationException.FindIn(ex) is { } migration)
        {
            // The message is the whole report; a stack trace would only bury it. A non-zero exit
            // lets a supervisor see that the server did not come up. A plugin's migration problem
            // surfaces from the host's start, wrapped, so it is looked for inside.
            bootstrapLogger.LogCritical("{Message}", migration.Message);

            return DatabaseStartup.EXIT_FAILED;
        }
        catch (Exception ex)
        {
            bootstrapLogger.LogCritical(ex, "Host terminated unexpectedly");

            return DatabaseStartup.EXIT_FAILED;
        }
    }

    private static string GetProjectName()
    {
        return "Turbo Emulator";
    }

    public static Version GetProjectVersion()
    {
        return new Version(
            Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0"
        );
    }
}
