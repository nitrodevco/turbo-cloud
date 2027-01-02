using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// What holds a furniture definition in place: furni players have, an offer or a voucher that
/// gives it, a marketplace sale of it, a Builders Club placement, clothing bound from it, a
/// saddle a pet wears and a reward track prize. A definition any of them names is never deleted
/// by a rollback of the history (<c>GamedataHistoryService</c>).
/// </summary>
internal static class FurnitureDefinitionUse
{
    public const string IN_USE =
        "Something uses it: furni players have, an offer, a voucher, a sale, a prize or a Builders Club placement.";

    /// <summary>Which of these definitions something uses.</summary>
    public static async Task<IReadOnlySet<int>> InUseAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    )
    {
        var used = new HashSet<int>();

        if (ids.Count == 0)
            return used;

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
                    x.FurnitureDefinitionId != null && ids.Contains(x.FurnitureDefinitionId.Value)
                )
                .Select(x => x.FurnitureDefinitionId!.Value)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );

        return used;
    }
}
