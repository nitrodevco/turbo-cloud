using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Assets;
using Turbo.Admin.Catalog;
using Turbo.Admin.Commands;
using Turbo.Admin.Configuration;
using Turbo.Admin.Links;
using Turbo.Admin.Live;
using Turbo.Admin.Notifications;
using Turbo.Admin.Performance;
using Turbo.Admin.Permissions;
using Turbo.Admin.Players;
using Turbo.Admin.Rooms;
using Turbo.Admin.Search;
using Turbo.Database.Context;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Availability;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Grains.Permissions;
using Turbo.Primitives.Players.Notifications;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Texts;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The admin API is a convenience beside the hotel: when it cannot have its address, the hotel
/// starts without it rather than failing to start at all; and a browser leaving mid-request is
/// nothing to report.
/// </summary>
public sealed class AdminApiServerTests : IDisposable
{
    private readonly TcpListener _taken = new(IPAddress.Loopback, 0);

    public AdminApiServerTests() => _taken.Start();

    public void Dispose() => _taken.Dispose();

    [Fact]
    public async Task APortAlreadyInUse_LeavesTheHotelRunning_AndSaysWhy()
    {
        var port = ((IPEndPoint)_taken.LocalEndpoint).Port;
        var (server, log, _) = Build(
            $"http://127.0.0.1:{port}",
            new Fakes(),
            NullLoggerFactory.Instance
        );

        // Before, the bind failure came out of StartAsync and stopped the whole host.
        var start = () => server.StartAsync(TestContext.Current.CancellationToken);

        await start.Should().NotThrowAsync();
        log.Where(x => x.Level >= LogLevel.Error)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain($"{port}");

        await server.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ABrowserLeavingMidRequest_IsNotAFailure()
    {
        var ct = TestContext.Current.CancellationToken;
        var port = ((IPEndPoint)_taken.LocalEndpoint).Port;

        _taken.Stop(); // The port, free for the server.

        // The session check waits on its grain until the request gives up.
        var fakes = new Fakes();
        fakes.Handlers["GetSessionAsync"] = call =>
            Task.Delay(Timeout.Infinite, (CancellationToken)call.Args[1]!)
                .ContinueWith<AdminSessionSnapshot?>(
                    _ => null,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnRanToCompletion,
                    TaskScheduler.Default
                );
        var hostLog = new CapturingLoggerFactory();
        var (server, log, _) = Build($"http://127.0.0.1:{port}", fakes, hostLog);

        await server.StartAsync(ct);

        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"http://127.0.0.1:{port}/api/admin/me"
            );
            using var gone = CancellationTokenSource.CreateLinkedTokenSource(ct);

            request.Headers.Authorization = new("Bearer", "some-session");
            gone.CancelAfter(TimeSpan.FromMilliseconds(300));

            var send = () => client.SendAsync(request, gone.Token);

            await send.Should().ThrowAsync<OperationCanceledException>();

            // The server notices the dropped connection on its own time.
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }
        finally
        {
            await server.StopAsync(ct);
        }

        // Not a failure of the panel's: nothing logged as one. (The cancellation is also caught
        // in the panel's own code now, so a debugger no longer stops on it as unhandled; that
        // part shows only in a debugger, not here.)
        hostLog
            .Entries.Concat(log)
            .Where(x => x.Level >= LogLevel.Warning || x.Exception is OperationCanceledException)
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task ThePanelsRoutes_AreUnderApiAdmin_AndAnswerThePanelsOriginOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        var port = ((IPEndPoint)_taken.LocalEndpoint).Port;

        _taken.Stop(); // The port, free for the server.

        var panel = new AdminConfig().PanelUrl;
        var (server, _, _) = Build(
            $"http://127.0.0.1:{port}",
            new Fakes(),
            NullLoggerFactory.Instance
        );

        await server.StartAsync(ct);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

