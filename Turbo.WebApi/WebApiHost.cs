using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.WebApi.Configuration;

namespace Turbo.WebApi;

/// <summary>
/// The hotel's one web host, beside the silo the way the game sockets are: it listens on
/// <see cref="WebApiConfig.Url"/> and maps every enabled <see cref="IWebApiRoutes"/> the hotel's
/// projects registered. The routes' handlers are built from the silo's service provider, so an
/// endpoint reaches grains and services in process. The host owns what every route shares (the
/// proxy's forwarded headers, the failure log, the middleware order) and nothing of any one API.
/// </summary>
internal sealed class WebApiHost(
    IEnumerable<IWebApiRoutes> routes,
    IOptions<WebApiConfig> config,
    ILoggerFactory loggerFactory,
    ILogger<WebApiHost> logger
) : IHostedService, IAsyncDisposable
{
    private WebApplication? _app;

    /// <summary>Every route the host serves, once it has started; none before, or when it could not listen.</summary>
    internal IReadOnlyList<RouteEndpoint> Endpoints =>
        _app is IEndpointRouteBuilder app
            ? [.. app.DataSources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>()]
            : [];

    public async Task StartAsync(CancellationToken ct)
    {
        IWebApiRoutes[] enabled = [.. routes.Where(x => x.Enabled)];

        if (enabled.Length == 0)
            return;

        var url = config.Value.Url;
        var builder = NewBuilder(enabled, loggerFactory);

        builder.WebHost.UseUrls(url);

        var app = builder.Build();

        // Behind the reverse proxy every request comes from loopback; the proxy's forwarded
        // headers give the caller's real address (what a rate limit counts by) and the scheme
        // and host it used (what the gamedata's own addresses are built on). Only a loopback
        // proxy is believed.
        app.UseForwardedHeaders(
            new ForwardedHeadersOptions
            {
                ForwardedHeaders =
                    ForwardedHeaders.XForwardedFor
                    | ForwardedHeaders.XForwardedProto
                    | ForwardedHeaders.XForwardedHost,
            }
        );
        app.Use(LetSenderFinishAsync);
        app.UseCors();
        app.UseRateLimiter();
        app.Use(HandleFailureAsync);

        foreach (var set in enabled)
            set.Map(app);

        var names = string.Join(", ", enabled.Select(x => x.Name));

        // The web host is a convenience beside the hotel: an address it cannot have (the port
        // taken, or not this machine's) leaves the hotel running without it rather than taking
        // the hotel down.
        try
        {
            await app.StartAsync(ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            logger.LogError(
                ex,
                "Web host could not listen on {Url}, so the {Routes} are unavailable; the hotel runs on without them. Free the port or set Turbo:WebApi:Url, then restart.",
                url,
                names
            );

            await app.DisposeAsync().ConfigureAwait(false);

            return;
        }

        _app = app;

        logger.LogInformation("Web host listening on {Url}, serving the {Routes}", url, names);
    }

    /// <summary>
    /// A web application with what every route set needs of it and what the sets ask for
    /// themselves, before anything is mapped: the host's own, and the one a route table is read
    /// from without listening (<see cref="WebApiRouteTable"/>).
    /// </summary>
    internal static WebApplicationBuilder NewBuilder(
        IReadOnlyList<IWebApiRoutes> sets,
        ILoggerFactory loggerFactory
    )
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        builder.WebHost.UseKestrelCore();
        builder.Services.AddRoutingCore();
        builder.Services.AddCors();
        builder.Services.AddRateLimiter(limiter =>
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests
        );
        // The web host logs through the hotel's own loggers, not a second set.
        builder.Services.AddSingleton(loggerFactory);
        builder.Services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        foreach (var set in sets)
            set.AddServices(builder.Services);

        return builder;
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
    /// A request refused before its body is read (too large, no session) has a sender
    /// who may still be sending it, and many read no answer until they are done. Kestrel takes in
    /// what is left, for a few seconds, but closes the connection on a body over the size limit, and
    /// such a sender meets a broken pipe instead of why. Once the answer is made the limit has done
    /// its work, so it is lifted for what nobody reads.
    /// </summary>
    private static async Task LetSenderFinishAsync(HttpContext http, RequestDelegate next)
    {
        await next(http).ConfigureAwait(false);

        if (
            http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit
            && http.Request.ContentLength > limit.MaxRequestBodySize
        )
            limit.MaxRequestBodySize = null;
    }

    /// <summary>
    /// A failure is logged here with the request, and the caller gets a bare 500: the exception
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
            // The caller went away (a page change, a refresh, a query it no longer needs): the
            // grain calls gave up with it. Nobody is waiting for an answer, and nothing failed.
        }
        catch (Exception ex)
            when (!http.Response.HasStarted && !http.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Web host request {Method} {Path} failed",
                http.Request.Method,
                http.Request.Path
            );

            http.Response.StatusCode = StatusCodes.Status500InternalServerError;
        }
    }
}
