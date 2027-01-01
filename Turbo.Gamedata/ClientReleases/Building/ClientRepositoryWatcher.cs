using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// Looks at the client's repository every <see cref="ClientUpdateConfig.RepositoryCheckSeconds"/>,
/// so that a push is found wherever it is hosted, without the host having to reach this server.
/// </summary>
internal sealed class ClientRepositoryWatcher(
    ClientReleaseService client,
    IOptionsMonitor<ClientUpdateConfig> config,
    TimeProvider time,
    ILogger<ClientRepositoryWatcher> logger
) : BackgroundService
{
    /// <summary>How soon a watcher that is turned off sees that it was turned on.</summary>
    private static readonly TimeSpan TURNED_OFF = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var seconds = config.CurrentValue.RepositoryCheckSeconds;

            // The wait comes first: the server is still starting, and the client is published
            // again for its packets before anything else is (RepublishStaleAsync).
            await Task.Delay(
                    seconds > 0 ? TimeSpan.FromSeconds(seconds) : TURNED_OFF,
                    time,
                    stoppingToken
                )
                .ConfigureAwait(false);

            if (seconds <= 0)
                continue;

            try
            {
                await client.DeployPushedAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Looking for a push to the client's repository failed");
            }
        }
    }
}
