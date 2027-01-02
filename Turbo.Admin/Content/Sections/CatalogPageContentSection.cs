using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Catalog;
using Turbo.Admin.Media;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// Catalog pages as pack content (<c>content/catalog-pages.json</c>): each page whole, with
/// the offers on it, by its internal name. A page and its offers are saved through the
/// catalog's editor as staff's edits are, one step of its history for each page, and nothing is
/// in front of players until the catalog is published. An offer names its furni by classname
/// and its currency by key, and an effect, a pet or a bot's clothes of the hotel's own in braces,
/// and a page waits for those the hotel lacks.
/// <para>
/// Where a page sits is staff's: a page is put under the page its pack names, else under the
/// one staff chose for the install, else it is a tab, and that only as it is made. A page staff
/// moved since is still as its pack gave it (<see cref="Compared"/>), and an update leaves it
/// where it is.
/// </para>
/// </summary>
internal sealed class CatalogPageContentSection(
    ICatalogEditService catalog,
    CatalogPageContentRows pages,
    MediaLibrary media,
    IAssetBundleStore store,
    IFurnitureDefinitionProvider definitions,
    IContentNumbers numbers
) : JsonContentSection<CatalogPageContentItem>, IPruningContentSection
{
    public const string NAME = ContentSections.CATALOG_PAGES;

    private const string ICON_FILE = "icon.png";
    private const char PATH_MARK = '/';
    private const string GONE = "The page it was is gone.";
    private const string NO_ROOT =
        "The catalog has no root page yet: install the content that brings it (catalog-root) first.";
    private const string HAS_PAGES = "Pages that stay are under it.";

    public override string Name => NAME;

    public override string Title => "Catalog pages";

    /// <summary>After the root they are under, the furni they sell and the pictures they show.</summary>
    public override int Order => 110;

    public override string InstallNode => PermissionNodes.Catalog.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CATALOG_VIEW;

    protected override string KeyOf(CatalogPageContentItem item) => item.Name!;

    /// <summary>A page is what the front page's featured items open.</summary>
    protected override IEnumerable<string> Brings(CatalogPageContentItem item) =>
        [ContentNames.CatalogPage(item.Name!)];

    /// <summary>
    /// What it sells and in what, and the pictures it shows. Not the page it goes under: staff who
    /// install a pack choose where its pages go.
    /// </summary>
    protected override IEnumerable<ContentUse> Uses(CatalogPageContentItem item)
    {
        var offers = item.Offers ?? [];

        return offers
            .SelectMany(x => x.Products ?? [])
            .SelectMany(CatalogPageContentItems.UsesOf)
            .Concat(offers.Select(x => x.Currency).OfType<string>().SelectMany(ContentUse.Currency))
            .Concat(
                ContentUse.Numbered(numbers =>
                {
                    foreach (var offer in offers)
                        CatalogPageContentItems.Write(offer, numbers);
                })
            )
            .Concat(
                (item.Images ?? [])
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(AdminCatalogImages.FileOf)
                    .Where(x => store.IsValidName(AssetBundleKind.CatalogImage, x))
                    .Select(x => ContentUse.Picture(ImageLibraryPaths.CATALOGUE + x))
            );
    }

    protected override ContentLabel LabelOf(CatalogPageContentItem item) =>
        new(item.Title, item.Parent);

    /// <summary>What an icon's file says is read from the file, never from the list.</summary>
    protected override CatalogPageContentItem Normalize(CatalogPageContentItem item) =>
        CatalogPageContentItems.Whole(item, null) is { Name.Length: > 0 } whole
            ? whole
            : throw new ArgumentException("It has no name.");

    /// <summary>Without where the page sits, which staff change without the page becoming theirs.</summary>
    public override string Compared(string value) => ValueOf(ItemOf(value) with { Parent = null });

    protected override async Task<CatalogPageContentItem> ReadFilesAsync(
        CatalogPageContentItem item,
        string folder,
        CancellationToken ct
    )
    {
        if (IconPathOf(folder, item.Name!) is not { } path || !File.Exists(path))
            return item;

        var data = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);

        return MediaLibrary.CatalogIconProblem(ICON_FILE, data) is { } problem
            ? throw new ArgumentException($"Its icon can't be taken: {problem}")
            : CatalogPageContentItems.Whole(item, store.HashOf(data));
    }

    protected override string FileValueOf(string value) =>
        ValueOf(ItemOf(value) with { IconHash = null });

    protected override async Task<IReadOnlyDictionary<string, byte[]>> FilesOfAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (
            var (number, hash) in await media.UploadedCatalogIconsAsync(ct).ConfigureAwait(false)
        )
            numbers.TryAdd(hash, number);

        foreach (var item in rows.Select(x => ItemOf(x.Value)))
            if (
                item.IconHash is { } hash
                && numbers.TryGetValue(hash, out var number)
                && IsFolderName(item.Name!)
                && await media.ReadCatalogIconAsync(number, ct).ConfigureAwait(false) is { } data
            )
                files[$"{NAME}{PATH_MARK}{item.Name}{PATH_MARK}{ICON_FILE}"] = data;

        return files;
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await pages
                    .ReadAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(x.Item, x.Id)),
        ];

    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        var currencies = await pages.CurrencyIdsAsync(ct).ConfigureAwait(false);
        var held = await numbers.ReadAsync(ct).ConfigureAwait(false);
        var lacking = new Dictionary<string, ImmutableArray<string>>(StringComparer.Ordinal);
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            var page = ItemOf(item.Value);
            var offers = page.Offers ?? [];
            var toHotel = held.ToHotel();

            foreach (var offer in offers)
                CatalogPageContentItems.Write(offer, toHotel);

            parents[item.Key] = page.Parent;
            lacking[item.Key] =
            [
                .. offers
                    .SelectMany(x => x.Products ?? [])
                    .Select(x => x.Furni)
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal)
                    .Where(x => definitions.TryGetDefinitionByName(x) is null)
                    .Select(ContentNames.Furni),
                .. offers
                    .Select(x => x.Currency)
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal)
                    .Where(x => !currencies.ContainsKey(x))
                    .Select(ContentNames.Currency),
                .. toHotel.Missing,
            ];
        }

        var missing = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(
            StringComparer.Ordinal
        );

        // A page waits with the page of its pack it goes under: made alone, it would be a tab.
        foreach (var item in items)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (
                string? at = item.Key;
                at is not null && seen.Add(at) && lacking.TryGetValue(at, out var own);
                at = parents[at]
            )
                names.AddRange(own);

            if (names.Count > 0)
                missing[item.Key] = [.. names.Distinct(StringComparer.Ordinal)];
        }

        return missing.ToImmutable();
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var (root, places, parentOf) = await pages.PlacesAsync(ct).ConfigureAwait(false);
        var currencies = await pages.CurrencyIdsAsync(ct).ConfigureAwait(false);
        var held = await numbers.ReadAsync(ct).ConfigureAwait(false);
        var answers = new Dictionary<string, ContentWritten>(StringComparer.Ordinal);
        var left = batch.Items.Select(x => (Write: x, Item: ItemOf(x.Value))).ToList();
        // The pages this batch makes: the hotel has no row yet to put another under.
        var making = left.Where(x => x.Write.TargetId is null)
            .Select(x => x.Write.Key)
            .ToHashSet(StringComparer.Ordinal);

        // A page is made after the page it goes under, wherever its pack lists it.
        while (left.Count > 0)
        {
            var ready = left.Where(x =>
                    x.Write.TargetId is not null
                    || x.Item.Parent is not { } parent
                    || parent == x.Write.Key
                    || !making.Contains(parent)
                    || answers.ContainsKey(parent)
                )
                .ToList();

            // Pages that go under each other in a ring wait for no page that comes.
            if (ready.Count == 0)
                ready = [left[0]];

            foreach (var (write, item) in ready)
            {
                ContentWritten answer;

                if (write.TargetId is { } target)
                    answer =
                        IdOf(target) is { } id && parentOf.ContainsKey(id)
                            ? await SaveAsync(write, item, id, null, currencies, held, batch, ct)
                                .ConfigureAwait(false)
                            : ContentWritten.Refused(write.Key, GONE);
                else
                {
                    var (parent, refusal) = Under(
                        write,
                        item,
                        root,
                        places,
                        parentOf,
                        answers,
                        batch
                    );

                    answer = refusal is null
                        ? await SaveAsync(write, item, null, parent, currencies, held, batch, ct)
                            .ConfigureAwait(false)
                        : ContentWritten.Refused(write.Key, refusal);
                }

                answers[write.Key] = answer;

                if (IdOf(answer.TargetId) is { } made)
                    places.TryAdd(write.Key, made);
            }

            left.RemoveAll(x => answers.ContainsKey(x.Write.Key));
        }

        return [.. batch.Items.Select(x => answers[x.Key])];
    }

    public override Task InstalledAsync(
        ContentActor actor,
        PackInstallOptions options,
        CancellationToken ct
    ) => catalog.PublishInstalledAsync(actor, options, ct);

    public async Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var (_, _, parentOf) = await pages.PlacesAsync(ct).ConfigureAwait(false);
        var ids = rows.Select(x => IdOf(x.TargetId))
            .OfType<int>()
            .Where(parentOf.ContainsKey)
            .ToHashSet();
        var stock = await pages.StockAsync(ids, ct).ConfigureAwait(false);
        var refused = stock
            .Where(x => x.Value.Held is not null)
            .ToDictionary(x => x.Key, x => x.Value.Held!);

        // A page goes only with every page under it: the deepest first, so each is asked once.
        foreach (var id in ids.OrderByDescending(x => DepthOf(x, parentOf)))
            if (
                !refused.ContainsKey(id)
                && parentOf.Any(x =>
                    x.Value == id && (!ids.Contains(x.Key) || refused.ContainsKey(x.Key))
                )
            )
                refused[id] = HAS_PAGES;

        var going = ids.Where(x => !refused.ContainsKey(x))
            .OrderByDescending(x => DepthOf(x, parentOf))
            .ToList();

        if (!dryRun && going.Count > 0)
        {
            // Once published, what is deleted can't be undone, so the catalog is kept first.
            var kept = await catalog
                .BackupAsync(actor.Player, null, automatic: true, ct)
                .ConfigureAwait(false);

            if (!kept.Saved)
                foreach (var id in going)
                    refused[id] = kept.Error ?? "The catalog could not be backed up first.";
            else
                await catalog
                    .GroupAsync(
                        actor.Player,
                        $"deleted the catalog pages the pack {actor.PackKey} no longer has",
                        async () =>
                        {
                            foreach (var id in going)
                            {
                                var gone = await catalog
                                    .DeleteManyAsync(
                                        actor.Player,
                                        $"deleted a catalog page the pack {actor.PackKey} no longer has",
                                        stock[id].OfferIds,
                                        [id],
                                        ct
                                    )
                                    .ConfigureAwait(false);

                                if (!gone.Saved)
                                    refused[id] = gone.Error ?? HAS_PAGES;
                            }

                            return true;
                        }
                    )
                    .ConfigureAwait(false);
        }

        return
        [
            .. rows.Select(row =>
                IdOf(row.TargetId) is { } id && refused.TryGetValue(id, out var why)
                    ? ContentWritten.Refused(row.Key, why)
                    : ContentWritten.Done(row.Key, row.TargetId)
            ),
        ];
    }

    /// <summary>
    /// The page a new page is put under, or why it can't be made: the page its pack names, one
    /// of this batch's or the hotel's, else the one staff chose, else the root.
    /// </summary>
    private static (int? Parent, string? Refusal) Under(
        ContentWrite write,
        CatalogPageContentItem item,
        int? root,
        Dictionary<string, int> places,
        Dictionary<int, int?> parentOf,
        Dictionary<string, ContentWritten> answers,
        ContentBatch batch
    )
    {
        if (root is null)
            return (null, NO_ROOT);

        if (item.Parent is { } named && named != write.Key)
        {
            if (answers.TryGetValue(named, out var answer) && answer.Refusal is not null)
                return (null, $"The page it goes under, {named}, was refused.");

            // A dry run has no row for the page it would put this one under.
            if (answer is not null && batch.DryRun)
                return (null, null);

            if (places.TryGetValue(named, out var parent))
                return (parent, null);
        }

        if (batch.Options.CatalogParentId is not { } chosen)
            return (root, null);

        return parentOf.ContainsKey(chosen)
            ? (chosen, null)
            : (null, "The page chosen to put it under is gone.");
    }

    /// <summary>
    /// Saves one page with its offers: a new one under <paramref name="parentId"/>, or the saved
    /// page <paramref name="pageId"/> where it is. A page that is refused part way is put back
    /// as it was, since half a page would read as one staff changed.
    /// </summary>
    private async Task<ContentWritten> SaveAsync(
        ContentWrite write,
        CatalogPageContentItem item,
        int? pageId,
        int? parentId,
        IReadOnlyDictionary<string, int> currencies,
        ContentNumbers held,
        ContentBatch batch,
        CancellationToken ct
    )
    {
        byte[]? iconFile = null;

        if (item.IconHash is { } hash)
        {
            if (IconPathOf(batch.Folder, item.Name!) is not { } path || !File.Exists(path))
                return ContentWritten.Refused(write.Key, "The pack no longer has its icon.");

            iconFile = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);

            // The ledger records the hash the item was read with: a file swapped since is not it.
            if (store.HashOf(iconFile) != hash)
                return ContentWritten.Refused(
                    write.Key,
                    "The pack's icon changed while it was being installed."
                );
        }

        var wanted = item.Offers ?? [];
        var drafts = new List<CatalogOfferDraft>(wanted.Length);

        foreach (var offer in wanted)
        {
            var (draft, refusal) = DraftOf(offer, pageId ?? 0, currencies, held);

            if (draft is null)
                return ContentWritten.Refused(write.Key, refusal!);

            if (InTree(offer) && catalog.CheckNewOffer(draft) is { } refused)
                return ContentWritten.Refused(write.Key, Of(offer, refused));

            drafts.Add(draft);
        }

        if (catalog.CheckNewPage(PageOf(item, item.Icon ?? 0)) is { } refusedPage)
            return ContentWritten.Refused(write.Key, refusedPage);

        // A dry run has no row for a page it would add.
        if (batch.DryRun)
            return ContentWritten.Done(write.Key, write.TargetId ?? string.Empty);

        var editor = batch.Actor.Player;
        var icon = item.Icon ?? 0;

        if (iconFile is not null)
        {
            var (number, problem) = await media
                .KeepCatalogIconAsync(iconFile, editor, ct)
                .ConfigureAwait(false);

            if (number is null)
                return ContentWritten.Refused(write.Key, $"Its icon can't be taken: {problem}");

            icon = number.Value;
        }

        var page = PageOf(item, icon);
        var label = $"saved the page {item.Name} of the pack {batch.Actor.PackKey}";
        var before = catalog.History.Undo;
        var id = pageId ?? 0;
        var error = await catalog
            .GroupAsync(editor, label, async () =>
            {
                if (pageId is null)
                {
                    var built = await catalog
                        .BuildTreeAsync(
                            editor,
                            label,
                            new CatalogTreeDraft(
                                [new CatalogNewPage(CatalogPageRef.Saved(parentId!.Value), page)],
                                [
                                    .. wanted
                                        .Zip(drafts)
                                        .Where(x => InTree(x.First))
                                        .Select(x => new CatalogNewOffer(
                                            CatalogPageRef.Made(0),
                                            x.Second
                                        )),
                                ],
                                [],
                                []
                            ),
                            ct
                        )
                        .ConfigureAwait(false);

                    if (!built.Saved)
                        return built.Error ?? GONE;

                    id = built.PageIds[0];

                    // Every offer of the page was made with it, in its pack's order.
                    if (wanted.All(InTree))
                        return null;
                }
                else
                {
                    var saved = await catalog
                        .UpdatePageAsync(editor, id, page, ct)
                        .ConfigureAwait(false);

                    if (!saved.Saved)
                        return saved.Error ?? GONE;
                }

                return await OffersAsync(id, wanted, drafts, editor, label, ct)
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);

        if (error is null)
            return ContentWritten.Done(write.Key, TargetOf(id));

        // Only the step this save made is undone: with nothing saved, the newest is another's.
        var after = catalog.History.Undo;

        if (
            after is [{ } newest, ..]
            && newest.Label == label
            && (after.Count != before.Count || newest != before[0])
            && !(await catalog.UndoAsync(editor, ct).ConfigureAwait(false)).Saved
        )
            error =
                $"{error} What was saved of it before that could not be undone: see the catalog's history.";

        return ContentWritten.Refused(write.Key, error);
    }

    /// <summary>
    /// Makes a page's offers its pack's, in its pack's order, and answers why the editor
    /// refused, or null. An offer that is as its pack has it is left alone, one of the same name
    /// is changed and keeps its id, which players' wishlists and the front page name, the rest
    /// are made, and what the pack no longer has is deleted.
    /// </summary>
    private async Task<string?> OffersAsync(
        int pageId,
        ImmutableArray<CatalogPageContentOffer> wanted,
        List<CatalogOfferDraft> drafts,
        PlayerId editor,
        string label,
        CancellationToken ct
    )
    {
        var free = await pages.OffersOfAsync(pageId, ct).ConfigureAwait(false);
        var kept = new int?[wanted.Length];
        var changed = new List<int>();

        for (var i = 0; i < wanted.Length; i++)
            if (Take(free, x => CatalogPageContentItems.Same(x, wanted[i])) is { } same)
                kept[i] = same;

        for (var i = 0; i < wanted.Length; i++)
            if (kept[i] is null && Take(free, x => x.Name == wanted[i].Name) is { } renewed)
            {
                kept[i] = renewed;
                changed.Add(i);
            }

        if (free.Count > 0)
        {
            var gone = await catalog
                .DeleteManyAsync(editor, label, [.. free.Select(x => x.Id)], [], ct)
                .ConfigureAwait(false);

            if (!gone.Saved)
                return gone.Error;
        }

        foreach (var i in changed)
        {
            var saved = await catalog
                .UpdateOfferAsync(editor, kept[i]!.Value, drafts[i] with { PageId = pageId }, ct)
                .ConfigureAwait(false);

            if (!saved.Saved)
                return Of(wanted[i], saved.Error);
        }

        var made = Enumerable.Range(0, wanted.Length).Where(i => kept[i] is null).ToList();

        if (made.Where(i => InTree(wanted[i])).ToList() is { Count: > 0 } many)
        {
            var built = await catalog
                .BuildTreeAsync(
                    editor,
                    label,
                    new CatalogTreeDraft(
                        [],
                        [
                            .. many.Select(i => new CatalogNewOffer(
                                CatalogPageRef.Saved(pageId),
                                drafts[i]
                            )),
                        ],
                        [],
                        []
                    ),
                    ct
                )
                .ConfigureAwait(false);

            if (!built.Saved)
                return built.Error;
        }

        // A membership and a club gift are made one at a time.
        foreach (var i in made.Where(i => !InTree(wanted[i])))
        {
            var saved = await catalog
                .CreateOfferAsync(editor, drafts[i] with { PageId = pageId }, ct)
                .ConfigureAwait(false);

            if (!saved.Saved)
                return Of(wanted[i], saved.Error);

            kept[i] = saved.Id;
        }

        // What was made is told from what was kept by what it is: a tree answers no ids.
        var order = await pages.OffersOfAsync(pageId, ct).ConfigureAwait(false);
        var unplaced = order.Where(x => !kept.Contains(x.Id)).ToList();
        var now = order.Select(x => x.Id).ToList();

        for (var i = 0; i < wanted.Length; i++)
        {
            if (
                (
                    kept[i]
                    ?? Take(unplaced, x => CatalogPageContentItems.Same(x, wanted[i]))
                    ?? Take(unplaced, x => x.Name == wanted[i].Name)
                )
                is not { } offerId
            )
                continue;

            var at = Math.Min(i, now.Count - 1);

            if (now[at] == offerId)
                continue;

            var moved = await catalog
                .MoveOfferAsync(editor, offerId, pageId, at, ct)
                .ConfigureAwait(false);

            if (!moved.Saved)
                return Of(wanted[i], moved.Error);

            now.Remove(offerId);
            now.Insert(at, offerId);
        }

        return null;
    }

    /// <summary>
    /// The offer as the editor takes it, its furni, its currency and what it has of the hotel's own found here by their names;
    /// or why it can't be: a name the hotel has nothing under, or no name to save it by.
    /// </summary>
    private (CatalogOfferDraft? Draft, string? Refusal) DraftOf(
        CatalogPageContentOffer offer,
        int pageId,
        IReadOnlyDictionary<string, int> currencies,
        ContentNumbers held
    )
    {
        var toHotel = held.ToHotel();
        var ours = CatalogPageContentItems.Write(offer, toHotel);

        if (toHotel.Refusal is { } lacks)
            return (null, Of(offer, lacks));

        // The editor would name it itself, by a membership's length or a pet's type, and the
        // row would then never be as its pack has it.
        if (ours.Name is not { Length: > 0 } name)
            return (null, "An offer that gives no furni first needs a name.");

        int? currency = null;

        if (offer.Currency is { } key)
        {
            if (!currencies.TryGetValue(key, out var currencyId))
                return (null, Of(offer, $"the hotel has no currency {key}."));

            currency = currencyId;
        }

        var products = new List<CatalogProductDraft>();

        foreach (var product in ours.Products ?? [])
        {
            int? definition = null;

            if (product.Furni is { } furni)
            {
                if (definitions.TryGetDefinitionByName(furni) is not { } found)
                    return (null, Of(offer, $"the hotel has no furni called {furni}."));

                definition = found.Id;
            }

            products.Add(
                new CatalogProductDraft(
                    product.Type!.Value,
                    definition,
                    product.Param,
                    product.Amount!.Value,
                    product.Subscription,
                    product.Days ?? 0
                )
            );
        }

        return (
            new CatalogOfferDraft(
                pageId,
                name,
                offer.Credits!.Value,
                offer.Points ?? 0,
                currency,
                offer.CanGift!.Value,
                offer.CanBundle!.Value,
                offer.ClubLevel!.Value,
                offer.Visible!.Value,
                null,
                offer.ClubGiftDays,
                products
            ),
            null
        );
    }

    /// <summary>The page as the editor takes it, drawn with the icon numbered <paramref name="icon"/>.</summary>
    private static CatalogPageDraft PageOf(CatalogPageContentItem item, int icon) =>
        new(
            item.Title!,
            item.Name,
            icon,
            item.Layout!,
            item.Images!.Value,
            item.Texts!.Value,
            item.Display!.Value,
            item.FolderOnly,
            item.MinRank,
            // Empty takes a node off a saved page; null would leave the one it has.
            item.RequiredNode
                ?? string.Empty
        );

    /// <summary>Whether an offer is made with many others: a membership and a club gift are made alone.</summary>
    private static bool InTree(CatalogPageContentOffer offer) =>
        offer.ClubGiftDays is null && !CatalogPageContentItems.IsMembership(offer);

    /// <summary>A refusal that says which offer of the page it is of.</summary>
    private static string Of(CatalogPageContentOffer offer, string? refusal) =>
        $"Offer {offer.Name}: {refusal}";

    /// <summary>Takes the first of <paramref name="offers"/> that <paramref name="is"/> out of them, and answers its id.</summary>
    private static int? Take(
        List<(int Id, CatalogPageContentOffer Offer)> offers,
        Func<CatalogPageContentOffer, bool> @is
    )
    {
        var at = offers.FindIndex(x => @is(x.Offer));

        if (at < 0)
            return null;

        var id = offers[at].Id;

        offers.RemoveAt(at);

        return id;
    }

    /// <summary>How many pages a page is under, a ring of pages counted once.</summary>
    private static int DepthOf(int id, Dictionary<int, int?> parentOf)
    {
        var depth = 0;

        for (
            int? at = id;
            at is { } page
                && parentOf.TryGetValue(page, out var parent)
                && parent is not null
                && depth < parentOf.Count;
            at = parent
        )
            depth++;

        return depth;
    }

    /// <summary>
    /// The file a page's own icon is in a pack; null for a page whose name is no folder's, which
    /// the editor takes no page under either.
    /// </summary>
    private static string? IconPathOf(string folder, string name) =>
        IsFolderName(name) ? Path.Combine(folder, NAME, name, ICON_FILE) : null;

    private static bool IsFolderName(string name) =>
        name.Length > 0 && name.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-');
}
