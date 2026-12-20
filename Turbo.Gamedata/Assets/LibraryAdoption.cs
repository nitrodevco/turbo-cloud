using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Pets;
using Turbo.Primitives.Orleans;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// Once the server has started, gives the libraries the hotel had before their numbers were
/// rows theirs: a clothing library its parts (<see cref="FigureLibraries.AdoptAsync"/>), an
/// effect library its effect (<see cref="EffectLibraries.AdoptAsync"/>), a pet library its type
/// (<see cref="PetLibraries.AdoptAsync"/>). The first start after each migration only. Whatever
/// gives one of them a number before this has run does it first itself.
/// </summary>
internal sealed class LibraryAdoption(
    IHostApplicationLifetime lifetime,
    FigureLibraries figures,
    EffectLibraries effects,
    PetLibraries pets,
    ILogger<LibraryAdoption> logger
) : IHostedService
{
    public Task StartAsync(CancellationToken ct)
    {
        lifetime.ApplicationStarted.Register(() =>
            Task.Run(async () =>
                {
                    var stopping = lifetime.ApplicationStopping;

                    try
                    {
                        await figures.AdoptAsync(stopping).ConfigureAwait(false);
                        await effects.AdoptAsync(stopping).ConfigureAwait(false);
                        await pets.AdoptAsync(stopping).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                    {
                        // The server is stopping; the next start does it.
                    }
                })
                .LogAndForget(
                    logger,
                    "giving the libraries the hotel already had their parts, effects and pet types; it is tried again when a library is kept"
                )
        );

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
