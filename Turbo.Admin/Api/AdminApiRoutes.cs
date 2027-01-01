using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Configuration;
using Turbo.Primitives.ClientReleases;
using Turbo.WebApi;

namespace Turbo.Admin.Api;

/// <summary>
/// The admin panel's routes on the hotel's web host, all under <c>/api/admin</c>. Their handlers
/// are built from the silo's service provider, so an endpoint reaches grains, the command runner
/// and the session gateway in process, as the game does, rather than through an Orleans client
/// from outside. The panel's address (<see cref="AdminConfig.PanelUrl"/>) is the one origin a
/// browser may call them from.
/// </summary>
internal sealed class AdminApiRoutes(IServiceProvider services, IOptions<AdminConfig> config)
    : IWebApiRoutes
{
    private const string PREFIX = "/api/admin";
    private const string CORS_POLICY = "admin";

    public string Name => "admin API";

    public bool Enabled => config.Value.Enabled;

    public bool Documented => false;

    public void AddServices(IServiceCollection web)
    {
        var options = config.Value;

        web.AddCors(cors =>
            cors.AddPolicy(CORS_POLICY, policy =>
                policy
                    .WithOrigins(options.PanelUrl.TrimEnd('/'))
                    .WithHeaders("Authorization", "Content-Type")
                    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            )
        );
        web.AddRateLimiter(limiter =>
        {
            // Signing in is open to anyone, so each address gets a few tries a minute.
            limiter.AddPolicy(AdminResults.SIGN_IN_POLICY, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = options.SignInAttemptsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }
                )
            );
            // A client build holds a token, but the routes it calls are open to guessing.
            limiter.AddPolicy(AdminResults.CLIENT_BUILD_POLICY, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = services
                            .GetRequiredService<IClientReleaseService>()
                            .BuildRequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }
                )
            );
        });
    }

    public void Map(IEndpointRouteBuilder root)
    {
        // Everything of the panel's, a session behind it or not, answers the panel's origin only.
        var open = root.MapGroup(PREFIX).RequireCors(CORS_POLICY);
        var secured = open.MapGroup(string.Empty)
            .AddEndpointFilter(new AdminSessionFilter(services.GetRequiredService<IGrainFactory>()))
            .WithMetadata(new AdminSessionRequired());

        var passkeys = ActivatorUtilities.CreateInstance<AdminPasskeys>(services);

        ActivatorUtilities.CreateInstance<AuthEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PreviewEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<JobEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<SignInEndpoints>(services, passkeys).Map(open);
        ActivatorUtilities.CreateInstance<AccountEndpoints>(services, passkeys).Map(secured);
        ActivatorUtilities.CreateInstance<StaffEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<RoomEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<RoomCopyEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PlayerEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PlayerAccountEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<HotelEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ServerEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<UpdateEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<DatabaseEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<DashboardEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<LiveEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<SearchEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<NotificationEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<CommandEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<CommandLogEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ChatlogEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<MessageLogEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<CurrencyLogEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ReportEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ApprovalEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<WordFilterEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<RoomVisitEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PerformanceEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ClientTelemetryEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<CatalogEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<CatalogImageEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<MediaEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<GamedataEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<AssetEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<AssetPublishEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<BrokenAssetEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ReceptionEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ContentEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<NavigatorPublicEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<RoomModelEndpoints>(services).Map(secured);

        var contentAccess = ActivatorUtilities.CreateInstance<ContentAccess>(services);

        ActivatorUtilities.CreateInstance<QuestEndpoints>(services, contentAccess).Map(secured);
        ActivatorUtilities.CreateInstance<PollEndpoints>(services, contentAccess).Map(secured);
        ActivatorUtilities.CreateInstance<VoucherEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<RewardTrackEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<CampaignCalendarEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<SettingsEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ClientReleaseEndpoints>(services).Map(secured, open);
        ActivatorUtilities.CreateInstance<SongEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ClientAssetEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ClientWindowEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PermissionGroupEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PermissionPlayerEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PermissionLookupEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PluginEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PluginNoCodeEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ThemeAudienceEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PluginScheduleEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PluginAiEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PluginAdminEndpoints>(services).Map(secured);
    }
}