            async Task<(HttpStatusCode Status, string? Allowed)> AskAsync(
                HttpMethod method,
                string path,
                string origin
            )
            {
                using var request = new HttpRequestMessage(method, path);

                request.Headers.Add("Origin", origin);

                if (method == HttpMethod.Options)
                {
                    request.Headers.Add("Access-Control-Request-Method", "GET");
                    request.Headers.Add("Access-Control-Request-Headers", "authorization");
                }

                using var response = await client.SendAsync(request, ct);

                return (
                    response.StatusCode,
                    response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values)
                        ? values.Single()
                        : null
                );
            }

            // No session: refused, but as the panel's own route, which says so to the panel.
            (await AskAsync(HttpMethod.Get, "/api/admin/me", panel))
                .Should()
                .Be((HttpStatusCode.Unauthorized, panel));
            (await AskAsync(HttpMethod.Get, "/api/admin/me", "https://evil.example"))
                .Allowed.Should()
                .BeNull("the panel is the one origin a browser may call from");

            // The browser's question before a call that carries the session.
            (await AskAsync(HttpMethod.Options, "/api/admin/me", panel))
                .Should()
                .Be((HttpStatusCode.NoContent, panel));

            // Where the panel's routes were while the admin API had an address of its own.
            (await AskAsync(HttpMethod.Get, "/api/me", panel))
                .Status.Should()
                .Be(HttpStatusCode.NotFound);
        }
        finally
        {
            await server.StopAsync(ct);
        }
    }

    /// <summary>
    /// The panel reads a staff member's resolved permissions once a request. A test that says what
    /// they hold through <c>HasAsync</c> (most do) gets the same answer from <c>GetResolvedAsync</c>,
    /// asked of its stub as the request is made, unless it stubs that itself.
    /// </summary>
    private static void ResolveFromHasAsync(Fakes fakes)
    {
        if (fakes.Handlers.ContainsKey("GetResolvedAsync"))
            return;

        string[] nodes = [.. new CorePermissionNodeSource().Nodes.Select(x => x.Node)];

        fakes.Handlers["GetResolvedAsync"] = call =>
        {
            if (!fakes.Handlers.TryGetValue("HasAsync", out var has))
                return Task.FromResult(ResolvedPermissionsSnapshot.EMPTY);

            bool Holds(string node) =>
                has(
                    new FakeCall(
                        typeof(IPlayerPermissionGrain),
                        "HasAsync",
                        [node, CancellationToken.None],
                        call.Key
                    )
                )
                    is Task<bool> held
                && held.GetAwaiter().GetResult();

            return Task.FromResult(
                ResolvedPermissionsSnapshot.EMPTY with
                {
                    Granted = [.. nodes.Where(Holds)],
                }
            );
        };
    }

    /// <summary>
    /// The server as the host builds it, over fakes of the hotel it reaches, and the services it
    /// was built from (the live feed among them), listening on <paramref name="url"/>.
    /// <paramref name="options"/>, when given, is the whole config. <paramref name="pluginRoutes"/> are the plugins' admin
    /// endpoints and pages: none, unless given. <paramref name="configure"/> registers more, over
    /// the fakes.
    /// </summary>
    internal static (
        IHostedService Server,
        ConcurrentQueue<LogEntry> Log,
        IServiceProvider Services
    ) Build(
        string url,
        Fakes fakes,
        ILoggerFactory hostLog,
        AdminConfig? options = null,
        Turbo.Contracts.Plugins.Admin.IPluginAdminRoutes? pluginRoutes = null,
        Action<IServiceCollection>? configure = null
    )
    {
        var config = Options.Create(options ?? new AdminConfig { Enabled = true });
        var services = new ServiceCollection();

        ResolveFromHasAsync(fakes);

        foreach (
            var iface in new[]
            {
                typeof(IGrainFactory),
                typeof(ICommandRegistryProvider),
                typeof(IOperatorCommandRunner),
                typeof(IHotelTextProvider),
                typeof(ISessionGateway),
                typeof(IHotelAvailability),
                typeof(IHotelCountdownNotice),
                typeof(Turbo.Primitives.Updates.IHotelUpdates),
                typeof(IPermissionEditService),
                typeof(IPermissionRegistryProvider),
                typeof(IPlayerNoticeService),
                typeof(IDbContextFactory<TurboDbContext>),
                typeof(IRoomService),
                typeof(Turbo.Primitives.Rooms.IRoomOwnershipService),
                typeof(Turbo.Primitives.Rooms.Copies.IRoomCopyService),
                typeof(IFurnitureDefinitionProvider),
                typeof(ICatalogEditService),
                typeof(IGivableEffects),
                typeof(IHabboReleaseService),
                typeof(IHabboClientService),
                typeof(IHabboClientBuilds),
                typeof(IGamedataHost),
                typeof(IGamedataFurnitureService),
                typeof(IHandItemCatalog),
                typeof(Turbo.Primitives.Rooms.Providers.IRoomObjectLogicProvider),
                typeof(IGamedataFileService),
                typeof(IGamedataHistoryService),
                typeof(IGamedataImportJobs),
                typeof(IAssetBundleService),
                typeof(IAssetBundleStore),
                typeof(Turbo.Primitives.Furniture.IRecolorablePalettes),
                typeof(IAssetSyncService),
                typeof(IAssetJobs),
                typeof(IGamedataFigureService),
                typeof(IGamedataClothingService),
                typeof(Turbo.Primitives.Figures.IPlayerClothingService),
                typeof(IGamedataTextService),
                typeof(IGamedataProductService),
                typeof(IGamedataVariableService),
                typeof(IHabboVariableService),
                typeof(IHotelViewService),
                typeof(IAssetPublishService),
                typeof(Turbo.Primitives.Hotel.IPromoArticleService),
                typeof(Turbo.Primitives.Hotel.ICommunityGoalService),
                typeof(Turbo.Primitives.Catalog.IBonusRareService),
                typeof(Turbo.Primitives.Catalog.IExpiringPageService),
                typeof(Turbo.Primitives.Catalog.IVoucherService),
                typeof(Turbo.Primitives.Catalog.Providers.IRecyclerPrizeProvider),
                typeof(Turbo.Primitives.Quests.RewardTracks.IRewardTrackStore),
                typeof(Turbo.Primitives.Campaigns.ICampaignCalendarService),
                typeof(Turbo.Primitives.Achievements.IAchievementCatalog),
                typeof(Turbo.Primitives.Navigator.INavigatorProvider),
                typeof(Turbo.Primitives.Navigator.INavigatorService),
                typeof(Turbo.Primitives.Pets.Providers.IPetBreedProvider),
                typeof(Turbo.Primitives.Pets.Providers.IPetSpeechProvider),
                typeof(Turbo.Primitives.Players.Providers.ICurrencyTypeProvider),
                typeof(Turbo.Primitives.Players.Providers.IChatStyleProvider),
                typeof(IChatStyleService),
                typeof(Turbo.Primitives.Settings.IServerSettings),
                typeof(Turbo.Primitives.ClientReleases.IClientReleaseService),
                typeof(IPlayerAccountService),
                typeof(ILoginTicketService),
                typeof(Turbo.Primitives.Plugins.IPluginAdministration),
                typeof(Turbo.Primitives.Plugins.IPluginSources),
                typeof(Turbo.Primitives.Packs.IPacks),
                typeof(Turbo.Primitives.Moderation.IModerationIssueService),
                typeof(Turbo.Primitives.Moderation.IWordFilter),
                typeof(IOptionsMonitor<Turbo.Database.Configuration.MovementsConfig>),
                typeof(IOptionsMonitor<Turbo.Database.Configuration.ClientTelemetryConfig>),
                typeof(Microsoft.Extensions.Hosting.IHostApplicationLifetime),
                typeof(Turbo.Contracts.Approvals.IApprovals),
                typeof(Turbo.Contracts.Hotel.IHotelPlayers),
            }
        )
            services.AddSingleton(iface, fakes.Create(iface));

        services.AddSingleton(config);
        services.AddSingleton<IOptionsMonitor<AdminConfig>>(
            new TestOptionsMonitor<AdminConfig>(config.Value)
        );
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<AdminLinkPolicy>();
        services.AddSingleton<Turbo.Admin.Links.AdminOwners>();
        services.AddSingleton<AdminRoomQueries>();
        services.AddSingleton<AdminRoomVisits>();
        services.AddSingleton<AdminRoomBots>();
        services.AddSingleton<AdminRoomFurniture>();
        services.AddSingleton<AdminRoomPets>();
        services.AddSingleton<Turbo.Admin.Telemetry.AdminClientTelemetry>();
        services.AddSingleton<AdminRoomEditor>();
        services.AddSingleton<AdminRoomModelEditor>();
        services.AddSingleton<
            Turbo.Primitives.Rooms.Providers.IRoomModelProvider,
            Turbo.Rooms.Providers.RoomModelProvider
        >();
        services.AddSingleton<AdminPlayerQueries>();
        services.AddSingleton<AdminSanctions>();
        services.AddSingleton<AdminTicketPolicy>();
        services.AddSingleton<AdminSiteAccounts>();
        services.AddSingleton<AdminCommandLogQueries>();
        services.AddSingleton<AdminChatlogQueries>();
        services.AddSingleton<Turbo.Admin.Players.AdminMessageQueries>();
        services.AddSingleton<Turbo.Admin.Players.AdminCurrencyLog>();
        services.AddSingleton<Turbo.Admin.Moderation.AdminReportQueries>();
        services.AddSingleton<Turbo.Admin.Moderation.AdminWordFilter>();
        services.AddSingleton<AdminPerformanceRecorder>();
        services.AddSingleton<AdminCatalogQueries>();
        services.AddSingleton<AdminCatalogBuilder>();
        services.AddSingleton<AdminCatalogAudit>();
        services.AddSingleton<AdminCatalogImport>();
        services.AddSingleton<Turbo.Admin.Api.AdminJobs>();
        services.AddSingleton(Options.Create(new Turbo.Database.Configuration.DatabaseConfig()));
        services.AddSingleton<Turbo.Database.Backups.DatabaseDump>();
        services.AddSingleton<Turbo.Database.Tables.TableOptimizer>();
        services.AddSingleton<Turbo.Admin.Tables.DatabaseWorkLock>();
        services.AddSingleton<Turbo.Admin.Tables.AdminTableOptimizer>();
        services.AddSingleton<Turbo.Admin.Backups.AdminDatabaseBackups>();
        services.AddSingleton<AdminCatalogPageMerge>();
        services.AddSingleton<AdminCatalogAddFurni>();
        services.AddSingleton<AdminCatalogImages>();
        services.AddSingleton<Turbo.Admin.Media.MediaLibrary>();
        services.AddSingleton<Turbo.Admin.Assets.AssetFiles>();
        services.AddSingleton<Turbo.Admin.Content.AdminRewardTracks>();
        services.AddSingleton<Turbo.Admin.Content.AdminBadgeQueries>();
        services.AddSingleton<Turbo.Admin.Content.AdminNavigatorEditor>();
        services.AddSingleton<
            Turbo.Primitives.Navigator.IPublicRoomEditor,
            Turbo.Navigator.PublicRoomEditor
        >();
        services.AddSingleton<Turbo.Admin.Content.AdminGroupQueries>();
        services.AddSingleton<Turbo.Admin.Content.AdminPetEditor>();
        services.AddSingleton<Turbo.Admin.Content.AdminCurrencyEditor>();
        services.AddSingleton<Turbo.Admin.Catalog.AdminRecyclerEditor>();
        services.AddSingleton<Turbo.Admin.Content.AdminCurrencyNames>();
        services.AddSingleton<Turbo.Admin.Content.AdminQuestEditor>();
        services.AddSingleton<Turbo.Admin.Content.AdminPollEditor>();
        services.AddSingleton<AdminSearchQueries>();
        services.AddSingleton<AdminNotificationQueries>();
        services.AddSingleton<ClientAssets>();
        services.AddHttpClient();
        services.AddSingleton<ClientWindows>();
        services.AddSingleton<Turbo.Admin.Assets.AdminBrokenAssets>();
        services.AddSingleton<PermissionViews>();
        services.AddSingleton<AdminLiveFeed>();
        services.AddSingleton<Turbo.Admin.Commands.AdminActionLog>();
        services.AddSingleton(pluginRoutes ?? new Turbo.Plugins.PluginAdminRoutes());
        services.AddSingleton(PacketHarness.NewProtocol(new MemoryPacketManifestStore()));
        configure?.Invoke(services);

        var logger = new CapturingLogger<Turbo.WebApi.WebApiHost>();
        var provider = services.BuildServiceProvider();
        IHostedService server = TestWebHost.Build(
            url,
            hostLog,
            logger,
            new Turbo.Admin.Api.AdminApiRoutes(provider, config)
        );

        return (server, logger.Entries, provider);
    }
}

/// <summary>Every log entry the web host writes, Kestrel's included, at any level.</summary>
internal sealed class CapturingLoggerFactory : ILoggerFactory
{
    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(Entries);

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }

    private sealed class Logger(ConcurrentQueue<LogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));
    }
}
