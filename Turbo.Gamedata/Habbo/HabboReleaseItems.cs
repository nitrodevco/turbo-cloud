using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Gamedata.Habbo;

/// <summary>
/// The furniture of Habbo's newest release found, by kind and classname: Habbo's values as it
/// serves them now, whether or not the release was taken in. Its file is large, so it is read
/// once per release and held as the file is (<see cref="HabboFurnitureList"/>).
/// </summary>
internal sealed class HabboReleaseItems(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GamedataConfig> config
)
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private Loaded? _loaded;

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

        if (_loaded is { } loaded && loaded.Release.Id == id)
            return loaded;

        await _loading.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_loaded is { } done && done.Release.Id == id)
                return done;

            var release = await dbCtx
                .HabboReleases.AsNoTracking()
                .FirstAsync(x => x.Id == id, ct)
                .ConfigureAwait(false);

            _loaded = new Loaded(
                release.ToSnapshot(),
                HabboFurnitureList.Read(release.FurnitureData)
            );

            return _loaded;
        }
        finally
        {
            _loading.Release();
        }
    }

    /// <summary>A release's items: those held when it is the newest, else read for the caller.</summary>
    public async Task<HabboFurnitureList> OfAsync(
        HabboReleaseEntity release,
        CancellationToken ct
    ) =>
        await GetLatestAsync(ct).ConfigureAwait(false) is { } latest
        && latest.Release.Id == release.Id
            ? latest.Items
            : HabboFurnitureList.Read(release.FurnitureData);

    public sealed record Loaded(HabboReleaseSnapshot Release, HabboFurnitureList Items);
}
