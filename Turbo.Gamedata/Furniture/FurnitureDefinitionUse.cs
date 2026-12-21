using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// What holds a furniture definition in place: furni players have, an offer or a voucher that
/// gives it, a marketplace sale of it, a Builders Club placement, clothing bound from it, a
/// saddle a pet wears and a reward track prize. A definition any of them names is never deleted,
/// by a rollback of the history (<c>GamedataHistoryService</c>) or with a plugin's data
/// (<see cref="GamedataFurnitureService.TakeDefinitionsAsync"/>).
/// </summary>
internal static class FurnitureDefinitionUse
{
    public const string IN_USE =
        "Something uses it: furni players have, an offer, a voucher, a sale, a prize or a Builders Club placement.";

    /// <summary>
    /// Which of these definitions something uses. In an uninstall's plan, the offers on the
    /// catalog pages and the prizes of the reward tracks among <paramref name="leaving"/>
    /// (<see cref="ContentNames.Row"/>) use none: they go before the furni does.
    /// </summary>
    public static async Task<IReadOnlySet<int>> InUseAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<int> ids,
        CancellationToken ct,
        IReadOnlySet<string>? leaving = null
    )
    {
        var used = new HashSet<int>();

        if (ids.Count == 0)
            return used;

        var leavingPages = ContentNames
            .RowsOf(leaving ?? ImmutableHashSet<string>.Empty, ContentNames.CATALOG_PAGES)
            .Select(x =>
                int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                    ? id
                    : (int?)null
            )
            .OfType<int>()
            .ToList();
        var leavingTracks = ContentNames
            .RowsOf(leaving ?? ImmutableHashSet<string>.Empty, ContentNames.REWARD_TRACKS)
            .ToList();

        used.UnionWith(
            await dbCtx
                .Furnitures.Where(x => ids.Contains(x.FurnitureDefinitionEntityId))
                .Select(x => x.FurnitureDefinitionEntityId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .CatalogProducts.Where(x =>
                    x.FurnitureDefinitionEntityId != null
                    && ids.Contains(x.FurnitureDefinitionEntityId.Value)
                    && !leavingPages.Contains(x.Offer.CatalogPageEntityId)
                )
                .Select(x => x.FurnitureDefinitionEntityId!.Value)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .BuildersClubFurnitures.Where(x => ids.Contains(x.FurnitureDefinitionEntityId))
                .Select(x => x.FurnitureDefinitionEntityId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .MarketplaceOffers.Where(x => ids.Contains(x.FurnitureDefinitionEntityId))
                .Select(x => x.FurnitureDefinitionEntityId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .Vouchers.Where(x =>
                    x.FurnitureDefinitionEntityId != null
                    && ids.Contains(x.FurnitureDefinitionEntityId.Value)
                )
                .Select(x => x.FurnitureDefinitionEntityId!.Value)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .PlayerBoundClothing.Where(x => ids.Contains(x.FurnitureDefinitionEntityId))
                .Select(x => x.FurnitureDefinitionEntityId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .Pets.Where(x =>
                    x.SaddleDefinitionId != null && ids.Contains(x.SaddleDefinitionId.Value)
                )
                .Select(x => x.SaddleDefinitionId!.Value)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        used.UnionWith(
            await dbCtx
                .RewardTrackPrizes.Where(x =>
                    x.FurnitureDefinitionId != null
                    && ids.Contains(x.FurnitureDefinitionId.Value)
                    && !leavingTracks.Contains(x.RewardTrackEntity!.TrackId)
                )
                .Select(x => x.FurnitureDefinitionId!.Value)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );

        return used;
    }
}
