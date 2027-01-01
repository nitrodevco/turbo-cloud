using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Catalog.Providers;

/// <summary>
/// Keeps the recycler's levels and the classnames of their prizes, and looks each classname up
/// on every read, so a furni the hotel gets later is a prize from then on and one it loses stops
/// being one, without a reload. A prize whose level has no row has no odds and is never read.
/// </summary>
internal sealed class RecyclerPrizeProvider(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IFurnitureDefinitionProvider definitions,
    ILogger<IRecyclerPrizeProvider> logger
) : IRecyclerPrizeProvider
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;
    private readonly IFurnitureDefinitionProvider _definitions = definitions;
    private readonly ILogger<IRecyclerPrizeProvider> _logger = logger;

    // Replaced whole on a reload, so a reload that fails keeps the table the server ran on.
    private ImmutableArray<(int Level, int Odds, ImmutableArray<string> Furni)> _levels = [];

    public ImmutableArray<RecyclerPrizeLevelSnapshot> GetPrizeLevels() =>
        [
            .. _levels
                .Select(level => new RecyclerPrizeLevelSnapshot
                {
                    Level = level.Level,
                    Odds = level.Odds,
                    Prizes =
                    [
                        .. level
                            .Furni.Select(_definitions.TryGetDefinitionByName)
                            .OfType<FurnitureDefinitionSnapshot>()
                            .Select(x => new RecyclerPrizeSnapshot
                            {
                                ProductCode = x.Name,
                                ProductType = x.ProductType,
                                SpriteId = x.SpriteId,
                                DefinitionId = x.Id,
                            }),
                    ],
                })
                .Where(x => !x.Prizes.IsEmpty),
        ];

    public async Task ReloadAsync(CancellationToken ct)
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var levels = await dbCtx
            .RecyclerLevels.AsNoTracking()
            .OrderBy(x => x.Level)
            .Select(x => new { x.Level, x.Odds })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var prizes = (
            await dbCtx
                .RecyclerPrizes.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => new { x.Level, x.Furni })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToLookup(x => x.Level, x => x.Furni);

        _levels =
        [
            .. levels.Select(x =>
                (
                    x.Level,
                    // A roll of one in less than one is no roll at all.
                    Math.Max(1, x.Odds),
                    prizes[x.Level].ToImmutableArray()
                )
            ),
        ];

        _logger.LogInformation(
            "Loaded the recycler's prize table: Levels={Levels}, Prizes={Prizes}",
            _levels.Length,
            _levels.Sum(x => x.Furni.Length)
        );
    }
}
