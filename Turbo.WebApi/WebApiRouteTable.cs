using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Turbo.WebApi;

/// <summary>
/// The routes of route sets as the web host would map them, read without listening: what the
/// hotel's API document is written from at build time.
/// </summary>
public static class WebApiRouteTable
{
    /// <summary>Every route of the documented sets among <paramref name="sets"/>, whether or not the set is turned on.</summary>
    public static async Task<IReadOnlyList<RouteEndpoint>> OfDocumentedAsync(
        IEnumerable<IWebApiRoutes> sets
    )
    {
        IWebApiRoutes[] documented = [.. sets.Where(x => x.Documented)];
        var app = WebApiHost.NewBuilder(documented, NullLoggerFactory.Instance).Build();

        await using (app.ConfigureAwait(false))
        {
            foreach (var set in documented)
                set.Map(app);

            return
            [
                .. ((IEndpointRouteBuilder)app)
                    .DataSources.SelectMany(x => x.Endpoints)
                    .OfType<RouteEndpoint>(),
            ];
        }
    }
}
