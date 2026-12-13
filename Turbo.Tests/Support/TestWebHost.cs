using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.WebApi;
using Turbo.WebApi.Configuration;

namespace Turbo.Tests.Support;

/// <summary>
/// The hotel's web host (<see cref="WebApiHost"/>) listening on a test's own address and serving
/// the route sets the test hands it, as the host does the ones the hotel's modules register.
/// </summary>
internal static class TestWebHost
{
    public static WebApiHost Build(string url, params IWebApiRoutes[] routes) =>
        Build(url, NullLoggerFactory.Instance, NullLogger<WebApiHost>.Instance, routes);

    /// <summary>The host logging where the test can read it: Kestrel's lines to <paramref name="hostLog"/>, its own to <paramref name="logger"/>.</summary>
    public static WebApiHost Build(
        string url,
        ILoggerFactory hostLog,
        ILogger<WebApiHost> logger,
        params IWebApiRoutes[] routes
    ) => new(routes, Options.Create(new WebApiConfig { Url = url }), hostLog, logger);
}
