using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Admin.Catalog;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A catalog page as a pack's item: made whole the one way, whether it comes from a pack's list
/// or from the hotel's rows, so a page the hotel keeps as its pack has it reads back equal. What
/// the editor decides for itself as it saves an offer (<c>CatalogEditService.Apply</c>: a
/// membership is no gift, what is given once is bought one at a time, a second price of nothing
/// has no currency, only an item's product names a furni) is decided the same here, or a pack
/// that says otherwise would differ from its own row for ever.
/// </summary>
internal static class CatalogPageContentItems
{
    /// <summary>The rank everyone has, which a page is everyone's at.</summary>
    private const int EVERYONE = 1;

    /// <summary>
    /// The page made whole: trimmed, with what a pack may leave out filled in. Its icon is the
    /// file hashed <paramref name="iconHash"/> when there is one, else the number it names.
    /// Throws <see cref="ArgumentException"/> for an offer priced in what is no currency.
    /// </summary>
    public static CatalogPageContentItem Whole(CatalogPageContentItem item, string? iconHash) =>
        new(
            (item.Name ?? string.Empty).Trim(),
            Said(item.Parent),
            (item.Title ?? string.Empty).Trim(),
            Said(item.Layout) ?? CatalogPageBuilders.FURNI_LINE_LAYOUT,
            iconHash is null ? item.Icon ?? 0 : null,
            iconHash,
            // A layout reads its pictures and texts by their place: none is trimmed or dropped.
            [.. (item.Images ?? []).Select(x => x ?? string.Empty)],
            [.. (item.Texts ?? []).Select(x => x ?? string.Empty)],
            item.Display ?? CatalogPageDisplay.Regular,
            item.FolderOnly ?? false,
            item.MinRank ?? EVERYONE,
            Said(item.RequiredNode),
            [.. (item.Offers ?? []).Select(x => Whole(x))]
        );

    /// <summary>One of the hotel's pages as a pack would hold it, under the page named <paramref name="parent"/>.</summary>
    public static CatalogPageContentItem Of(
        CatalogPageEntity page,
        string? parent,
        string? iconHash,
        IEnumerable<CatalogPageContentOffer> offers
    ) =>
        Whole(
            new CatalogPageContentItem(
                page.Name,
                parent,
                page.Localization,
                page.Layout,
                page.Icon,
                null,
                [.. page.ImageData ?? []],
                [.. page.TextData ?? []],
                page.Display,
                page.FolderOnly,
                page.MinRank,
                page.RequiredNode,
                [.. offers]
            ),
            iconHash
        );

    /// <summary>
    /// One of the hotel's offers as a pack would hold it: its currency by its key and its furni
    /// by their classnames, which <paramref name="classNameOf"/> gives for a definition's id.
    /// </summary>
    public static CatalogPageContentOffer Of(
        CatalogOfferEntity offer,
        IReadOnlyDictionary<int, string> currencies,
        Func<int, string?> classNameOf
    ) =>
        Whole(
            new CatalogPageContentOffer(
                offer.LocalizationId,
                offer.CostCredits,
                offer.CurrencyTypeId is { } currency
                    ? currencies.GetValueOrDefault(currency)
                    : null,
                offer.CostCurrency,
                offer.CanGift,
                offer.CanBundle,
                offer.ClubLevel,
                offer.Visible,
                offer.ClubGiftDaysRequired,
                [
                    .. (offer.Products ?? [])
                        .OrderBy(x => x.Id)
                        .Select(x => new CatalogPageContentProduct(
                            x.ProductType,
                            x.FurnitureDefinitionEntityId is { } definition
                                ? classNameOf(definition)
                                : null,
                            x.ExtraParam,
                            x.Quantity,
                            x.SubscriptionType,
                            x.SubscriptionDays
                        )),
                ]
            )
        );

    /// <summary>Whether two offers, each whole, are the same offer.</summary>
    public static bool Same(CatalogPageContentOffer a, CatalogPageContentOffer b) =>
        a with { Products = null } == b with { Products = null }
        && (a.Products ?? []).SequenceEqual(b.Products ?? []);

    /// <summary>Whether an offer gives a membership, which is sold on its own and made one at a time.</summary>
    public static bool IsMembership(CatalogPageContentOffer offer) =>
        (offer.Products ?? []).Any(x => x.Type == ProductType.HabboClub);

    private static CatalogPageContentOffer Whole(CatalogPageContentOffer offer)
    {
        ImmutableArray<CatalogPageContentProduct> products =
        [
            .. (offer.Products ?? []).Select(x => Whole(x)),
        ];
        var membership = products.Any(x => x.Type == ProductType.HabboClub);
        var once =
            membership
            || products.Any(x =>
                x.Type is ProductType.Badge or ProductType.Robot or ProductType.Pet
            );
        var points = offer.Points is > 0 and var charged ? charged : (int?)null;

        return new CatalogPageContentOffer(
            // Named by what it gives first, as the editor names an offer given no name.
            Said(offer.Name) ?? (products is [{ Furni: { } furni }, ..] ? furni : string.Empty),
            offer.Credits ?? 0,
            points is null ? null : CurrencyOf(offer.Currency),
            points,
            (offer.CanGift ?? true) && !membership,
            (offer.CanBundle ?? true) && !once,
            offer.ClubLevel ?? 0,
            offer.Visible ?? true,
            offer.ClubGiftDays,
            products
        );
    }

    private static CatalogPageContentProduct Whole(CatalogPageContentProduct product)
    {
        var type = product.Type ?? ProductType.Floor;
        var membership = type == ProductType.HabboClub;

        return new CatalogPageContentProduct(
            type,
            type is ProductType.Floor or ProductType.Wall or ProductType.Robot or ProductType.Pet
                ? Said(product.Furni)
                : null,
            Said(product.Param),
            product.Amount ?? 1,
            membership ? product.Subscription : null,
            membership ? product.Days ?? 0 : null
        );
    }

    /// <summary>A currency's key as <see cref="CurrencyKeys"/> writes it; null for none.</summary>
    private static string? CurrencyOf(string? key) =>
        Said(key) is not { } said ? null
        : CurrencyKeys.KindOf(said) is { } kind ? CurrencyKeys.KeyOf(kind)
        : throw new ArgumentException(
            $"{said} is no currency: an offer's second price is in one such as activity_points:5."
        );

    /// <summary>What a field says, trimmed; null when it says nothing.</summary>
    private static string? Said(string? value) =>
        value?.Trim() is { Length: > 0 } said ? said : null;
}
