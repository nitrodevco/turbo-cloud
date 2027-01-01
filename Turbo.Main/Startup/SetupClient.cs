using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;

namespace Turbo.Main.Startup;

/// <summary>
/// The part of <c>Turbo.Main setup</c> that has the running server build and publish its client
/// (<c>--client</c>), from the repository and to the folder the setup script names. What the panel
/// has already stays: both are the panel's once they are there.
/// </summary>
internal static class SetupClient
{
    /// <summary>What the panel finds the folder under.</summary>
    private const string FOLDER_TARGET = "This server";

    /// <summary>The server's own changes, in the histories the hotel keeps: there may be no player yet.</summary>
    private static readonly PlayerId SERVER = new(0);

    /// <exception cref="ArgumentException">It can't be built from that repository.</exception>
    public static async Task ApplyAsync(
        IServiceProvider services,
        SetupClientFile source,
        SetupConsole console,
        CancellationToken ct
    )
    {
        var client = services.GetRequiredService<IClientReleaseService>();

        console.Say();

        // No public URL: the address may not work before the install is done, and a deploy that has
        // one waits for it.
        if ((await client.ListTargetsAsync(ct).ConfigureAwait(false)).Count == 0)
        {
            await client
                .CreateTargetAsync(
                    new PublishTargetEdit
                    {
                        Name = FOLDER_TARGET,
                        Protocol = PublishProtocol.Folder,
                        RemotePath = source.Folder,
                    },
                    ct
                )
                .ConfigureAwait(false);
            console.Say($"The client is published to {source.Folder}");
        }

        var repository = await client.GetRepositoryAsync(ct).ConfigureAwait(false);

        if (repository is null)
        {
            await SaveRepositoryAsync(client, source, ct).ConfigureAwait(false);
            console.Say($"The client is built from {source.Repository}, branch {source.Branch}");

            if (source.DeployOnPush)
                await TurnOnAsync(services, nameof(ClientUpdateConfig.DeployOnPush), ct)
                    .ConfigureAwait(false);
        }

        if (source.Imager)
        {
            await TurnOnAsync(services, nameof(ClientUpdateConfig.BuildImager), ct)
                .ConfigureAwait(false);
            console.Say("Its imager is built with it");
        }

        await client.AskForBuildAsync(ct).ConfigureAwait(false);
        console.Say(
            $"The running server builds the client from the branch {repository?.Branch ?? source.Branch} within a minute or so, and publishes it. Follow it in the admin panel, under Client."
        );
    }

    private static Task TurnOnAsync(
        IServiceProvider services,
        string option,
        CancellationToken ct
    ) =>
        services
            .GetRequiredService<IServerSettings>()
            .SaveAsync(
                ConfigurationPath.Combine(ClientUpdateConfig.SECTION_NAME, option),
                JsonSerializer.Serialize(true),
                SERVER,
                ct
            );

    private static async Task SaveRepositoryAsync(
        IClientReleaseService client,
        SetupClientFile source,
        CancellationToken ct
    )
    {
        try
        {
            await client
                .SaveRepositoryAsync(
                    new ClientRepositoryEdit { Url = source.Repository, Branch = source.Branch },
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new ArgumentException(
                $"The client can't be built from {source.Repository}: {ex.Message} Set its repository in the admin panel, under Client.",
                ex
            );
        }
    }
}
