using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Gamedata.Habbo;

/// <summary>
/// The furniture of Habbo's newest release found, by kind and classname: Habbo's values as it
/// serves them now, whether or not the release was taken in, in the hotel's numbers
/// (<see cref="HabboItemNumbers"/>), as an import takes them. Its file is large, so it is read once
/// per release and held as the file is (<see cref="HabboFurnitureList"/>), until one of Habbo's
/// pieces or effects is given a number of its own (<see cref="Forget"/>).
/// </summary>
internal sealed class HabboReleaseItems(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GamedataConfig> config
)
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private Loaded? _loaded;
    private int _numbers;

    /// <summary>
    /// The items are read again when next asked for: the hotel now knows one of Habbo's pieces or
    /// effects by another number than those they were read in.
    /// </summary>
    public void Forget() => Interlocked.Increment(ref _numbers);

    /// <summary>The newest release's items; null before Habbo was first checked.</summary>
    public async Task<Loaded?> GetLatestAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var domain = config.Value.HabboDomain;
        var latestId = await dbCtx
            .HabboReleases.Latest(domain)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (latestId is not { } id)
            return null;

        var numbers = Volatile.Read(ref _numbers);

        if (_loaded is { } loaded && loaded.Release.Id == id && loaded.Numbers == numbers)
            return loaded;

        await _loading.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_loaded is { } done && done.Release.Id == id && done.Numbers == numbers)
                return done;

            var release = await dbCtx
                .HabboReleases.AsNoTracking()
                .FirstAsync(x => x.Id == id, ct)
                .ConfigureAwait(false);

            _loaded = new Loaded(
                release.ToSnapshot(),
                HabboFurnitureList.Read(
                    release.FurnitureData,
                    await HabboItemNumbers.LoadAsync(dbCtx, ct).ConfigureAwait(false)
                ),
                numbers
            );

            return _loaded;
        }
        finally
        {
            _loading.Release();
        }
    }

    /// <summary>
    /// A release's items, those held when it is the newest, in the hotel's numbers as they are
    /// now: another server may have given one of Habbo's pieces another since they were held.
    /// </summary>
    public async Task<HabboFurnitureList> OfAsync(HabboReleaseEntity release, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var numbers = await HabboItemNumbers.LoadAsync(dbCtx, ct).ConfigureAwait(false);

        return
            await GetLatestAsync(ct).ConfigureAwait(false) is { } latest
            && latest.Release.Id == release.Id
            ? latest.Items.In(numbers)
            : HabboFurnitureList.Read(release.FurnitureData, numbers);
    }

    /// <param name="Numbers">Which reading of the hotel's numbers the items are in.</param>
    public sealed record Loaded(
        HabboReleaseSnapshot Release,
        HabboFurnitureList Items,
        int Numbers
    );
}
