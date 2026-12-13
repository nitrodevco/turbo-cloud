using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Turbo.Contracts.Plugins;
using Turbo.WebApi.Configuration;

namespace Turbo.WebApi;

/// <summary>
/// The hotel's web host: one address for every HTTP route the hotel serves
/// (<see cref="WebApiHost"/>). It holds no routes of its own; the public site, the admin panel
/// and the gamedata each register an <see cref="IWebApiRoutes"/> from their own module.
/// </summary>
public sealed class WebApiModule : IHostPluginModule
{
    public string Key => "turbo-web-api";

    public void ConfigureServices(IServiceCollection services, HostApplicationBuilder builder)
    {
        services.Configure<WebApiConfig>(
            builder.Configuration.GetSection(WebApiConfig.SECTION_NAME)
        );
        services.AddHostedService<WebApiHost>();
    }
}
