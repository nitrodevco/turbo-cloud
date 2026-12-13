using System;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Turbo.Contracts.Plugins.Web;
using Turbo.Web.Configuration;
using Turbo.Web.Plugins;
using Turbo.WebApi;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's routes on the hotel's web host, all under <c>/api/public</c>: the site's own
/// (signing in, new accounts, Play) and the ones any site may read (the Wired Variables and
/// public API endpoints, answering the sites <see cref="WiredApiConfig.AllowedOrigins"/> and
/// <see cref="PublicApiConfig.AllowedOrigins"/> name). Plugins' routes are mapped beside them,
/// under <c>/api/plugins</c>. The site is served from the same domain, so its own routes allow
/// no cross-origin requests.
/// </summary>
internal sealed class PublicApiRoutes(IServiceProvider services, IOptions<WebConfig> config)
    : IWebApiRoutes,
        IAsyncDisposable
{
    public const string SIGN_IN_POLICY = "web-sign-in";

    private const string API = "/api";
    private const string PUBLIC = API + "/public";

    private PluginWebEndpoints? _plugins;

    public string Name => "public API";

    public bool Enabled => config.Value.Enabled;

    public bool Documented => true;

    public void AddServices(IServiceCollection services)
    {
        var attempts = config.Value.SignInAttemptsPerMinute;

        // Signing in is open to anyone, so each address gets a few tries a minute.
        services.AddRateLimiter(limiter =>
            limiter.AddPolicy(SIGN_IN_POLICY, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = attempts,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }
                )
            )
        );
    }

    public void Map(IEndpointRouteBuilder root)
    {
        // The site's own routes sit straight under /api/public.
        var site = root.MapGroup(PUBLIC);

        ActivatorUtilities.CreateInstance<DiscordEndpoints>(services).Map(site);
        ActivatorUtilities.CreateInstance<AccountEndpoints>(services).Map(site);
        ActivatorUtilities.CreateInstance<VersionEndpoints>(services).Map(site);

        // The rest name their own place under /api (/public/rooms/..., /plugins/...).
        var api = root.MapGroup(API);

        ActivatorUtilities.CreateInstance<WiredVariablesEndpoints>(services).Map(api);

        var reads = ActivatorUtilities.CreateInstance<PublicApiReads>(services);

        ActivatorUtilities.CreateInstance<PublicRoomsEndpoints>(services, reads).Map(api);
        ActivatorUtilities.CreateInstance<PublicUsersEndpoints>(services, reads).Map(api);
        ActivatorUtilities.CreateInstance<PublicGroupsEndpoints>(services, reads).Map(api);
        ActivatorUtilities.CreateInstance<PublicAchievementsEndpoints>(services, reads).Map(api);
        ActivatorUtilities.CreateInstance<PublicMarketplaceEndpoints>(services).Map(api);
        ActivatorUtilities.CreateInstance<PublicListsEndpoints>(services).Map(api);
        ActivatorUtilities.CreateInstance<PublicApiDocsEndpoints>(services).Map(api);

        // Plugins' routes, where the server loads plugins at all.
        if (services.GetService<IPluginWebRoutes>() is not null)
        {
            _plugins = ActivatorUtilities.CreateInstance<PluginWebEndpoints>(services);
            _plugins.Map(api);
            _plugins.MapWellKnown(root);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_plugins is { } plugins)
            await plugins.DisposeAsync().ConfigureAwait(false);
    }
}
