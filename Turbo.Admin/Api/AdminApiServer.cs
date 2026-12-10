using System;
using System.IO;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Configuration;

namespace Turbo.Admin.Api;

/// <summary>
/// The admin panel's HTTP API, hosted beside the silo the way the game sockets are
/// (<c>NetworkManager</c>): its own small web host, whose handlers are built from the silo's
/// service provider. So an endpoint reaches grains, the command runner and the session gateway
/// in process, as the game does, rather than through an Orleans client from outside.
/// </summary>
internal sealed class AdminApiServer(
    IServiceProvider services,
    IOptions<AdminConfig> config,
    ILoggerFactory loggerFactory,
    ILogger<AdminApiServer> logger
) : IHostedService, IAsyncDisposable
{
    private WebApplication? _app;

    public async Task StartAsync(CancellationToken ct)
    {
        var options = config.Value;

        if (!options.Enabled)
            return;

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        builder.WebHost.UseKestrelCore().UseUrls(options.Url);
        builder.Services.AddRoutingCore();
        builder.Services.AddCors(cors =>
            cors.AddDefaultPolicy(policy =>
                policy
                    .WithOrigins(options.PanelUrl.TrimEnd('/'))
                    .WithHeaders("Authorization", "Content-Type")
                    .WithMethods("GET", "POST", "PUT", "DELETE")
            )
        );
        // Signing in is open to anyone, so each address gets a few tries a minute.
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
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
            // A client build holds a token, but the two routes it calls are open to guessing.
            limiter.AddPolicy(AdminResults.CLIENT_BUILD_POLICY, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = services
                            .GetRequiredService<IOptions<ClientUpdateConfig>>()
                            .Value.BuildRequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }
                )
            );
        });
        // The web host logs through the hotel's own loggers, not a second set.
        builder.Services.AddSingleton(loggerFactory);
        builder.Services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        var app = builder.Build();

        // Behind the panel's reverse proxy every request comes from loopback; the proxy's
        // X-Forwarded-For gives the real address, and only a loopback proxy is believed.
        app.UseForwardedHeaders(
            new ForwardedHeadersOptions
            {
                ForwardedHeaders =
                    ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            }
        );
        app.UseCors();
        app.UseRateLimiter();
        app.Use(HandleFailureAsync);

        var secured = app.MapGroup("/api")
            .AddEndpointFilter(new AdminSessionFilter(services.GetRequiredService<IGrainFactory>()))
            .WithMetadata(new AdminSessionRequired());

        var passkeys = ActivatorUtilities.CreateInstance<AdminPasskeys>(services);

        ActivatorUtilities.CreateInstance<AuthEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PreviewEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<JobEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<SignInEndpoints>(services, passkeys).Map(app);
        ActivatorUtilities.CreateInstance<AccountEndpoints>(services, passkeys).Map(secured);
        ActivatorUtilities.CreateInstance<StaffEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<RoomEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PlayerEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<PlayerAccountEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<HotelEndpoints>(services).Map(secured);
        ActivatorUtilities.CreateInstance<ServerEndpoints>(services).Map(secured);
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
        ActivatorUtilities.CreateInstance<ClientUpdateEndpoints>(services).Map(secured, app);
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

        // The panel is a convenience: an address it cannot have (the port taken, or not this
        // machine's) leaves the hotel running without it rather than taking the hotel down.
        try
        {
            await app.StartAsync(ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            logger.LogError(
                ex,
                "Admin API could not listen on {Url}, so the admin panel is unavailable; the hotel runs on without it. Free the port or set Turbo:Admin:Url, then restart.",
                options.Url
            );

            await app.DisposeAsync().ConfigureAwait(false);

            return;
        }

        _app = app;

        logger.LogInformation(
            "Admin API listening on {Url} for the panel at {PanelUrl}",
            options.Url,
            options.PanelUrl
        );
    }

    public async Task StopAsync(CancellationToken ct)
    {
        if (_app is { } app)
            await app.StopAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is { } app)
            await app.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// A failure is logged here with the request, and the panel gets a bare 500: the exception
    /// can name tables, grains and players, and the browser is no place for it.
    /// </summary>
    private async Task HandleFailureAsync(HttpContext http, RequestDelegate next)
    {
        try
        {
            await next(http).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
        {
            // The browser went away (a page change, a refresh, a query it no longer needs): the
            // grain calls gave up with it. Nobody is waiting for an answer, and nothing failed.
        }
        catch (Exception ex)
            when (!http.Response.HasStarted && !http.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Admin API request {Method} {Path} failed",
                http.Request.Method,
                http.Request.Path
            );

            http.Response.StatusCode = StatusCodes.Status500InternalServerError;
        }
    }
}
