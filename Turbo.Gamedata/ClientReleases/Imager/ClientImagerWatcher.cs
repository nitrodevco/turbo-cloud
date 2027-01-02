using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary>
/// Looks every minute whether the imager still draws from where the hotel has its artwork
/// (<see cref="ClientImager.RefreshAsync"/>). A publish, a target and the client's variables each
/// move it, the setup does so from another process, and the imager reads none of them itself.
/// </summary>
internal sealed class ClientImagerWatcher(
    ClientImager imager,
    TimeProvider time,
    ILogger<ClientImagerWatcher> logger
) : BackgroundService
{
    private static readonly TimeSpan LOOK = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(LOOK, time, stoppingToken).ConfigureAwait(false);

            try
            {
                await imager.RefreshAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Looking where the imager draws from failed");
            }
        }
    }
}
