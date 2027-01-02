using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Turbo.Gamedata.ClientReleases.Building;
using Turbo.Gamedata.ClientReleases.Imager;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases;

namespace Turbo.Gamedata.ClientReleases;

internal static class ClientReleaseRegistration
{
    /// <summary>How long one look at a published page may take; the check asks again until its own time is up.</summary>
    private static readonly TimeSpan PAGE_TIMEOUT = TimeSpan.FromSeconds(10);

    internal static IServiceCollection AddClientReleases(
        this IServiceCollection services,
        HostApplicationBuilder builder
    )
    {
        services.Configure<ClientUpdateConfig>(
            builder.Configuration.GetSection(ClientUpdateConfig.SECTION_NAME)
        );
        services.AddHttpClient(ClientPageCheck.HTTP_CLIENT, http => http.Timeout = PAGE_TIMEOUT);
        services.AddSingleton<ClientReleaseStore>();
        services.AddSingleton<ClientPageCheck>();
        services.AddSingleton<ClientReload>();
        services.AddSingleton<ClientDeployRun>();
        services.AddSingleton(_ => BuildCommands.OfThisServer());
        services.AddSingleton<ClientGit>();
        services.AddSingleton<ClientRepositorySealer>();
        services.AddSingleton<ClientRepositories>();
        services.AddSingleton<ImagerSettings>();
        services.AddSingleton<ClientImager>();
        services.AddSingleton<ClientSourceBuild>();
        services.AddSingleton<ClientReleaseService>();
        services.AddSingleton<IClientReleaseService>(sp =>
            sp.GetRequiredService<ClientReleaseService>()
        );
        services.AddHostedService(sp => sp.GetRequiredService<ClientReleaseService>());
        services.AddHostedService<ClientRepositoryWatcher>();
        services.AddHostedService<ClientImagerWatcher>();

        return services;
    }
}
