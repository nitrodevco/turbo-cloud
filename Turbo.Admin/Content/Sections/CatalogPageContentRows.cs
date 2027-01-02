using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Admin.Media;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The saved catalog as <see cref="CatalogPageContentSection"/> reads it: its pages in a pack's
/// shape, and what a pack's names are here (a page by its internal name, a currency by its key;
/// an effect, a pet and a piece of clothing through <see cref="ContentNumbers"/>).
/// It only reads; every change goes through the catalog's editor.
/// </summary>
internal sealed class CatalogPageContentRows(
    IDbContextFactory<TurboDbContext> database,
    IFurnitureDefinitionProvider definitions,
    MediaLibrary media,
    IContentNumbers numbers
)
{
    private const string CLUB_GIFT = "It has a club gift members claim.";
    private const string LIMITED = "It sells a limited series.";

    /// <summary>
    /// The pages named one of <paramref name="names"/> or numbered one of <paramref name="ids"/>,
    /// each as a pack would hold it, in id order; with both null, the hotel's own: every page
    /// that has a name. The root is no pack's page (<c>catalog-root</c> brings it).
    /// </summary>
    public async Task<List<(int Id, CatalogPageContentItem Item)>> ReadAsync(
        IReadOnlyCollection<string>? names,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var every = await db
            .CatalogPages.AsNoTracking()
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.ParentEntityId,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var nameOf = every.ToDictionary(x => x.Id, x => x.Name);
        var named = names?.ToHashSet(StringComparer.Ordinal);
        var numbered = ids?.ToHashSet();
        var chosen = every
            .Where(x =>
                x.ParentEntityId is not null
                && (
                    named is null && numbered is null
                        ? !string.IsNullOrEmpty(x.Name)
                        : numbered?.Contains(x.Id) == true
                            || (x.Name is { } name && named?.Contains(name) == true)
                )
            )
            .Select(x => x.Id)
            .ToList();

        if (chosen.Count == 0)
            return [];

        var pages = await db
            .CatalogPages.AsNoTracking()
            .Where(x => chosen.Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var offers = (await OffersAsync(db, chosen, ct).ConfigureAwait(false)).ToLookup(x =>
            x.CatalogPageEntityId
        );
        var currencies = await CurrencyKeysAsync(db, ct).ConfigureAwait(false);
        var icons = await media.UploadedCatalogIconsAsync(ct).ConfigureAwait(false);
        var toPack = (await numbers.ReadAsync(ct).ConfigureAwait(false)).ToPack();

        return
        [
            .. pages.Select(page =>
                (
                    page.Id,
                    CatalogPageContentItems.Of(
                        page,
                        page.ParentEntityId is { } parent ? nameOf.GetValueOrDefault(parent) : null,
                        icons.GetValueOrDefault(page.Icon),
                        offers[page.Id].Select(x => ItemOf(x, currencies, toPack))
                    )
                )
            ),
        ];
    }

    /// <summary>A page's offers in their order, each as a pack would hold it, with its id.</summary>
    public async Task<List<(int Id, CatalogPageContentOffer Offer)>> OffersOfAsync(
        int pageId,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var currencies = await CurrencyKeysAsync(db, ct).ConfigureAwait(false);
        var toPack = (await numbers.ReadAsync(ct).ConfigureAwait(false)).ToPack();

        return
        [
            .. (await OffersAsync(db, [pageId], ct).ConfigureAwait(false)).Select(x =>
                (x.Id, ItemOf(x, currencies, toPack))
            ),
        ];
    }

    /// <summary>
    /// Where a page can be put: the root's id, null for a catalog that has none, the id of each
    /// page by its internal name, the oldest when two share one, and the page each page is
    /// under by its id.
    /// </summary>
    public async Task<(
        int? Root,
        Dictionary<string, int> ByName,
        Dictionary<int, int?> ParentOf
    )> PlacesAsync(CancellationToken ct)
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var every = await db
            .CatalogPages.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.ParentEntityId,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var page in every)
            if (!string.IsNullOrEmpty(page.Name))
                byName.TryAdd(page.Name, page.Id);

        return (
            every.FirstOrDefault(x => x.ParentEntityId is null)?.Id,
            byName,
            every.ToDictionary(x => x.Id, x => x.ParentEntityId)
        );
    }

    /// <summary>
    /// What is on each of <paramref name="pageIds"/>: its offers' ids, and why the page can't
    /// be deleted with them when one is a club gift members claim or sells a limited series,
    /// as the editor would refuse it.
    /// </summary>
    public async Task<Dictionary<int, (List<int> OfferIds, string? Held)>> StockAsync(
        IReadOnlyCollection<int> pageIds,
        CancellationToken ct
    )
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var offers = await db
            .CatalogOffers.AsNoTracking()
            .Where(x => pageIds.Contains(x.CatalogPageEntityId))
            .Select(x => new
            {
                x.Id,
                Page = x.CatalogPageEntityId,
                Gift = x.ClubGiftDaysRequired != null,
                Limited = db.LtdSeries.Any(series =>
                    db.CatalogProducts.Any(product =>
                        product.Id == series.CatalogProductEntityId
                        && product.CatalogOfferEntityId == x.Id
                    )
                ),
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return pageIds
            .Distinct()
            .ToDictionary(
                page => page,
                page =>
                {
                    var on = offers.Where(x => x.Page == page).ToList();

                    return (
                        on.Select(x => x.Id).ToList(),
                        on.Any(x => x.Gift) ? CLUB_GIFT
                        : on.Any(x => x.Limited) ? LIMITED
                        : null
                    );
                }
            );
    }

    /// <summary>The id of each of the hotel's currencies by its key.</summary>
    public async Task<Dictionary<string, int>> CurrencyIdsAsync(CancellationToken ct)
    {
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (id, key) in await CurrencyKeysAsync(db, ct).ConfigureAwait(false))
            ids.TryAdd(key, id);

        return ids;
    }

    private CatalogPageContentOffer ItemOf(
        CatalogOfferEntity offer,
        IReadOnlyDictionary<int, string> currencies,
        ContentTranslation toPack
    ) =>
        CatalogPageContentItems.Of(
            offer,
            currencies,
            x => definitions.TryGetDefinition(x)?.Name,
            toPack
        );

    private static Task<List<CatalogOfferEntity>> OffersAsync(
        TurboDbContext db,
        IReadOnlyCollection<int> pageIds,
        CancellationToken ct
    ) =>
        db
            .CatalogOffers.AsNoTracking()
            .Include(x => x.Products)
            .Where(x => pageIds.Contains(x.CatalogPageEntityId))
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Id)
            .ToListAsync(ct);

    private static async Task<Dictionary<int, string>> CurrencyKeysAsync(
        TurboDbContext db,
        CancellationToken ct
    )
    {
        var keys = new Dictionary<int, string>();

        foreach (
            var row in await db
                .CurrencyTypes.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id,
                    x.CurrencyType,
                    x.ActivityPointType,
                })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
        {
            var key = CurrencyKeys.KeyOf(
                new CurrencyKind
                {
                    CurrencyType = row.CurrencyType,
                    ActivityPointType = row.ActivityPointType,
                }
            );

            // A row that is no currency a key names (credits with a point type) has none.
            if (CurrencyKeys.KindOf(key) is not null)
                keys[row.Id] = key;
        }

        return keys;
    }
}
