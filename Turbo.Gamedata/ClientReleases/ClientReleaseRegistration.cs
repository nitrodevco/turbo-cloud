using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Turbo.Gamedata.ClientReleases.Building;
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
        // Its own time limit is a setting that changes while the server runs.
        services.AddHttpClient(ClientBuildHook.HTTP_CLIENT);
        services.AddHttpClient(ClientPageCheck.HTTP_CLIENT, http => http.Timeout = PAGE_TIMEOUT);
        services.AddSingleton<ClientReleaseStore>();
        services.AddSingleton<ClientBuildHook>();
        services.AddSingleton<ClientPageCheck>();
        services.AddSingleton<ClientReload>();
        services.AddSingleton<ClientDeployRun>();
        services.AddSingleton(_ => BuildCommands.OfThisServer());
        services.AddSingleton<ClientGit>();
        services.AddSingleton<ClientRepositorySealer>();
        services.AddSingleton<ClientRepositories>();
        services.AddSingleton<ClientSourceBuild>();
        services.AddSingleton<ClientReleaseService>();
        services.AddSingleton<IClientReleaseService>(sp =>
            sp.GetRequiredService<ClientReleaseService>()
        );
        services.AddHostedService(sp => sp.GetRequiredService<ClientReleaseService>());
        services.AddHostedService<ClientRepositoryWatcher>();

        return services;
    }
}
