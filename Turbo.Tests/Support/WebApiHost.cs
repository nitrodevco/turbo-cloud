using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Authentication;
using Turbo.Database.Context;
using Turbo.Players.Accounts;
using Turbo.Players.Configuration;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Texts;
using Turbo.Web.Accounts;
using Turbo.Web.Configuration;
using Turbo.Web.Discord;
using Turbo.Web.Sessions;

namespace Turbo.Tests.Support;

/// <summary>
/// The public site's API (<c>Turbo.Web.Api.WebApiServer</c>) for a test to start and call over
/// real HTTP: the real server over the given database, grains and clock, with stand-ins from
/// the test's <see cref="Fakes"/> for whatever of the hotel the test does not register itself.
/// </summary>
public static class WebApiHost
{
    public static IHostedService Build(
        WebConfig webConfig,
        IDbContextFactory<TurboDbContext> db,
        IGrainFactory grains,
        TimeProvider clock,
        Fakes fakes,
        Action<IServiceCollection>? register = null
    )
    {
        IOptions<WebConfig> config = Options.Create(webConfig);
        var services = new ServiceCollection();

        register?.Invoke(services);

        services.AddSingleton(config);
        services.AddSingleton(clock);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(db);
        services.AddSingleton(grains);
        services.TryAddSingleton(fakes.Create<IOwnerBootstrap>());
        services.AddSingleton(Options.Create(new OnboardingConfig()));
        services.TryAddSingleton(Options.Create(new PlayerConfig()));
        services.AddSingleton<IPlayerNamePolicy>(
            new PlayerNamePolicy(Options.Create(new PlayerConfig()))
        );
        services.AddSingleton<IPlayerAccountService, PlayerAccountService>();
        services.AddSingleton<ILoginTicketService, LoginTicketService>();
        services.AddSingleton<IPlayPolicies>(new PlayPolicies(NullLogger<PlayPolicies>.Instance));
        services.AddSingleton(fakes.Create<ISanctionService>());
        services.AddSingleton<IWordFilter, PassThroughWordFilter>();
        services.AddSingleton(sp => new DiscordOAuthClient(
            new HttpClient(),
            config,
            NullLogger<DiscordOAuthClient>.Instance
        ));
        services.AddSingleton<WebAccounts>();
        services.AddSingleton<WebSessions>();
        services.AddSingleton<PendingSignUps>();
        AddPublicApi(services, fakes);

        var serverType = typeof(WebConfig).Assembly.GetType("Turbo.Web.Api.WebApiServer")!;

        return (IHostedService)
            Activator.CreateInstance(
                serverType,
                services.BuildServiceProvider(),
                config,
                NullLoggerFactory.Instance,
                Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(serverType))
            )!;
    }

    /// <summary>
    /// Stand-ins for what the public API's endpoints ask of the hotel, where the test registered
    /// none of its own: nobody online, no texts, no achievements and an empty marketplace.
    /// </summary>
    public static void AddPublicApi(IServiceCollection services, Fakes fakes)
    {
        fakes.Handlers.TryAdd(nameof(ISessionGateway.GetOnlinePlayerIds), _ =>
            (IReadOnlyCollection<PlayerId>)[]
        );
        services.TryAddSingleton(fakes.Create<ISessionGateway>());
        services.TryAddSingleton(fakes.Create<IHotelTextProvider>());
        services.TryAddSingleton(fakes.Create<IAchievementCatalog>());
        services.TryAddSingleton(fakes.Create<IMarketplaceService>());
    }
}
