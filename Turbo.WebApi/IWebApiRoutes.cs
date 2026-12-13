using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Turbo.WebApi;

/// <summary>
/// One project's routes on the hotel's web host (<see cref="WebApiHost"/>): the public API under
/// <c>/api/public</c>, the admin panel's under <c>/api/admin</c>, the gamedata files under
/// <c>/gamedata</c>. A project registers one as a singleton and keeps its endpoints in its own
/// <c>Api</c> folder; the host listens once and maps every enabled set.
/// </summary>
public interface IWebApiRoutes
{
    /// <summary>What the routes are, for the host's log line: <c>admin API</c>.</summary>
    string Name { get; }

    /// <summary>Whether the hotel serves these routes. A set that is off is not mapped at all.</summary>
    bool Enabled { get; }

    /// <summary>
    /// Whether any of the routes is in the hotel's API document (carries an <c>ApiDoc</c>). The
    /// document's build maps these sets only, on or off, and never listens.
    /// </summary>
    bool Documented { get; }

    /// <summary>
    /// What the routes need of the web host's own services: a named CORS policy, a rate limit
    /// policy. A name is the set's own, as every set shares the one host.
    /// </summary>
    void AddServices(IServiceCollection services);

    /// <summary>
    /// Maps the routes onto the host's root, each under the set's own prefix. Whatever applies to
    /// the set alone (its CORS policy, a session filter) goes on its group, never on the host.
    /// </summary>
    void Map(IEndpointRouteBuilder root);
}
