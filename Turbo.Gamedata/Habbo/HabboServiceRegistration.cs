using System;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Habbo;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Habbo;

/// <summary>What reads Habbo, with the hotel's settings: <c>Turbo.Habbo</c> knows no configuration.</summary>
internal static class HabboServiceRegistration
{
    internal static IServiceCollection AddHabboClients(this IServiceCollection services)
    {
        services.AddSingleton(sp => new HabboGamedataClient(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<ILogger<HabboGamedataClient>>(),
            sp.GetRequiredService<IOptions<GamedataConfig>>().Value.Urls()
        ));
        services.AddSingleton(sp => new HabboClientService(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IAssetBundleStore>()
                .ClientOptions(sp.GetRequiredService<IOptionsMonitor<GamedataConfig>>()),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<HabboClientService>>()
        ));

        return services;
    }
}
