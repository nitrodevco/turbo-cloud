using System.Collections.Immutable;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Snapshots;

namespace Turbo.Primitives.Catalog;

/// <summary>
/// The page the catalogue opens on when it lists something the player has not seen there: the
/// normal catalogue's, found by the name the client opens it by (Flash
/// <c>HabboCatalog.onCatalogIndex</c>).
/// </summary>
public static class CatalogNewAdditions
{
    public const string PAGE_NAME = "new_additions";

    /// <summary>
    /// The offers on the page and on the pages under it. None in a hotel without the page, or
    /// while it or a page above it is hidden: staff set a page up before they show it.
    /// </summary>
    public static ImmutableArray<int> OffersOf(CatalogSnapshot catalog)
    {
        if (catalog.CatalogType != CatalogType.Normal)
            return [];

        var offers = ImmutableArray.CreateBuilder<int>();

        // The root is the index itself, which the client is always sent as visible.
        if (catalog.PagesById.TryGetValue(catalog.RootPageId, out var root))
            foreach (var childId in root.ChildIds)
                Collect(catalog, childId, isListed: false, offers);

        return offers.ToImmutable();
    }

    private static void Collect(
        CatalogSnapshot catalog,
        int pageId,
        bool isListed,
        ImmutableArray<int>.Builder offers
    )
    {
        if (!catalog.PagesById.TryGetValue(pageId, out var page) || !page.Visible)
            return;

        isListed |= page.Name == PAGE_NAME;

        if (isListed)
            offers.AddRange(page.OfferIds);

        foreach (var childId in page.ChildIds)
            Collect(catalog, childId, isListed, offers);
    }
}
