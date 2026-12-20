using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Orleans;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// Once the server has started, gives the clothing libraries uploaded before parts were rows
/// theirs (<see cref="FigureLibraries.AdoptAsync"/>): the first start after the migration only.
/// Whatever gives a part a number before this has run does it first itself.
/// </summary>
internal sealed class FigureLibraryAdoption(
    IHostApplicationLifetime lifetime,
    FigureLibraries libraries,
    ILogger<FigureLibraryAdoption> logger
) : IHostedService
{
    public Task StartAsync(CancellationToken ct)
    {
        lifetime.ApplicationStarted.Register(() =>
            Task.Run(async () =>
                {
                    try
                    {
                        await libraries
                            .AdoptAsync(lifetime.ApplicationStopping)
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                        when (lifetime.ApplicationStopping.IsCancellationRequested)
                    {
                        // The server is stopping; the next start does it.
                    }
                })
                .LogAndForget(
                    logger,
                    "giving the uploaded clothing libraries their parts; it is tried again when a library is kept"
                )
        );

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
