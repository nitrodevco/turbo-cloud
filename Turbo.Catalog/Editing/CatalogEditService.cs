using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Extensions;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Messages.Outgoing.Catalog;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Catalog.Editing;

/// <summary>
/// <see cref="ICatalogEditService"/> over the catalog tables. The catalog is not grain state:
/// the snapshot providers read these rows when they load, so an edit is a write here and goes
/// live on the next <see cref="PublishAsync"/>. Every edit is checked against what the purchase
/// path needs (a furni product names a definition of its type, a currency price names an
/// activity-point currency), and what other rows lean on is not deleted from under them.
/// </summary>
public sealed partial class CatalogEditService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IFurnitureDefinitionProvider definitions,
    ICatalogSnapshotProvider<NormalCatalog> normalCatalog,
    ICatalogSnapshotProvider<BuildersClubCatalog> buildersClubCatalog,
    ISessionGateway sessions,
    IGrainFactory grainFactory,
    ILogger<ICatalogEditService> logger,
    IGamedataFileService? gamedataFiles = null,
    TimeProvider? time = null
) : ICatalogEditService
{
    public const int TEXT_MAX_LENGTH = 50;
    public const int LOCALIZATION_ID_MAX_LENGTH = 512;
    public const int EXTRA_PARAM_MAX_LENGTH = 512;
    public const int LAYOUT_SLOTS_MAX = 20;
    public const int LAYOUT_SLOT_MAX_LENGTH = 2000;
    public const int PRICE_MAX = 1_000_000_000;
    public const int QUANTITY_MAX = 100;
    public const int CLUB_LEVEL_MAX = 2;
    public const int SUBSCRIPTION_DAYS_MAX = 3650;

    /// <summary>The most furni one Builders Club upgrade adds to the limit.</summary>
    public const int FURNI_LIMIT_INCREASE_MAX = 100_000;
    public const int GIFT_DAYS_MAX = 36500;
    public const int LIMITED_TOTAL_MAX = 1_000_000;
    public const int RAFFLE_WINDOW_MAX = 3600;

    /// <summary>What one offer gives at most: Habbo's room bundles give a badge and thirty-odd furni.</summary>
    public const int PRODUCTS_MAX = 100;

    public const int FEATURED_TITLE_MAX_LENGTH = 100;
    public const int FEATURED_IMAGE_MAX_LENGTH = 255;
    public const int FEATURED_VALUE_MAX_LENGTH = 100;

    /// <summary>
    /// What a pet offer's name key starts with, before <c>pet</c> and its type, as the hotel's
    /// own pet offers are named.
    /// </summary>
    private const string PET_NAME_PREFIX = "a0 ";

    /// <summary>Why a club gift is not deleted: members claim it, and it is what they claimed.</summary>
    private const string CLUB_GIFT_STAYS =
        "This is a club gift members claim; hide it instead of deleting it.";

    /// <summary>The name key of a bot offer whose bot is named by no item.</summary>
    private const string BOT_NAME = "bot";

    /// <summary>Days in a month of membership, as the club window counts them.</summary>
    private const int DAYS_PER_MONTH = 31;

    private int _unpublished;

    public int UnpublishedChanges => Volatile.Read(ref _unpublished);

    public async Task<CatalogEditResult> CreatePageAsync(
        PlayerId editor,
        int parentId,
        CatalogPageDraft draft,
        CancellationToken ct
    )
    {
        if (CheckPage(draft) is { } refused)
            return refused;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var parent = await db
            .CatalogPages.FirstOrDefaultAsync(x => x.Id == parentId, ct)
            .ConfigureAwait(false);

        if (parent is null)
            return CatalogEditResult.Refused("The page to put it under is gone.");

        if (parent.ParentEntityId is null && draft.Display.IsInBuildersClub())
            return TabInBuildersClub;

        var last = await db
            .CatalogPages.Where(x => x.ParentEntityId == parentId)
            .MaxAsync(x => (int?)x.SortOrder, ct)
            .ConfigureAwait(false);
        var page = new CatalogPageEntity
        {
            ParentEntityId = parentId,
            SortOrder = (last ?? -1) + 1,
            Localization = string.Empty,
            Icon = 0,
            Layout = string.Empty,
            Display = draft.Display,
        };

        Apply(page, draft);
        db.CatalogPages.Add(page);
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"added the page {page.Localization}", page.Id, changes);
    }

    public async Task<CatalogEditResult> CreateRootAsync(
        PlayerId editor,
        CatalogPageDraft draft,
        CancellationToken ct
    )
    {
        if (CheckPage(draft) is { } refused)
            return refused;

        // Both catalogs are cut from under the one root, and the normal one always holds it.
        if (draft.Display != CatalogPageDisplay.Regular)
            return CatalogEditResult.Refused("The catalog's root is a page of the normal catalog.");

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        if (await db.CatalogPages.AnyAsync(x => x.ParentEntityId == null, ct).ConfigureAwait(false))
            return CatalogEditResult.Refused("The catalog has a root already.");

        var page = new CatalogPageEntity
        {
            ParentEntityId = null,
            SortOrder = 0,
            Localization = string.Empty,
            Icon = 0,
            Layout = string.Empty,
            Display = draft.Display,
        };

        Apply(page, draft);
        db.CatalogPages.Add(page);
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"added the root page {page.Localization}", page.Id, changes);
    }

    public async Task<CatalogEditResult> UpdatePageAsync(
        PlayerId editor,
        int pageId,
        CatalogPageDraft draft,
        CancellationToken ct
    )
    {
        if (CheckPage(draft) is { } refused)
            return refused;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var page = await db
            .CatalogPages.FirstOrDefaultAsync(x => x.Id == pageId, ct)
            .ConfigureAwait(false);

        if (page is null)
            return CatalogEditResult.Refused("That page is gone.");

        if (
            await CheckDisplayAsync(db, page, draft.Display, ct).ConfigureAwait(false) is
            { } refusedDisplay
        )
            return refusedDisplay;

        Apply(page, draft);
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"saved the page {page.Localization}", pageId, changes);
    }

    public async Task<CatalogEditResult> MovePageAsync(
        PlayerId editor,
        int pageId,
        int parentId,
        int index,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var pages = await db
            .CatalogPages.Select(x => new
            {
                x.Id,
                x.ParentEntityId,
                x.Display,
            })
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);

        if (!pages.TryGetValue(pageId, out var page))
            return CatalogEditResult.Refused("That page is gone.");

        if (page.ParentEntityId is null)
            return CatalogEditResult.Refused("The catalog's root stays where it is.");

        if (!pages.TryGetValue(parentId, out var parent))
            return CatalogEditResult.Refused("The page to put it under is gone.");

        if (parent.ParentEntityId is null && page.Display.IsInBuildersClub())
            return TabInBuildersClub;

        // Under itself, or under anything below it, would cut it off from the tree.
        for (int? at = parentId; at is { } id; at = pages[id].ParentEntityId)
        {
            if (id == pageId)
                return CatalogEditResult.Refused("A page can't go under itself.");
        }

        var siblings = await db
            .CatalogPages.Where(x => x.ParentEntityId == parentId && x.Id != pageId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Localization)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var moved = await db.CatalogPages.FirstAsync(x => x.Id == pageId, ct).ConfigureAwait(false);

        moved.ParentEntityId = parentId;
        siblings.Insert(Math.Clamp(index, 0, siblings.Count), moved);

        // Numbered afresh, so the order is the one asked for whatever the old numbers were.
        for (var i = 0; i < siblings.Count; i++)
            siblings[i].SortOrder = i;

        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"moved the page {moved.Localization}", pageId, changes);
    }

    public async Task<CatalogEditResult> DeletePageAsync(
        PlayerId editor,
        int pageId,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var page = await db
            .CatalogPages.FirstOrDefaultAsync(x => x.Id == pageId, ct)
            .ConfigureAwait(false);

        if (page is null)
            return CatalogEditResult.Refused("That page is gone.");

        if (page.ParentEntityId is null)
            return CatalogEditResult.Refused("The catalog's root can't be deleted.");

        if (
            await db
                .CatalogPages.AnyAsync(x => x.ParentEntityId == pageId, ct)
                .ConfigureAwait(false)
        )
            return CatalogEditResult.Refused("Move or delete the pages under it first.");

        // Deleting the page would delete its offers with it, and with them whatever was bought.
        if (
            await db
                .CatalogOffers.AnyAsync(x => x.CatalogPageEntityId == pageId, ct)
                .ConfigureAwait(false)
        )
            return CatalogEditResult.Refused("Move or delete its offers first.");

        db.CatalogPages.Remove(page);
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"deleted the page {page.Localization}", pageId, changes);
    }

    public async Task<CatalogEditResult> CreateOfferAsync(
        PlayerId editor,
        CatalogOfferDraft draft,
        CancellationToken ct
    )
    {
        if (Gives(draft) is not { } gives)
            return CatalogEditResult.Refused("Say what the offer gives.");

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        if (await CheckOfferAsync(db, draft, null, ct).ConfigureAwait(false) is { } refused)
            return refused;

        var offer = new CatalogOfferEntity
        {
            CatalogPageEntityId = draft.PageId,
            LocalizationId = string.Empty,
            CostCredits = 0,
            CostCurrency = 0,
            CanGift = true,
            CanBundle = true,
            ClubLevel = 0,
            Visible = true,
            SortOrder = await NextOfferPlaceAsync(db, draft.PageId, ct).ConfigureAwait(false),
            Page = null!,
        };

        Apply(offer, draft, null);
        db.CatalogOffers.Add(offer);

        foreach (var product in gives)
            db.CatalogProducts.Add(NewProduct(offer, product));

        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"added the offer {offer.LocalizationId}", offer.Id, changes);
    }

    public async Task<CatalogEditResult> UpdateOfferAsync(
        PlayerId editor,
        int offerId,
        CatalogOfferDraft draft,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var offer = await db
            .CatalogOffers.Include(x => x.Page)
            .Include(x => x.Products)
            .FirstOrDefaultAsync(x => x.Id == offerId, ct)
            .ConfigureAwait(false);

        if (offer is null)
            return CatalogEditResult.Refused("That offer is gone.");

        if (await CheckOfferAsync(db, draft, offer, ct).ConfigureAwait(false) is { } refused)
            return refused;

        if (Gives(draft) is { } gives)
        {
            var products = (offer.Products ?? []).OrderBy(x => x.Id).ToList();

            // One product on its own changes the offer's one product, as it always has; the
            // whole list is what replaces several.
            if (draft.Products is null && products.Count != 1)
                return CatalogEditResult.Refused(
                    "This offer gives several things; what it gives can't be changed here."
                );

            var productIds = products.Select(x => x.Id).ToList();
            var limited = await db
                .LtdSeries.Where(x => productIds.Contains(x.CatalogProductEntityId))
                .Select(x => x.CatalogProductEntityId)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            // A limited series is sold as one item: swapping the item, or giving more with it,
            // would sell the rest of the series as something else.
            if (
                limited.Count > 0
                && (
                    gives.Count != products.Count
                    || products
                        .Zip(gives)
                        .Any(x =>
                            limited.Contains(x.First.Id)
                            && (
                                x.First.ProductType != x.Second.Type
                                || x.First.FurnitureDefinitionEntityId != x.Second.DefinitionId
                            )
                        )
                )
            )
                return CatalogEditResult.Refused(
                    "This offer sells a limited series; the item it gives can't be changed."
                );

            // Each product takes the place of the one saved in its place, so a row that leans on
            // a product keeps it; what is left over goes.
            for (var i = 0; i < gives.Count; i++)
            {
                if (i < products.Count)
                    Apply(products[i], gives[i]);
                else
                    db.CatalogProducts.Add(NewProduct(offer, gives[i]));
            }

            db.CatalogProducts.RemoveRange(products.Skip(gives.Count));
        }

        // Moved onto another page, it goes last there.
        if (offer.CatalogPageEntityId != draft.PageId)
            offer.SortOrder = await NextOfferPlaceAsync(db, draft.PageId, ct).ConfigureAwait(false);

        Apply(offer, draft, offer);
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"saved the offer {offer.LocalizationId}", offerId, changes);
    }

    public async Task<CatalogEditResult> MoveOfferAsync(
        PlayerId editor,
        int offerId,
        int pageId,
        int index,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var offer = await db
            .CatalogOffers.Include(x => x.Products)
            .FirstOrDefaultAsync(x => x.Id == offerId, ct)
            .ConfigureAwait(false);

        if (offer is null)
            return CatalogEditResult.Refused("That offer is gone.");

        var display = await DisplayOfAsync(db, pageId, ct).ConfigureAwait(false);

        if (display is null)
            return CatalogEditResult.Refused("The page to put it on is gone.");

        // Moved, it is what it was: the page has to sell it as saving it there would.
        if (
            await CheckNormalOnlyAsync(
                    db,
                    display.Value.IsIn(CatalogType.Normal),
                    offer.ClubGiftDaysRequired is not null,
                    offer.Products?.Any(x => x.SubscriptionType is not null) == true,
                    offer,
                    ct
                )
                .ConfigureAwait(false) is
            { } refused
        )
            return refused;

        var from = offer.CatalogPageEntityId;
        var siblings = await OffersOnAsync(db, pageId, offerId, ct).ConfigureAwait(false);

        offer.CatalogPageEntityId = pageId;
        siblings.Insert(Math.Clamp(index, 0, siblings.Count), offer);

        // Numbered afresh, so the order is the one asked for whatever the old numbers were; the
        // page it left closes the gap.
        Renumber(siblings);

        if (from != pageId)
            Renumber(await OffersOnAsync(db, from, offerId, ct).ConfigureAwait(false));

        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"moved the offer {offer.LocalizationId}", offerId, changes);
    }

    /// <summary>A page's offers in the order it lists them, but for <paramref name="exceptId"/>.</summary>
    private static Task<List<CatalogOfferEntity>> OffersOnAsync(
        TurboDbContext db,
        int pageId,
        int exceptId,
        CancellationToken ct
    ) =>
        db
            .CatalogOffers.Where(x => x.CatalogPageEntityId == pageId && x.Id != exceptId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Id)
            .ToListAsync(ct);

    private static void Renumber(List<CatalogOfferEntity> offers)
    {
        for (var i = 0; i < offers.Count; i++)
            offers[i].SortOrder = i;
    }

    /// <summary>The place after the last offer on a page.</summary>
    private static async Task<int> NextOfferPlaceAsync(
        TurboDbContext db,
        int pageId,
        CancellationToken ct
    ) =>
        (
            await db
                .CatalogOffers.Where(x => x.CatalogPageEntityId == pageId)
                .MaxAsync(x => (int?)x.SortOrder, ct)
                .ConfigureAwait(false)
            ?? -1
        ) + 1;

    public async Task<CatalogEditResult> SaveFeaturedItemsAsync(
        PlayerId editor,
        IReadOnlyList<CatalogFeaturedItemDraft> items,
        CancellationToken ct
    )
    {
        if (CheckFeaturedItems(items) is { } refused)
            return CatalogEditResult.Refused(refused);

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // An offer the client is sent to that is not there opens nothing.
        var offerIds = items
            .Where(x => x.Type == CatalogFrontPageItemType.Offer)
            .Select(x => int.Parse(x.Value.Trim(), CultureInfo.InvariantCulture))
            .ToList();
        var found = await db
            .CatalogOffers.Where(x => offerIds.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (offerIds.Except(found).FirstOrDefault() is var missing and > 0)
            return CatalogEditResult.Refused($"There is no offer {missing}.");

        // Tracked, so the old items go and the new ones come in the one save.
        db.CatalogFeaturedItems.RemoveRange(
            await db.CatalogFeaturedItems.ToListAsync(ct).ConfigureAwait(false)
        );
        db.CatalogFeaturedItems.AddRange(
            items.Select(
                (item, i) =>
                    new CatalogFeaturedItemEntity
                    {
                        Position = i + 1,
                        Title = item.Title.Trim(),
                        Image = item.Image.Trim(),
                        Type = item.Type,
                        Value = item.Value.Trim(),
                        ExpiresAt = item.ExpiresAtUtc,
                    }
            )
        );
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, "saved the front page's featured items", 0, changes);
    }

    /// <summary>
    /// A featured item the client can draw and open: a title, a picture path that fits, what it
    /// opens named the way the client looks it up, and an end that is still to come.
    /// </summary>
    public string? CheckFeaturedItems(IReadOnlyList<CatalogFeaturedItemDraft> items) =>
        items.Count > CatalogPageLayouts.FEATURED_ITEMS_MAX
            ? $"The front page shows {CatalogPageLayouts.FEATURED_ITEMS_MAX} featured items at most."
            : items.Select(CheckFeaturedItem).FirstOrDefault(x => x is not null);

    private string? CheckFeaturedItem(CatalogFeaturedItemDraft item)
    {
        if (item.Title.Trim().Length is 0 or > FEATURED_TITLE_MAX_LENGTH)
            return $"Give each featured item a title of up to {FEATURED_TITLE_MAX_LENGTH} characters.";

        if (item.Image.Trim().Length > FEATURED_IMAGE_MAX_LENGTH)
            return $"A featured item's picture is a path of up to {FEATURED_IMAGE_MAX_LENGTH} characters.";

        var value = item.Value.Trim();

        if (value.Length == 0)
            return "Say what each featured item opens.";

        switch (item.Type)
        {
            case CatalogFrontPageItemType.Page:
                if (value.Length > TEXT_MAX_LENGTH || !KeyPattern().IsMatch(value))
                    return "A featured page is opened by its name: letters, digits, _ and - only.";

                break;
            case CatalogFrontPageItemType.Offer:
                if (
                    !int.TryParse(
                        value,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var id
                    )
                    || id < 1
                )
                    return "A featured offer is opened by its id.";

                break;
            case CatalogFrontPageItemType.Product:
                if (value.Length > FEATURED_VALUE_MAX_LENGTH)
                    return $"A product code is up to {FEATURED_VALUE_MAX_LENGTH} characters.";

                break;
            default:
                return "A featured item opens a page, an offer or a product.";
        }

        return
            item.ExpiresAtUtc is { } ends
            && ends <= (time ?? TimeProvider.System).GetUtcNow().UtcDateTime
            ? "A featured item ends in the future, or never."
            : null;
    }

    public async Task<CatalogEditResult> DeleteOfferAsync(
        PlayerId editor,
        int offerId,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var offer = await db
            .CatalogOffers.FirstOrDefaultAsync(x => x.Id == offerId, ct)
            .ConfigureAwait(false);

        if (offer is null)
            return CatalogEditResult.Refused("That offer is gone.");

        if (offer.ClubGiftDaysRequired is not null)
            return CatalogEditResult.Refused(CLUB_GIFT_STAYS);

        if (
            await db
                .LtdSeries.AnyAsync(x => x.CatalogProduct!.CatalogOfferEntityId == offerId, ct)
                .ConfigureAwait(false)
        )
            return CatalogEditResult.Refused(
                "This offer sells a limited series, which would go with it; hide it instead."
            );

        db.CatalogOffers.Remove(offer);
        var changes = await SaveAsync(db, ct).ConfigureAwait(false);

        return Changed(editor, $"deleted the offer {offer.LocalizationId}", offerId, changes);
    }

    public async Task<CatalogEditResult> DeleteManyAsync(
        PlayerId editor,
        string label,
        IReadOnlyCollection<int> offerIds,
        IReadOnlyCollection<int> pageIds,
        CancellationToken ct
    )
    {
        var offerSet = offerIds.ToHashSet();
        var pageSet = pageIds.ToHashSet();
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var going = await CatalogEditJournal
            .ReadGoingAsync(db, offerSet, pageSet, ct)
            .ConfigureAwait(false);

        bool Any<T>(Func<CatalogRowImage, bool> where) =>
            going.Any(x => x.Row.Type == typeof(T) && where(x.Before!));

        int Count<T>() => going.Count(x => x.Row.Type == typeof(T));

        if (Count<CatalogOfferEntity>() != offerSet.Count)
            return CatalogEditResult.Refused("An offer to delete is gone.");

        if (Count<CatalogPageEntity>() != pageSet.Count)
            return CatalogEditResult.Refused("A page to delete is gone.");

        if (
            Any<CatalogOfferEntity>(x =>
                x.Values[nameof(CatalogOfferEntity.ClubGiftDaysRequired)] is not null
            )
        )
            return CatalogEditResult.Refused(CLUB_GIFT_STAYS);

        if (Any<CatalogPageEntity>(x => x.Values[nameof(CatalogPageEntity.ParentEntityId)] is null))
            return CatalogEditResult.Refused("The catalog's root can't be deleted.");

        var step = new CatalogEditStep(label, editor, Now);

        step.Add(going);

        // In bulk, as a redo would take them away: it refuses a limited series, an offer staying
        // on one of the pages and a page staying under one.
        if (
            await CatalogEditJournal
                .RestoreAsync(db, step, towardsBefore: false, ct)
                .ConfigureAwait(false) is
            { } refused
        )
            return CatalogEditResult.Refused(refused);

        return Changed(editor, label, 0, going);
    }

    public async Task<CatalogPublishResult> PublishAsync(PlayerId editor, CancellationToken ct)
    {
        var published = Interlocked.Exchange(ref _unpublished, 0);

        ForgetHistory();

        var furniDataBefore = await FurniDataHashAsync(ct).ConfigureAwait(false);

        await normalCatalog.ReloadAsync(ct).ConfigureAwait(false);
        await buildersClubCatalog.ReloadAsync(ct).ConfigureAwait(false);

        // The furnidata carries each item's offers, which the catalog just published may have
        // moved: the client loads it again when told its new hash, and only then.
        var furniDataAfter = await FurniDataHashAsync(ct).ConfigureAwait(false);
        var online = sessions.GetOnlinePlayerIds();

        await grainFactory
            .SendComposerToPlayersAsync(
                online,
                new CatalogPublishedMessageComposer
                {
                    NewFurniDataHash = furniDataAfter != furniDataBefore ? furniDataAfter : null,
                },
                ct
            )
            .ConfigureAwait(false);

        var normal = normalCatalog.Current;
        var buildersClub = buildersClubCatalog.Current;

        logger.LogInformation(
            "Player {PlayerId} published the catalog ({Changes} changes), told {Players} players",
            editor,
            published,
            online.Count
        );

        return new CatalogPublishResult(
            normal.PagesById.Count + buildersClub.PagesById.Count,
            normal.OffersById.Count + buildersClub.OffersById.Count,
            online.Count
        );
    }

    /// <summary>
    /// The hash of the furnidata players are sent now; null when the hotel builds none, or it
    /// couldn't be built - the catalog is published all the same.
    /// </summary>
    private async Task<string?> FurniDataHashAsync(CancellationToken ct)
    {
        if (gamedataFiles is null)
            return null;

        try
        {
            return (
                await gamedataFiles
                    .GetCurrentAsync(GamedataFiles.FURNITURE_DATA, ct)
                    .ConfigureAwait(false)
            )
                .File
                .Hash;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Building the furnidata for a catalog publish failed");

            return null;
        }
    }

    public async Task<CatalogEditResult> SaveLimitedAsync(
        PlayerId editor,
        int offerId,
        CatalogLimitedDraft draft,
        CancellationToken ct
    )
    {
        if (draft.TotalQuantity is < 1 or > LIMITED_TOTAL_MAX)
            return CatalogEditResult.Refused(
                $"A limited series is 1 to {LIMITED_TOTAL_MAX:N0} items."
            );

        if (draft.RaffleWindowSeconds is < 0 or > RAFFLE_WINDOW_MAX)
            return CatalogEditResult.Refused(
                $"The raffle gathers buyers for 0 to {RAFFLE_WINDOW_MAX} seconds."
            );

        if (draft.StartsAtUtc is { } starts && draft.EndsAtUtc is { } ends && ends <= starts)
            return CatalogEditResult.Refused("The sale ends after it starts.");

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var offer = await db
            .CatalogOffers.Include(x => x.Page)
            .Include(x => x.Products)
            .FirstOrDefaultAsync(x => x.Id == offerId, ct)
            .ConfigureAwait(false);

        if (offer is null)
            return CatalogEditResult.Refused("That offer is gone.");

        // The raffle, the purchase that routes to it and the upcoming-LTD notice all read the
        // normal catalog.
        if (!offer.Page.Display.IsIn(CatalogType.Normal))
            return CatalogEditResult.Refused("Limited series are sold from the normal catalog.");

        if (offer.ClubGiftDaysRequired is not null)
            return CatalogEditResult.Refused("A club gift can't be a limited series.");

        if (
            offer.Products is not [var product]
            || product.ProductType is not (ProductType.Floor or ProductType.Wall)
        )
            return CatalogEditResult.Refused("A limited series sells one floor or wall item.");

        var series = await SeriesOfAsync(db, product.Id, ct).ConfigureAwait(false);

        if (series is null)
        {
            db.LtdSeries.Add(
                new LtdSeriesEntity
                {
                    CatalogProductEntityId = product.Id,
                    TotalQuantity = draft.TotalQuantity,
                    RemainingQuantity = draft.TotalQuantity,
                    RaffleWindowSeconds = draft.RaffleWindowSeconds,
                    IsActive = draft.Active,
                    StartsAt = draft.StartsAtUtc,
                    EndsAt = draft.EndsAtUtc,
                }
            );
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return ChangedOutsideHistory(editor, "made limited offer", offerId);
        }

        var total = draft.TotalQuantity;
        var delta = total - series.TotalQuantity;

        // One statement against the row as it is, not as it was read: the raffle sells from it
        // at any moment, and what is left moves by as much as the total, so no serial is lost
        // or given twice. Each column is set from its own old value only, as MySQL reads back
        // what a statement has already set; the total being the one read keeps the step right.
        var saved = await db
            .LtdSeries.Where(x =>
                x.Id == series.Id
                && x.TotalQuantity == series.TotalQuantity
                && x.TotalQuantity - x.RemainingQuantity <= total
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(x => x.RemainingQuantity, x => x.RemainingQuantity + delta)
                        .SetProperty(x => x.TotalQuantity, total)
                        .SetProperty(x => x.RaffleWindowSeconds, draft.RaffleWindowSeconds)
                        .SetProperty(x => x.IsActive, draft.Active)
                        .SetProperty(x => x.StartsAt, draft.StartsAtUtc)
                        .SetProperty(x => x.EndsAt, draft.EndsAtUtc),
                ct
            )
            .ConfigureAwait(false);

        if (saved == 0)
        {
            var now = await SeriesOfAsync(db, product.Id, ct).ConfigureAwait(false);

            return now is not null && now.TotalQuantity != series.TotalQuantity
                ? CatalogEditResult.Refused("The series changed meanwhile; look again and retry.")
                : CatalogEditResult.Refused(
                    $"{(now ?? series).TotalQuantity - (now ?? series).RemainingQuantity} of it are sold already; the series can't be smaller than that."
                );
        }

        // An open raffle holds the series it read; it reads it again now, so a series switched
        // off or ended stops selling without waiting for its next draw.
        await grainFactory.GetLtdRaffleGrain(series.Id).ReloadSeriesAsync(ct).ConfigureAwait(false);

        return ChangedOutsideHistory(editor, "saved the limited series of offer", offerId);
    }

    public async Task<CatalogEditResult> RemoveLimitedAsync(
        PlayerId editor,
        int offerId,
        bool withSales,
        CancellationToken ct
    )
    {
        var removed = new List<int>();
        var result = await dbCtxFactory
            .InTransactionAsync(
                async db =>
                {
                    var outcome = await RemoveLimitedAsync(db, offerId, withSales, removed, ct)
                        .ConfigureAwait(false);

                    return outcome.Saved
                        ? UnitOfWork.Commit(outcome)
                        : UnitOfWork.Rollback(outcome);
                },
                ct
            )
            .ConfigureAwait(false);

        if (!result.Saved)
            return result;

        await ForgetRafflesAsync(removed).ConfigureAwait(false);

        return ChangedOutsideHistory(
            editor,
            withSales
                ? "took the limited series and its sales off offer"
                : "took the limited series off offer",
            offerId
        );
    }

    private static async Task<CatalogEditResult> RemoveLimitedAsync(
        TurboDbContext db,
        int offerId,
        bool withSales,
        List<int> removed,
        CancellationToken ct
    )
    {
        var productIds = await db
            .CatalogProducts.Where(x => x.CatalogOfferEntityId == offerId)
            .Select(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var series = await db
            .LtdSeries.Where(x => productIds.Contains(x.CatalogProductEntityId))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (series.Count == 0)
            return CatalogEditResult.Refused("That offer is not a limited series.");

        var sold = series.Sum(x => x.TotalQuantity - x.RemainingQuantity);
        var seriesIds = series.Select(x => x.Id).ToList();

        // The serials handed out, and the raffle's record of who entered, belong to the series.
        if (
            !withSales
            && (
                sold > 0
                || await db
                    .LtdRaffleEntries.AnyAsync(x => seriesIds.Contains(x.SeriesEntityId), ct)
                    .ConfigureAwait(false)
            )
        )
            return CatalogEditResult.Refused(
                "Some of it is sold or raffled already; switch the series off, or remove it with its sales."
            );

        await RemoveSeriesAsync(db, seriesIds, ct).ConfigureAwait(false);
        removed.AddRange(seriesIds);

        return CatalogEditResult.Done(offerId);
    }

    /// <summary>
    /// Takes limited series away with the raffle's record of them: who entered, who won and the
    /// serial each was handed. The furni already handed out stays its owner's, still stamped
    /// with its serial; nothing names the series it came from. Returns how many entries went.
    /// </summary>
    private static async Task<int> RemoveSeriesAsync(
        TurboDbContext db,
        IReadOnlyCollection<int> seriesIds,
        CancellationToken ct
    )
    {
        var entries = 0;

        // A thousand at a time, so no statement carries every series of a big catalog.
        foreach (var chunk in seriesIds.Chunk(1000))
        {
            var part = chunk.ToList();

            entries += await db
                .LtdRaffleEntries.Where(x => part.Contains(x.SeriesEntityId))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);
            await db
                .LtdSeries.Where(x => part.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);
        }

        return entries;
    }

    /// <summary>
    /// Tells each removed series' raffle that it is gone, so it takes nobody else in and a batch
    /// it is gathering draws no winner: everyone in it hears they lost, and nobody is charged.
    /// The series is gone either way; a raffle that is not told still sells nothing from it.
    /// </summary>
    private async Task ForgetRafflesAsync(IReadOnlyCollection<int> seriesIds)
    {
        if (seriesIds.Count == 0)
            return;

        try
        {
            await Task.WhenAll(
                    seriesIds.Select(id =>
                        grainFactory.GetLtdRaffleGrain(id).ReloadSeriesAsync(CancellationToken.None)
                    )
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to tell the raffles of {Count} removed limited series they are gone",
                seriesIds.Count
            );
        }
    }

    /// <summary>The series a product sells, as the catalog picks it: the active one, else the newest.</summary>
    private static async Task<LtdSeriesEntity?> SeriesOfAsync(
        TurboDbContext db,
        int productId,
        CancellationToken ct
    ) =>
        (
            await db
                .LtdSeries.AsNoTracking()
                .Where(x => x.CatalogProductEntityId == productId)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .OrderByDescending(x => x.IsActive)
            .ThenByDescending(x => x.StartsAt ?? x.CreatedAt)
            .FirstOrDefault();

    /// <summary>
    /// What the draft says the offer gives: the whole list when it sets one, else its one
    /// product; null when it leaves what the offer gives alone.
    /// </summary>
    private static IReadOnlyList<CatalogProductDraft>? Gives(CatalogOfferDraft draft) =>
        draft.Products ?? (draft.Product is { } product ? [product] : null);

    /// <summary>What the offer gives by kind, as it will be: the draft's products, else its own.</summary>
    private static List<ProductType> TypesOf(
        CatalogOfferDraft draft,
        CatalogOfferEntity? existing
    ) =>
        Gives(draft) is { } gives
            ? [.. gives.Select(x => x.Type)]
            : [.. existing?.Products?.Select(x => x.ProductType) ?? []];

    /// <summary>Whether the offer gives a membership, as saved or as it will be.</summary>
    private static bool IsMembership(CatalogOfferDraft draft, CatalogOfferEntity? existing) =>
        Gives(draft) is { } gives
            ? gives.Any(x => x.Type == ProductType.HabboClub)
            : existing?.Products?.Any(x => x.SubscriptionType is not null) == true;

    /// <summary>Whether that membership is Builders Club's, days or furni limit.</summary>
    private static bool IsBuildersClub(CatalogOfferDraft draft, CatalogOfferEntity? existing) =>
        Gives(draft) is { } gives
            ? gives.Any(x => x.Subscription == SubscriptionType.BuildersClub)
            : existing?.Products?.Any(x => x.SubscriptionType == SubscriptionType.BuildersClub)
                == true;

    /// <summary>
    /// What a membership offer has to be to reach the players it is for: free of a club level, and
    /// a Builders Club one named as the client knows them. Null for any other offer.
    /// </summary>
    private string? CheckMembership(CatalogOfferDraft draft, CatalogOfferEntity? existing)
    {
        // A member can't buy what asks for membership first.
        if (IsMembership(draft, existing) && draft.ClubLevel != 0)
            return "A membership is for anyone; asking for club first would keep non-members out.";

        // Its products are not sent, as Habbo's are not, and the client drops an offer with none
        // unless its name key says it is one of these.
        if (
            IsBuildersClub(draft, existing)
            && !BuildersClubProductCodes.IsShownWithoutProducts(NameOf(draft, existing))
        )
            return $"A Builders Club offer's name key starts with {BuildersClubProductCodes.PREFIX} or {BuildersClubProductCodes.LOYALTY_PREFIX}; the client shows no other. Leave it empty to have it named by what it gives.";

        return null;
    }

    /// <summary>
    /// An edit saved that is not undone with the rest - a limited series, which the raffle
    /// sells from at once: one more change to publish, and a line in the log saying who.
    /// </summary>
    private CatalogEditResult ChangedOutsideHistory(PlayerId editor, string change, int id)
    {
        Interlocked.Increment(ref _unpublished);
        logger.LogInformation("Player {PlayerId} {Change} {Id} in the catalog", editor, change, id);

        return CatalogEditResult.Done(id);
    }

    /// <summary>
    /// The Builders Club catalog has no tabs, so a tab can't be shown there; the pages under it
    /// can.
    /// </summary>
    private static CatalogEditResult TabInBuildersClub =>
        CatalogEditResult.Refused(
            "Tabs aren't shown in the Builders Club catalog; show the pages under it there instead."
        );

    /// <summary>
    /// Whether a saved page may be shown as asked: not in the Builders Club catalog when it is a
    /// tab, and not out of the normal catalog while it sells what only that catalog sells.
    /// </summary>
    private static async Task<CatalogEditResult?> CheckDisplayAsync(
        TurboDbContext db,
        CatalogPageEntity page,
        CatalogPageDisplay display,
        CancellationToken ct
    )
    {
        if (display == page.Display || page.ParentEntityId is not { } parentId)
            return null;

        if (
            display.IsInBuildersClub()
            && await db
                .CatalogPages.AnyAsync(x => x.Id == parentId && x.ParentEntityId == null, ct)
                .ConfigureAwait(false)
        )
            return TabInBuildersClub;

        if (display.IsIn(CatalogType.Normal))
            return null;

        // Memberships, club gifts and limited series are read from the normal catalog.
        var normalOnly = await db
            .CatalogOffers.AnyAsync(
                x =>
                    x.CatalogPageEntityId == page.Id
                    && (
                        x.ClubGiftDaysRequired != null
                        || x.Products!.Any(p => p.SubscriptionType != null)
                        || db.LtdSeries.Any(l => l.CatalogProduct!.CatalogOfferEntityId == x.Id)
                    ),
                ct
            )
            .ConfigureAwait(false);

        return normalOnly
            ? CatalogEditResult.Refused(
                "This page sells memberships, club gifts or limited series, which only the normal catalog sells; move them first."
            )
            : null;
    }

    private static CatalogEditResult? CheckPage(CatalogPageDraft draft)
    {
        var title = draft.Localization.Trim();

        if (title.Length == 0 || title.Length > TEXT_MAX_LENGTH)
            return CatalogEditResult.Refused(
                $"Give the page a title of up to {TEXT_MAX_LENGTH} characters."
            );

        if ((draft.Name?.Trim().Length ?? 0) > TEXT_MAX_LENGTH)
            return CatalogEditResult.Refused(
                $"The page's name is up to {TEXT_MAX_LENGTH} characters."
            );

        if (draft.Name is { } name && name.Trim().Length > 0 && !KeyPattern().IsMatch(name.Trim()))
            return CatalogEditResult.Refused("The page's name is letters, digits, _ and - only.");

        if (
            draft.Layout.Trim().Length is 0 or > TEXT_MAX_LENGTH
            || !KeyPattern().IsMatch(draft.Layout.Trim())
        )
            return CatalogEditResult.Refused("Choose a layout.");

        if (draft.Icon < 0)
            return CatalogEditResult.Refused("The icon is a number, 0 for none.");

        if (draft.MinRank is < 1)
            return CatalogEditResult.Refused("The lowest rank is 1, a player's.");

        if (
            !string.IsNullOrWhiteSpace(draft.RequiredNode)
            && !PermissionNodeFormat.IsValidNode(draft.RequiredNode.Trim())
        )
            return CatalogEditResult.Refused(
                $"{draft.RequiredNode.Trim()} is not a permission node."
            );

        if (
            draft.ImageData.Count > LAYOUT_SLOTS_MAX
            || draft.TextData.Count > LAYOUT_SLOTS_MAX
            || draft.ImageData.Concat(draft.TextData).Any(x => x.Length > LAYOUT_SLOT_MAX_LENGTH)
        )
            return CatalogEditResult.Refused(
                $"A page has up to {LAYOUT_SLOTS_MAX} images and texts, each up to {LAYOUT_SLOT_MAX_LENGTH} characters."
            );

        return null;
    }

    private async Task<CatalogEditResult?> CheckOfferAsync(
        TurboDbContext db,
        CatalogOfferDraft draft,
        CatalogOfferEntity? existing,
        CancellationToken ct
    )
    {
        var display = await DisplayOfAsync(db, draft.PageId, ct).ConfigureAwait(false);

        if (display is null)
            return CatalogEditResult.Refused("The page to put it on is gone.");

        var membership = IsMembership(draft, existing);

        if (
            await CheckNormalOnlyAsync(
                    db,
                    display.Value.IsIn(CatalogType.Normal),
                    draft.ClubGiftDaysRequired is not null,
                    membership,
                    existing,
                    ct
                )
                .ConfigureAwait(false) is
            { } refusedPage
        )
            return refusedPage;

        if (draft.ClubGiftDaysRequired is { } giftDays)
        {
            if (
                await CheckGiftAsync(db, draft, existing, giftDays, ct).ConfigureAwait(false) is
                { } refusedGift
            )
                return refusedGift;
        }

        if (draft.LocalizationId.Trim().Length > LOCALIZATION_ID_MAX_LENGTH)
            return CatalogEditResult.Refused(
                $"The name key is up to {LOCALIZATION_ID_MAX_LENGTH} characters."
            );

        if (draft.CostCredits is < 0 or > PRICE_MAX || draft.CostCurrency is < 0 or > PRICE_MAX)
            return CatalogEditResult.Refused("A price is 0 or more.");

        if (draft.ClubLevel is < 0 or > CLUB_LEVEL_MAX)
            return CatalogEditResult.Refused("The club level is none, club or VIP.");

        // The wallet charges an activity-point currency by its type; a row that has none (credits,
        // silver, emeralds) would charge nothing.
        if (draft.CostCurrency > 0)
        {
            if (draft.CurrencyTypeId is not { } currencyId)
                return CatalogEditResult.Refused("Say which currency the second price is in.");

            if (
                !await db
                    .CurrencyTypes.AnyAsync(
                        x => x.Id == currencyId && x.ActivityPointType != null && x.Enabled,
                        ct
                    )
                    .ConfigureAwait(false)
            )
                return CatalogEditResult.Refused(
                    "That currency is not an activity-point currency the hotel charges."
                );
        }

        if (Gives(draft) is { } gives && CheckProducts(gives) is { } refusedProducts)
            return refusedProducts;

        // After what it gives: a product that names nothing would be refused for its name.
        return CheckMembership(draft, existing) is { } refusedMembership
            ? CatalogEditResult.Refused(refusedMembership)
            : null;
    }

    /// <summary>Which catalogs show a page; null when there is no such page.</summary>
    private static Task<CatalogPageDisplay?> DisplayOfAsync(
        TurboDbContext db,
        int pageId,
        CancellationToken ct
    ) =>
        db
            .CatalogPages.Where(x => x.Id == pageId)
            .Select(x => (CatalogPageDisplay?)x.Display)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// What only the normal catalog sells, refused a page it does not show: the club window and
    /// its renewals read memberships from it, members claim gifts from it, and the raffle, the
    /// purchase that routes to it and the upcoming-LTD notice read limited series from it.
    /// </summary>
    private static async Task<CatalogEditResult?> CheckNormalOnlyAsync(
        TurboDbContext db,
        bool normal,
        bool clubGift,
        bool membership,
        CatalogOfferEntity? existing,
        CancellationToken ct
    )
    {
        if (normal)
            return null;

        if (clubGift)
            return CatalogEditResult.Refused("Club gifts are in the normal catalog.");

        if (membership)
            return CatalogEditResult.Refused("Memberships are sold from the normal catalog.");

        return
            existing is not null
            && await db
                .LtdSeries.AnyAsync(x => x.CatalogProduct!.CatalogOfferEntityId == existing.Id, ct)
                .ConfigureAwait(false)
            ? CatalogEditResult.Refused("Limited series are sold from the normal catalog.")
            : null;
    }

    /// <summary>
    /// Everything an offer gives, checked against how a purchase hands each kind out: a
    /// membership on its own, one pet at most (the buyer names and colours it), and each product
    /// something the hotel can create.
    /// </summary>
    private CatalogEditResult? CheckProducts(IReadOnlyList<CatalogProductDraft> gives)
    {
        if (gives.Count is < 1 or > PRODUCTS_MAX)
            return CatalogEditResult.Refused($"An offer gives 1 to {PRODUCTS_MAX} things.");

        if (gives.Count > 1 && gives.Any(x => x.Type == ProductType.HabboClub))
            return CatalogEditResult.Refused("A membership is sold on its own.");

        if (gives.Count(x => x.Type == ProductType.Pet) > 1)
            return CatalogEditResult.Refused(
                "An offer gives one pet at most; the buyer names the one they buy."
            );

        foreach (var product in gives)
        {
            if (CheckProduct(product) is { } refused)
                return refused;
        }

        return null;
    }

    private CatalogEditResult? CheckProduct(CatalogProductDraft product)
    {
        if ((product.ExtraParam?.Length ?? 0) > EXTRA_PARAM_MAX_LENGTH)
            return CatalogEditResult.Refused(
                $"The extra parameter is up to {EXTRA_PARAM_MAX_LENGTH} characters."
            );

        switch (product.Type)
        {
            case ProductType.Floor:
            case ProductType.Wall:
                if (product.Quantity is < 1 or > QUANTITY_MAX)
                    return CatalogEditResult.Refused(
                        $"An offer gives 1 to {QUANTITY_MAX} of its item."
                    );

                // The inventory hands out the definition; one of the other type, or none, fails
                // every purchase and refunds it.
                if (
                    product.DefinitionId is not { } definitionId
                    || definitions.TryGetDefinition(definitionId) is not { } definition
                )
                    return CatalogEditResult.Refused("Choose the item it gives.");

                if (definition.ProductType != product.Type)
                    return CatalogEditResult.Refused(
                        product.Type == ProductType.Floor
                            ? $"{definition.Name} is a wall item."
                            : $"{definition.Name} is a floor item."
                    );

                return null;
            // A badge is had or not: a second copy gives nothing.
            case ProductType.Badge:
                if (string.IsNullOrWhiteSpace(product.ExtraParam))
                    return CatalogEditResult.Refused("Give the badge code.");

                return OneAtATime(product, "A badge");
            // The effect id is the extra parameter and the quantity is the copies; how far the
            // id may go is the hotel's setting, which the purchase checks.
            case ProductType.Effect:
                if (product.Quantity is < 1 or > QUANTITY_MAX)
                    return CatalogEditResult.Refused(
                        $"An offer gives 1 to {QUANTITY_MAX} of its item."
                    );

                return EffectProducts.TryGetEffectId(product.ExtraParam, out _)
                    ? null
                    : CatalogEditResult.Refused("Give the effect id, a whole number above 0.");
            // A bot wears the figure in the extra parameter and is named by the item given with
            // it, or by the hotel's default name.
            case ProductType.Robot:
                if (string.IsNullOrWhiteSpace(product.ExtraParam))
                    return CatalogEditResult.Refused("Give the bot's figure.");

                if (
                    product.DefinitionId is { } botDefinitionId
                    && definitions.TryGetDefinition(botDefinitionId) is null
                )
                    return CatalogEditResult.Refused(
                        "The item that names the bot is gone; choose another, or none."
                    );

                return OneAtATime(product, "A bot");
            case ProductType.Pet:
                if (PetTypeOf(product) is null)
                    return CatalogEditResult.Refused(
                        "Give the pet's type, a whole number from 0, or an item named pet and its type."
                    );

                return OneAtATime(product, "A pet");
            // Days of a membership, or furni on top of the Builders Club limit, granted when it is
            // bought; no item comes with it.
            case ProductType.HabboClub:
                if (product.Subscription is null)
                    return CatalogEditResult.Refused("Say which membership it gives.");

                if (product.FurniLimitIncrease != 0)
                {
                    if (product.Subscription != SubscriptionType.BuildersClub)
                        return CatalogEditResult.Refused(
                            "Only Builders Club has a furni limit to raise."
                        );

                    // Days raise the limit by a step of their own.
                    if (product.SubscriptionDays != 0)
                        return CatalogEditResult.Refused(
                            "A furni limit upgrade gives no days; sell the membership as an offer of its own."
                        );

                    if (product.FurniLimitIncrease is < 1 or > FURNI_LIMIT_INCREASE_MAX)
                        return CatalogEditResult.Refused(
                            $"An upgrade adds 1 to {FURNI_LIMIT_INCREASE_MAX} furni."
                        );

                    return OneAtATime(product, "An upgrade");
                }

                if (product.SubscriptionDays is < 1 or > SUBSCRIPTION_DAYS_MAX)
                    return CatalogEditResult.Refused(
                        $"A membership is 1 to {SUBSCRIPTION_DAYS_MAX} days."
                    );

                // Each purchase is one extension: a quantity would multiply the days but count
                // as a single period.
                return product.Quantity != 1
                    ? CatalogEditResult.Refused("A membership is bought one at a time.")
                    : null;
            default:
                return CatalogEditResult.Refused(
                    "An offer gives floor and wall items, badges, effects, bots, pets or a membership."
                );
        }
    }

    /// <summary>A product the inventory gives once, whatever its quantity says.</summary>
    private static CatalogEditResult? OneAtATime(CatalogProductDraft product, string what) =>
        product.Quantity != 1 ? CatalogEditResult.Refused($"{what} is given one at a time.") : null;

    /// <summary>
    /// The pet type a product gives, read as the purchase reads it: from the class name of the
    /// item given with it (<c>pet3</c>), else from the extra parameter; null when neither says.
    /// </summary>
    private int? PetTypeOf(CatalogProductDraft product)
    {
        if (
            product.DefinitionId is { } definitionId
            && PetProductCodes.TryGetTypeId(
                definitions.TryGetDefinition(definitionId)?.Name,
                out var fromName
            )
        )
            return fromName;

        return int.TryParse(
            product.ExtraParam?.Trim(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var typeId
        )
            ? typeId
            : null;
    }

    /// <summary>
    /// A club gift is claimed by its name key and given by the inventory, which hands out furni;
    /// a membership or a badge in a gift would be claimed for nothing.
    /// </summary>
    private async Task<CatalogEditResult?> CheckGiftAsync(
        TurboDbContext db,
        CatalogOfferDraft draft,
        CatalogOfferEntity? existing,
        int giftDays,
        CancellationToken ct
    )
    {
        if (giftDays is < 0 or > GIFT_DAYS_MAX)
            return CatalogEditResult.Refused(
                $"A club gift needs 0 to {GIFT_DAYS_MAX} days of club."
            );

        var gives = TypesOf(draft, existing);

        if (
            gives.Count == 0
            || gives.Any(x => x is not (ProductType.Floor or ProductType.Wall or ProductType.Robot))
        )
            return CatalogEditResult.Refused("A club gift gives furni.");

        if (
            existing?.Products is { Count: > 0 } products
            && await db
                .LtdSeries.AnyAsync(
                    x => products.Select(p => p.Id).Contains(x.CatalogProductEntityId),
                    ct
                )
                .ConfigureAwait(false)
        )
            return CatalogEditResult.Refused("A limited series can't be a club gift.");

        var name = NameOf(draft, existing);
        var existingId = existing?.Id ?? 0;

        return await db
            .CatalogOffers.AnyAsync(
                x =>
                    x.Id != existingId
                    && x.ClubGiftDaysRequired != null
                    && x.LocalizationId == name,
                ct
            )
            .ConfigureAwait(false)
            ? CatalogEditResult.Refused(
                $"Another club gift is called {name}; members claim a gift by its name key, so give this one its own."
            )
            : null;
    }

    /// <summary>
    /// The name key an offer is saved with: the one given, else what its first product gives
    /// (the item's class name, a membership's length, an upgrade's size, a pet by its type, a
    /// bot), else the one it has.
    /// </summary>
    private string NameOf(CatalogOfferDraft draft, CatalogOfferEntity? existing)
    {
        var name = draft.LocalizationId.Trim();

        if (name.Length > 0)
            return name;

        var first = Gives(draft) is [var product, ..] ? product : null;

        if (first?.DefinitionId is { } definitionId)
            name = definitions.TryGetDefinition(definitionId)?.Name ?? string.Empty;
        else if (first is { Type: ProductType.HabboClub, SubscriptionDays: > 0 } club)
            name = MembershipName(club.Subscription, club.SubscriptionDays);
        else if (first is { Type: ProductType.HabboClub, FurniLimitIncrease: > 0 } upgrade)
            name = BuildersClubProductCodes.ForUpgrade(upgrade.FurniLimitIncrease);
        // The pet page reads the pet's type from the digits that end the offer's name.
        else if (first is { Type: ProductType.Pet } && PetTypeOf(first) is { } petType)
            name = $"{PET_NAME_PREFIX}{PetProductCodes.ForTypeId(petType)}";
        else if (first is { Type: ProductType.Robot })
            name = BOT_NAME;

        return name.Length > 0 ? name : existing?.LocalizationId ?? string.Empty;
    }

    /// <summary>
    /// A membership's name key by its length, as the hotel's own are: <c>habbo_club_3_months</c>,
    /// or in days when it is not whole months.
    /// </summary>
    public static string MembershipName(SubscriptionType? type, int days)
    {
        var prefix =
            type == SubscriptionType.BuildersClub ? BuildersClubProductCodes.PREFIX : "habbo_club";

        return days % DAYS_PER_MONTH == 0
            ? $"{prefix}_{days / DAYS_PER_MONTH}_{(days == DAYS_PER_MONTH ? "month" : "months")}"
            : $"{prefix}_{days}_days";
    }

    private static void Apply(CatalogPageEntity page, CatalogPageDraft draft)
    {
        page.Localization = draft.Localization.Trim();
        page.Name = string.IsNullOrWhiteSpace(draft.Name) ? null : draft.Name.Trim();
        page.Icon = draft.Icon;
        page.Layout = draft.Layout.Trim();
        page.ImageData = [.. draft.ImageData];
        page.TextData = [.. draft.TextData];
        page.Display = draft.Display;
        page.FolderOnly = draft.FolderOnly ?? page.FolderOnly;
        page.MinRank = draft.MinRank ?? page.MinRank;
        page.SafeFromImports = draft.SafeFromImports ?? page.SafeFromImports;

        if (draft.RequiredNode is { } node)
            page.RequiredNode = string.IsNullOrWhiteSpace(node) ? null : node.Trim();
    }

    /// <param name="existing">The offer as saved, when it is one; null for a new offer.</param>
    private void Apply(
        CatalogOfferEntity offer,
        CatalogOfferDraft draft,
        CatalogOfferEntity? existing
    )
    {
        var membership = IsMembership(draft, existing);
        // A badge, a bot, a pet or a membership is given once per purchase, so buying several
        // at once would charge for each and give one.
        var oncePerPurchase =
            membership
            || TypesOf(draft, existing)
                .Any(x => x is ProductType.Badge or ProductType.Robot or ProductType.Pet);

        // An offer named by what it gives, as the hotel's own offers are.
        var name = NameOf(draft, existing);

        if (name.Length > 0)
            offer.LocalizationId = name;

        offer.CatalogPageEntityId = draft.PageId;
        offer.CostCredits = draft.CostCredits;
        offer.CostCurrency = draft.CostCurrency;
        offer.CurrencyTypeId = draft.CostCurrency > 0 ? draft.CurrencyTypeId : null;
        offer.CanGift = draft.CanGift;
        offer.CanBundle = draft.CanBundle && !oncePerPurchase;
        offer.ClubLevel = draft.ClubLevel;
        offer.Visible = draft.Visible;
        offer.ClubGiftDaysRequired = draft.ClubGiftDaysRequired;
    }

    private static CatalogProductEntity NewProduct(
        CatalogOfferEntity offer,
        CatalogProductDraft draft
    )
    {
        var product = new CatalogProductEntity
        {
            CatalogOfferEntityId = offer.Id,
            ProductType = draft.Type,
            Quantity = 1,
            Offer = offer,
        };

        Apply(product, draft);

        return product;
    }

    private static void Apply(CatalogProductEntity product, CatalogProductDraft draft)
    {
        product.ProductType = draft.Type;
        // A bot is named by its item and a pet can take its type from one; the rest have none.
        product.FurnitureDefinitionEntityId = draft.Type
            is ProductType.Floor
                or ProductType.Wall
                or ProductType.Robot
                or ProductType.Pet
            ? draft.DefinitionId
            : null;
        product.ExtraParam = string.IsNullOrWhiteSpace(draft.ExtraParam)
            ? null
            : draft.ExtraParam.Trim();
        product.Quantity = draft.Quantity;
        product.SubscriptionType = draft.Type == ProductType.HabboClub ? draft.Subscription : null;
        product.SubscriptionDays = draft.Type == ProductType.HabboClub ? draft.SubscriptionDays : 0;
        product.FurniLimitIncrease =
            draft.Type == ProductType.HabboClub ? draft.FurniLimitIncrease : 0;
    }

    /// <summary>A key the client looks a page or layout up by.</summary>
    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex KeyPattern();
}
