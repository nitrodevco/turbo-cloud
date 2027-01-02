using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Content;
using Turbo.Database.Context;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Admin.Catalog;

/// <summary>
/// Takes Habbo's catalogues in from a capture of what its client was sent: a catalogue's index
/// and its pages, as a JSON capture has them, of either catalogue or both. A plan
/// says what that would add, change and move and changes nothing; applying works the plan out
/// again and makes it through <see cref="ICatalogEditService"/>, as one step of its history, so
/// every check an edit by hand gets applies. A page the capture has becomes what the capture has;
/// an import that deletes anything backs the catalogue up first, as publishing it ends the undo.
/// <list type="bullet">
/// <item>A page of the capture is a page here by its name (the one the client opens it by), the
/// second of a name the second here: in the Builders Club a page shown only there, in the normal
/// catalogue one shown only in it or hidden. One with none is added, in the capture's order.
/// Habbo's root is not a page to take in: the normal catalogue's tabs are its root's pages, and
/// the Builders Club's pages, under Habbo's one category, go under the tab of that category's
/// name (its furni tab, which the Builders Club cuts down), else the tab the Builders Club opens
/// on now, as the catalogue cuts it.</item>
/// <item>An offer is the same one on its page when it gives the same items (a poster by its
/// number); offers come from the pages, never from the furnidata, which names many offers no page
/// sells. An item is the furniture here of its class name, or of its sprite when the capture
/// names no class (Habbo's sprites are its furnidata ids, as this hotel's are). An offer the
/// capture has on a page that has none like it here is moved there from a page of this import
/// that no longer has it (or one it removes), so it keeps its id, else made.</item>
/// <item>An offer the capture does not list on its page, shown or hidden, is deleted once none of
/// its other pages wants it; one the capture lists as hidden is hidden here. What is set up here
/// by hand stays: a limited series, a club gift and a membership. So does
/// all of a page whose index entry the capture has but which it never opened, as what Habbo has on
/// it is not known.</item>
/// <item>Habbo sends its Builders Club memberships and furni limit upgrades with no products, so
/// they are read from their name keys (<see cref="BuildersClubProductCodes"/>). Habbo Club's are on
/// no page of its catalogue - the club page's window asks for them apart - so the capture script
/// writes those that window shows onto that page, each with its days. The window here lists every
/// membership the normal catalogue sells, so one of the same length set up by hand on another page
/// is named in a warning.</item>
/// <item>A page set safe from imports is left as it is: what it shows and sells, where it is, its
/// place among the pages beside it, and which catalogues show it. It stands for the capture's page
/// of its name in the catalogues that show it, whose pages under it go under it; the other
/// catalogue gets a page of its own by that name. It is never removed, nor is a page that leads to
/// it. The pages under it are brought in line as any other.</item>
/// <item>A page hidden in Habbo's normal catalogue is hidden here, so a link still opens it; one
/// hidden in its Builders Club is left out, a page here being shown there or not in it. Left out
/// too: what this hotel has no item for, limited editions (a series is set up here by
/// hand), a Habbo Club membership that does not say its days, and in the Builders Club anything but
/// one floor or wall item, and credit furni, which Habbo never lends.</item>
/// <item>A page both logs show is one page here, shown in both catalogues: the normal
/// catalogue's import makes it so (but for a tab, which the Builders Club never shows) and says
/// what it is and sells, the Builders Club having no prices; the Builders Club's import leaves
/// it as it is and puts the pages only it has under it. Given one log, a page shown in both
/// stays so, and a page by the name of one only the other catalogue shows (its import made
/// alone, before) is that page, shown in both now rather than made again. Each import puts only
/// its own catalogue's pages in order, so neither undoes the other's.</item>
/// <item>No page the capture does not have is changed, unless <c>RemoveUnknownPages</c> deletes
/// the pages it lacks, hidden ones too, with their offers. One both catalogues show leaves only
/// the capture's. One that sells what is set up by hand stays, and so does one that leads to a
/// page staying, as a heading of the normal catalogue over Builders Club pages does.</item>
/// <item>The normal catalogue's front page brings Habbo's featured items, which replace this
/// hotel's, each ending when Habbo's does: a link to one of Habbo's offers opens the offer here
/// it became, or the page it is on when it was not taken in. With none to take in, this hotel's
/// stay.</item>
/// <item>A price in activity points this hotel has no currency for is left off, the offer costing
/// its credits only, unless <c>AddMissingCurrencies</c> adds the currency, named as the client here
/// names it (<see cref="AdminCurrencyNames"/>). It is added before the catalogue is changed and is
/// no part of its history: it stays when the import is undone or refused. One staff turned off is
/// not missing, and is left off.</item>
/// </list>
/// </summary>
public sealed class AdminCatalogImport(
    IDbContextFactory<TurboDbContext> database,
    ICatalogEditService editor,
    AdminCurrencyEditor currencyEditor,
    AdminCurrencyNames currencyNames,
    ILogger<AdminCatalogImport> logger,
    AdminCatalogImages? images = null,
    TimeProvider? time = null
)
{
    /// <summary>What Habbo's credit furni class names start with; they are cashed in, never borrowed.</summary>
    public const string CREDIT_FURNI_PREFIX = "CF_";

    /// <summary>The layout a page the capture has no page for (a heading) gets.</summary>
    public const string HEADING_LAYOUT = "default_3x3";

    /// <summary>The largest JSON capture taken in; Habbo's two catalogues capture to some tens of MB.</summary>
    public const long CAPTURE_MAX_BYTES = 256L * 1024 * 1024;

    /// <summary>What the backup taken before an import that deletes anything is called.</summary>
    public const string BACKUP_NAME = "Before importing a catalogue capture";

    private const string CAPTURE_LABEL = "imported the catalogue from a capture";
    private const string REMOVE_LABEL = "deleted what the capture does not have";
    private const string NO_CAPTURE_INDEX =
        "That is not a capture: it has neither the normal catalogue's index nor the Builders Club's.";

    /// <summary>The currency a planned offer is priced in until the import adds it: no row's id.</summary>
    private const int CURRENCY_TO_ADD = 0;

    /// <summary>How many pages a note names before the rest are counted.</summary>
    private const int LISTED_MAX = 10;

    /// <summary>The product types by the letter the client knows them by.</summary>
    private static readonly Dictionary<string, ProductType> ProductTypes =
        Enum.GetValues<ProductType>().ToDictionary(x => x.ToLegacyString(), StringComparer.Ordinal);

    /// <summary>What the capture would add and change in each catalogue it has; nothing is changed.</summary>
    public async Task<CatalogBuildOutcome<CatalogImportPlans>> PlanAsync(
        CatalogImportRequest request,
        CancellationToken ct
    )
    {
        var (refused, sources) = CaptureSources(request);

        return refused is not null
            ? CatalogBuildOutcome<CatalogImportPlans>.Refused(refused)
            : await PlanSourcesAsync(
                    sources,
                    request.RemoveUnknownPages,
                    request.AddMissingCurrencies,
                    ct
                )
                .ConfigureAwait(false);
    }

    /// <summary>
    /// Makes the plan: the new pages and offers checked and saved together, then the changes, as
    /// one step to undo; when one is refused, what was saved of it is undone and nothing stays.
    /// Then the pages and offers are put in the capture's order, and the catalogue published when
    /// asked, which reloads it and tells every client online.
    /// </summary>
    public async Task<CatalogBuildOutcome<CatalogImportPlans>> ApplyAsync(
        PlayerId editorId,
        CatalogImportRequest request,
        CancellationToken ct
    )
    {
        var (refused, sources) = CaptureSources(request);

        return refused is not null
            ? CatalogBuildOutcome<CatalogImportPlans>.Refused(refused)
            : await ApplySourcesAsync(
                    editorId,
                    CAPTURE_LABEL,
                    sources,
                    request.RemoveUnknownPages,
                    request.AddMissingCurrencies,
                    request.Publish,
                    ct
                )
                .ConfigureAwait(false);
    }

    /// <summary>Each catalogue the capture has, the normal one first. A capture with neither index is refused.</summary>
    private static (string? Error, List<Source> Sources) CaptureSources(
        CatalogImportRequest request
    )
    {
        if (request.Capture is not { } capture)
            return (NO_CAPTURE_INDEX, []);

        var sources = new List<Source>();

        foreach (
            var (type, index, entries) in new[]
            {
                (CatalogType.Normal, capture.NormalIndex, capture.NormalPages),
                (CatalogType.BuildersClub, capture.BcIndex, capture.BcPages),
            }
        )
        {
            if (index?.Root is not { } root)
                continue;

            var pages = new Dictionary<int, CatalogCapturePage>();

            foreach (var (_, entry) in entries ?? [])
                if (entry.Page is { } page)
                    pages[page.PageId] = page;

            sources.Add(new Source(type, root, pages, capture.CapturedAtUtc));
        }

        return sources.Count == 0 ? (NO_CAPTURE_INDEX, []) : (null, Paired(sources));
    }

    /// <summary>Given both catalogues, each knows which of its pages the other shows, to make them one page.</summary>
    private static List<Source> Paired(List<Source> sources) =>
        sources is [var normal, var buildersClub]
            ?
            [
                normal with
                {
                    Shared = ShownNames(buildersClub.Root),
                },
                buildersClub with
                {
                    Shared = ShownNames(normal.Root),
                },
            ]
            : sources;

    /// <summary>Each source's plan in turn, nothing changed: a later one told what the earlier ones make shown in both.</summary>
    private async Task<CatalogBuildOutcome<CatalogImportPlans>> PlanSourcesAsync(
        List<Source> sources,
        bool removeUnknownPages,
        bool addMissingCurrencies,
        CancellationToken ct
    )
    {
        var works = new List<Work>();

        foreach (var source in sources)
        {
            // Applied, the Builders Club's plan is worked out once the normal catalogue's is
            // made; planned, it is told what the normal catalogue's makes: the pages shown in
            // both, and the tabs.
            var work = await PlanWorkAsync(
                    source,
                    removeUnknownPages,
                    addMissingCurrencies,
                    ct,
                    works.LastOrDefault(),
                    works.LastOrDefault()?.Placed
                )
                .ConfigureAwait(false);

            if (work.Error is { } error)
                return CatalogBuildOutcome<CatalogImportPlans>.Refused(error);

            works.Add(work);
        }

        return CatalogBuildOutcome<CatalogImportPlans>.Done(
            Plans(
                sources,
                works,
                await CurrenciesToAddAsync(works, ct).ConfigureAwait(false),
                false,
                false
            )
        );
    }

    /// <summary>The currencies the plans' offers are priced in that are to be added, each with its name.</summary>
    private async Task<CatalogImportCurrency[]> CurrenciesToAddAsync(
        List<Work> works,
        CancellationToken ct
    )
    {
        var offers = works
            .SelectMany(x => x.CurrenciesToAdd)
            .GroupBy(x => x.Key)
            .OrderBy(x => x.Key)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Value));

        if (offers.Count == 0)
            return [];

        var names = await currencyNames.NamesAsync(offers.Keys, ct).ConfigureAwait(false);

        return [.. offers.Select(x => new CatalogImportCurrency(x.Key, names[x.Key], x.Value))];
    }

    /// <summary>
    /// Adds the currencies as staff do on the Currencies page, each in use by the server at once;
    /// why one could not be, when its name or number was taken since it was planned.
    /// </summary>
    private async Task<string?> AddCurrenciesAsync(
        PlayerId editorId,
        CatalogImportCurrency[] currencies,
        CancellationToken ct
    )
    {
        foreach (var currency in currencies)
            try
            {
                await currencyEditor
                    .SaveAsync(
                        0,
                        new CurrencyRequest(
                            currency.Name,
                            CurrencyKeys.NameOf(CurrencyType.ActivityPoints),
                            currency.ActivityPointType,
                            true
                        ),
                        $"player {editorId}",
                        ct
                    )
                    .ConfigureAwait(false);
            }
            catch (ArgumentException ex)
            {
                return ex.Message;
            }

        return null;
    }

    private CatalogImportPlans Plans(
        List<Source> sources,
        List<Work> works,
        CatalogImportCurrency[] currencies,
        bool saved,
        bool published
    )
    {
        Work? Of(CatalogType type) =>
            sources.FindIndex(x => x.Type == type) is >= 0 and var i ? works[i] : null;

        var normal = Of(CatalogType.Normal);

        return new CatalogImportPlans(
            normal?.Describe(saved, published, editor.UnpublishedChanges),
            Of(CatalogType.BuildersClub)?.Describe(saved, published, editor.UnpublishedChanges),
            normal?.Featured,
            currencies
        );
    }

    /// <summary>
    /// Makes each source's plan in turn, as one step: each worked out as the catalogue is once
    /// those before it are made, its new pages and offers saved together, then its changes. Then
    /// it is worked out again against what was saved, which only then has ids for what was made:
    /// what is left (an offer moved onto a new page brought in line, the featured items that
    /// open an offer it made) is done, and its rows put in the capture's order. When anything is
    /// refused, what was saved is undone.
    /// </summary>
    private async Task<CatalogBuildOutcome<CatalogImportPlans>> ApplySourcesAsync(
        PlayerId editorId,
        string label,
        List<Source> sources,
        bool removeUnknownPages,
        bool addMissingCurrencies,
        bool publish,
        CancellationToken ct
    )
    {
        // Each plan is worked out before anything is made, so one that is refused leaves the
        // catalogue as it was: a later one told what the earlier ones make, as none is made yet.
        var works = new List<Work>();

        foreach (var source in sources)
        {
            var work = await PlanWorkAsync(
                    source,
                    removeUnknownPages,
                    addMissingCurrencies,
                    ct,
                    works.LastOrDefault(),
                    works.LastOrDefault()?.Placed
                )
                .ConfigureAwait(false);

            if (work.Error is { } refused)
                return CatalogBuildOutcome<CatalogImportPlans>.Refused(refused);

            works.Add(work);
        }

        if (!works.Any(x => x.Changes))
            return CatalogBuildOutcome<CatalogImportPlans>.Done(
                Plans(sources, works, [], false, false)
            );

        // Before anything else, as the offers priced in them name their rows.
        var currencies = await CurrenciesToAddAsync(works, ct).ConfigureAwait(false);

        if (
            await AddCurrenciesAsync(editorId, currencies, ct).ConfigureAwait(false) is { } notAdded
        )
            return CatalogBuildOutcome<CatalogImportPlans>.Refused(notAdded);

        int? backupId = null;

        // Once published, what it deletes can't be undone, so the catalogue is kept first.
        if (works.Any(x => x.Removes))
        {
            var kept = await editor
                .BackupAsync(editorId, BACKUP_NAME, automatic: true, ct)
                .ConfigureAwait(false);

            if (!kept.Saved)
                return CatalogBuildOutcome<CatalogImportPlans>.Refused(
                    kept.Error ?? "The catalogue could not be backed up."
                );

            backupId = kept.Id;
        }

        var saved = false;
        var error = await editor
            .GroupAsync(editorId, label, async () =>
            {
                // The pages the catalogues made so far have, so the next knows which are theirs.
                IReadOnlySet<int>? known = null;

                for (var i = 0; i < sources.Count; i++)
                {
                    // A later catalogue is planned against what the earlier ones made, and the
                    // first again when its offers are priced in currencies added since.
                    var work =
                        i == 0 && currencies.Length == 0
                            ? works[0]
                            : await PlanWorkAsync(
                                    sources[i],
                                    removeUnknownPages,
                                    addMissingCurrencies,
                                    ct,
                                    known: known
                                )
                                .ConfigureAwait(false);

                    if (work.Error is { } refused)
                        return refused;

                    works[i] = work;

                    if (work.HasNew)
                    {
                        var built = await editor
                            .BuildTreeAsync(editorId, label, work.Draft(), ct)
                            .ConfigureAwait(false);

                        if (!built.Saved)
                            return built.Error;

                        saved = true;
                    }

                    if (await RunAsync(work.Edits).ConfigureAwait(false) is { } failed)
                        return failed;

                    var after = await PlanWorkAsync(
                            sources[i],
                            removeUnknownPages,
                            addMissingCurrencies,
                            ct,
                            known: known
                        )
                        .ConfigureAwait(false);

                    if (after.Error is { } refusedAfter)
                        return refusedAfter;

                    if (
                        await RunAsync([.. after.Edits, .. after.Order]).ConfigureAwait(false) is
                        { } unordered
                    )
                        return unordered;

                    known = after.Placed;
                }

                return null;
            })
            .ConfigureAwait(false);

        if (error is not null)
        {
            var asItWas =
                !saved || (await editor.UndoAsync(editorId, ct).ConfigureAwait(false)).Saved;

            // With nothing changed, there is nothing to go back to.
            if (asItWas && backupId is { } unused)
                await editor.DeleteBackupAsync(editorId, unused, ct).ConfigureAwait(false);

            return CatalogBuildOutcome<CatalogImportPlans>.Refused(error);
        }

        var published = false;

        if (publish)
        {
            await editor.PublishAsync(editorId, ct).ConfigureAwait(false);
            published = true;
        }

        var plans = Plans(sources, works, currencies, true, published);

        foreach (var plan in new[] { plans.Normal, plans.BuildersClub }.OfType<CatalogImportPlan>())
            logger.LogInformation(
                "Player {PlayerId} {Label}, {Catalog}: {PagesAdded} pages added, {PagesChanged} changed, {PagesOut} removed or taken out, {OffersAdded} offers added, {OffersChanged} changed, {OffersMoved} moved, {OffersRemoved} removed, {Skipped} parts left out, published {Published}",
                editorId,
                label,
                plan.Catalog,
                plan.Pages.Count(x => x.Action == CatalogImportPageChange.ADD),
                plan.Pages.Count(x => x.Action == CatalogImportPageChange.UPDATE),
                plan.PagesTakenOut.Length,
                plan.OffersAdded,
                plan.OffersChanged,
                plan.OffersMoved,
                plan.OffersRemoved,
                plan.Skipped.Length,
                published
            );

        if (plans.Featured is { Changes: true } featured)
            logger.LogInformation(
                "Player {PlayerId} {Label}: the front page's {Featured} featured items replaced with Habbo's, {Skipped} left out",
                editorId,
                label,
                featured.Items.Length,
                featured.Skipped.Length
            );

        return CatalogBuildOutcome<CatalogImportPlans>.Done(plans);

        async Task<string?> RunAsync(List<Edit> edits)
        {
            foreach (var edit in edits)
            {
                var result = await edit(editorId, ct).ConfigureAwait(false);

                if (!result.Saved)
                    return result.Error ?? "Not saved.";

                saved = true;
            }

            return null;
        }
    }

    /// <summary>
    /// What a capture would do to the catalogue as it is. <paramref name="before"/> is the
    /// earlier plan of the same request, not made yet: the Builders Club's plan takes each page
    /// it makes shown in both as the page it will be rather than making one, and, in a catalogue
    /// with no tab yet, goes under a tab it makes. <paramref name="known"/> are the pages here the
    /// normal catalogue's capture, taken in with this one, has; null when it was not given.
    /// </summary>
    private async Task<Work> PlanWorkAsync(
        Source source,
        bool removeUnknownPages,
        bool addMissingCurrencies,
        CancellationToken ct,
        Work? before = null,
        IReadOnlySet<int>? known = null
    )
    {
        var madeBoth = before?.BothNames;
        var builders = source.Type == CatalogType.BuildersClub;
        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var pages = await db
            .CatalogPages.AsNoTracking()
            .Select(x => new SavedPage(
                x.Id,
                x.ParentEntityId,
                x.Name,
                x.Localization,
                x.Icon,
                x.Layout,
                x.ImageData,
                x.TextData,
                x.Display,
                x.SortOrder,
                x.FolderOnly,
                x.SafeFromImports
            ))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Planned beside the earlier plan: without what it removes, and shown as it leaves them.
        if (before is not null)
            pages =
            [
                .. pages
                    .Where(x => !before.RemovedPages.Contains(x.Id))
                    .Select(x =>
                        before.TakenOut.TryGetValue(x.Id, out var shown)
                            ? x with
                            {
                                Display = shown,
                            }
                            : x
                    ),
            ];

        if (pages.Where(x => x.ParentId is null).MinBy(x => x.Id) is not { } ourRoot)
            return Work.Refused("This catalog has no root page.");

        var pagesById = pages.ToDictionary(x => x.Id);
        var byParent = pages.Where(x => x.ParentId is not null).ToLookup(x => x.ParentId!.Value);

        List<SavedPage> Children(int id) =>
            [
                .. byParent[id]
                    .OrderBy(x => x.SortOrder)
                    .ThenBy(x => x.Localization)
                    .ThenBy(x => x.Id),
            ];

        bool LeadsToBuildersClub(SavedPage page) =>
            page.Display.IsInBuildersClub() || Children(page.Id).Any(LeadsToBuildersClub);

        // Habbo's Builders Club is its normal catalogue's furni tab cut down, so its pages go
        // under the tab named as its category is. With none, under the first tab that leads to
        // its pages, as the catalogue cuts it, else the first tab there is: a tab here before
        // one the normal catalogue's plan makes, which has no id until it is made. The normal
        // catalogue's tabs are its root's.
        var under = CatalogPageRef.Saved(ourRoot.Id);
        int? underId = ourRoot.Id;
        var category = string.Empty;

        if (builders)
        {
            var tabs = Children(ourRoot.Id)
                .Where(x => x.Display != CatalogPageDisplay.Invisible)
                .ToList();
            var categoryName = (source.Root.Children ?? [])
                .FirstOrDefault(x => x.Visible)
                ?.PageName?.Trim();

            var made = before?.MadeTabs ?? [];

            bool Named(string? name) =>
                categoryName is { Length: > 0 }
                && string.Equals(name?.Trim(), categoryName, StringComparison.Ordinal);

            var madeTab =
                tabs.Any(x => Named(x.Name)) ? null
                : made.FirstOrDefault(x => Named(x.Name)) is { } madeNamed ? madeNamed
                : tabs.Any(LeadsToBuildersClub) ? null
                : made.FirstOrDefault(x => x.LeadsToBuildersClub) is { } madeLeading ? madeLeading
                : tabs.Count > 0 ? null
                : made.FirstOrDefault();

            if (madeTab is not null)
            {
                // Planned only: applied, this plan is worked out again once the tab is made.
                under = CatalogPageRef.Saved(0);
                underId = null;
                category = madeTab.Localization;
            }
            else if (
                (
                    tabs.FirstOrDefault(x => Named(x.Name))
                    ?? tabs.FirstOrDefault(LeadsToBuildersClub)
                    ?? tabs.FirstOrDefault()
                ) is
                { } saved
            )
            {
                under = CatalogPageRef.Saved(saved.Id);
                underId = saved.Id;
                category = saved.Localization;
            }
            else
                return Work.Refused(
                    "This catalog has no tab to put the Builders Club pages under: take the normal catalogue in first, or with it."
                );
        }

        // The pages this catalogue's import brings in line: the second of a name in the capture
        // is the second here, so a capture that has a name twice takes in the same pages again.
        // The Builders Club's own pages and those it shares with the normal catalogue are kept
        // apart, so a page both show is never matched to a copy only the Builders Club has.
        bool Takes(CatalogPageDisplay display) => display.IsIn(source.Type);

        var ownByName = ByName(x =>
            !x.Safe && Takes(x.Display) && !(builders && x.Display == CatalogPageDisplay.Both)
        );
        var sharedByName = builders
            ? ByName(x => x.Display == CatalogPageDisplay.Both)
            : [with(StringComparer.Ordinal)];

        // The pages only the other catalogue shows, but for tabs: one the other catalogue's
        // import made alone, before this one, is the same page by its name, to be shown in both.
        var otherByName = ByName(x =>
            !x.Safe
            && x.ParentId != ourRoot.Id
            && x.Display
                == (builders ? CatalogPageDisplay.Regular : CatalogPageDisplay.BuildersClubOnly)
        );

        // The pages this catalogue shows that an import leaves alone, each the capture's page of
        // its name when no other page here is; the Builders Club leaves every page both show. And
        // the names of those only the other catalogue shows: not to be made this one's too, so
        // this one has a page of its own by the name.
        var safeByName = ByName(x =>
            x.Safe && Takes(x.Display) && !(builders && x.Display == CatalogPageDisplay.Both)
        );
        var safeElsewhere = pages
            .Where(x => x.Safe && !Takes(x.Display) && !string.IsNullOrWhiteSpace(x.Name))
            .Select(x => x.Name!.Trim())
            .ToHashSet(StringComparer.Ordinal);

        Dictionary<string, Queue<SavedPage>> ByName(Func<SavedPage, bool> include) =>
            pages
                .Where(x =>
                    x.ParentId is not null && include(x) && !string.IsNullOrWhiteSpace(x.Name)
                )
                .GroupBy(x => x.Name!.Trim(), StringComparer.Ordinal)
                .ToDictionary(
                    g => g.Key,
                    g => new Queue<SavedPage>(g.OrderBy(x => x.Safe).ThenBy(x => x.Id)),
                    StringComparer.Ordinal
                );

        var definitions = await db
            .FurnitureDefinitions.AsNoTracking()
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.ProductType,
                x.SpriteId,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byClass = definitions
            .GroupBy(x => (x.Name, x.ProductType))
            .ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        var bySprite = definitions
            .GroupBy(x => (x.ProductType, x.SpriteId))
            .ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        var points = await db
            .CurrencyTypes.AsNoTracking()
            .Where(x => x.ActivityPointType != null)
            .Select(x => new
            {
                x.Id,
                x.ActivityPointType,
                x.Enabled,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var currencies = points
            .Where(x => x.Enabled)
            .GroupBy(x => x.ActivityPointType!.Value)
            .ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        var turnedOff = points
            .Select(x => x.ActivityPointType!.Value)
            .Where(x => !currencies.ContainsKey(x))
            .ToHashSet();

        // A limited series is set up here by hand, and sold where it was put.
        var limited = (
            await db
                .LtdSeries.AsNoTracking()
                .Select(x => x.CatalogProduct!.CatalogOfferEntityId)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToHashSet();

        // Every page's, as a page only the other catalogue shows may become this one's too.
        var offers = (
            await db
                .CatalogOffers.AsNoTracking()
                .Select(x => new SavedOffer(
                    x.Id,
                    x.CatalogPageEntityId,
                    x.LocalizationId,
                    x.CostCredits,
                    x.CostCurrency,
                    x.CurrencyTypeId,
                    x.CanGift,
                    x.CanBundle,
                    x.ClubLevel,
                    x.Visible,
                    x.SortOrder,
                    x.Products!.OrderBy(p => p.Id)
                        .Select(p => new SavedProduct(
                            p.ProductType,
                            p.FurnitureDefinitionEntityId,
                            p.ExtraParam,
                            p.Quantity,
                            p.SubscriptionType,
                            p.SubscriptionDays,
                            p.FurniLimitIncrease
                        ))
                        .ToList(),
                    // A club gift and a membership are never moved or taken away: one the capture
                    // does not list is the hotel's own.
                    x.ClubGiftDaysRequired == null
                        && !x.Products!.Any(p => p.SubscriptionType != null)
                ))
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToLookup(x => x.PageId);

        var work = new Work(source.Type, category, editor);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var unpriced = new SortedDictionary<int, int>();
        var unopened = new List<string>();
        var matched = new HashSet<int>();
        var matchedNodes = new Dictionary<CatalogCaptureNode, int>(
            ReferenceEqualityComparer.Instance
        );
        var madeShared = new List<string>();
        var sharedNames = new HashSet<string>(StringComparer.Ordinal);

        // The capture's offers with no offer like them on their page here, and the offers of
        // the pages matched that the capture no longer has there, with those of the pages it
        // removes: those move to where it has them now, rather than being made again, or go.
        var homeless = new List<Homeless>();
        var leaving = new List<(PlanPage Page, SavedOffer Offer)>();

        // Habbo's offers by the offer here they are, and those this import makes, so a featured
        // item that opens one opens it here.
        var ours = new Dictionary<int, int>();
        var adding = new HashSet<int>();

        // Habbo's Builders Club tree is its root, its one category, then the pages; the normal
        // catalogue's is its root, then the tabs.
        var top = builders
            ? (source.Root.Children ?? [])
                .SelectMany(heading =>
                    (heading.Children ?? []).Select(node =>
                        (Node: node, Above: $"/{heading.PageName}")
                    )
                )
                .ToList()
            : [.. (source.Root.Children ?? []).Select(node => (Node: node, Above: string.Empty))];

        // The tab of the normal catalogue being planned, when the plan makes it.
        MadeTab? makingTab = null;

        foreach (var (node, above) in top)
        {
            makingTab = null;
            Visit(node, under, above, false, tab: !builders);
        }

        if (underId is { } orderUnder)
            OrderChildren(orderUnder, top.Select(x => x.Node));

        // A copy of a page both show that only the Builders Club has, hidden below: what it sells
        // can move to where the capture has it, and the rest stays on it.
        var hiding = new List<SavedOffer>();
        var staying = new List<string>();

        foreach (var page in pages.Where(x => x.ParentId is not null && !matched.Contains(x.Id)))
        {
            if (page.Safe)
            {
                if (Takes(page.Display))
                    work.LeaveSafe(page, PathOf(page));
            }
            // Out of this catalogue, the safe page under it could not be reached.
            else if (LeadsToSafe(page))
                continue;
            else if (removeUnknownPages && Goes(page))
            {
                var gone = work.RemovePage(page);

                leaving.AddRange(
                    offers[page.Id]
                        .OrderBy(x => x.SortOrder)
                        .ThenBy(x => x.Id)
                        .Select(x => (gone, x))
                );
            }
            else if (
                removeUnknownPages
                && !builders
                && page.Display != CatalogPageDisplay.BuildersClubOnly
                && SellsByHand(page)
            )
                staying.Add(page.Localization);
            // A page both show leaves this catalogue only.
            else if (removeUnknownPages && page.Display == CatalogPageDisplay.Both)
                work.TakeOut(page);
            // An import made before the two were one page left it: the page is there once.
            else if (
                page.Display == CatalogPageDisplay.BuildersClubOnly
                && sharedNames.Contains(page.Name?.Trim() ?? string.Empty)
            )
            {
                work.TakeOut(page);
                hiding.AddRange(offers[page.Id].OrderBy(x => x.SortOrder).ThenBy(x => x.Id));
            }
        }

        // Each offer the capture has that no page here has where it wants it: moved from a page
        // that no longer has it, the one most like it first, else made. An offer hidden here is
        // not one Habbo sells, so only one the capture hides is it, moved.
        var pool = leaving.Select(x => x.Offer).Concat(hiding).Where(x => !ByHand(x)).ToList();
        var homes = new SavedOffer?[homeless.Count];
        var moved = new HashSet<int>();
        var soldTwice = new List<string>();

        foreach (var exact in new[] { true, false })
            for (var i = 0; i < homeless.Count; i++)
            {
                if (homes[i] is not null)
                    continue;

                homes[i] = pool.FirstOrDefault(x =>
                    !moved.Contains(x.Id)
                    && (x.Visible || !homeless[i].Draft.Visible)
                    && SameItems(x, homeless[i].Draft)
                    && (!exact || !Differs(x, homeless[i].Draft))
                );

                if (homes[i] is { } home)
                    moved.Add(home.Id);
            }

        for (var i = 0; i < homeless.Count; i++)
        {
            var (page, target, draft, habboId) = homeless[i];

            if (homes[i] is { } home)
            {
                work.MoveOffer(page, home.Id, target, draft);
                ours.TryAdd(habboId, home.Id);
            }
            else
            {
                work.AddOffer(page, target, draft);
                adding.Add(habboId);

                if (ClubMembershipLike(draft, target) is { } alike)
                    soldTwice.Add(
                        $"{alike.LocalizationId} on {pagesById[alike.PageId].Localization}"
                    );
            }
        }

        foreach (var (page, offer) in leaving.Where(x => !moved.Contains(x.Offer.Id)))
            if (ByHand(offer))
                work.KeptOffers++;
            else
                work.RemoveOffer(page, offer.Id);

        if (!builders && FrontPageOf(source) is { } frontPage)
            await PlanFeaturedAsync(frontPage).ConfigureAwait(false);

        if (madeShared.Count > 0)
            work.Warnings.Add(
                $"{madeShared.Count} pages are in the normal catalogue's log too, but no page here or of its import is shown in both by their names: they are made here, shown in both ({string.Join(", ", madeShared.Take(LISTED_MAX))}{(madeShared.Count > LISTED_MAX ? $" and {madeShared.Count - LISTED_MAX} more" : string.Empty)})."
            );

        if (staying.Count > 0)
            work.Warnings.Add(
                $"{staying.Count} pages the capture does not have stay, with the pages above them: they sell limited series, club gifts or memberships, which an import never takes away ({string.Join(", ", staying.Take(LISTED_MAX))}{(staying.Count > LISTED_MAX ? $" and {staying.Count - LISTED_MAX} more" : string.Empty)})."
            );

        if (soldTwice.Count > 0)
            work.Warnings.Add(
                $"{soldTwice.Count} Habbo Club memberships here last as long as one of Habbo's and are on another page. The club window lists both, so hide or delete the one not wanted: {string.Join(", ", soldTwice.Take(LISTED_MAX))}{(soldTwice.Count > LISTED_MAX ? $" and {soldTwice.Count - LISTED_MAX} more" : string.Empty)}."
            );

        foreach (var (type, count) in unpriced)
            work.Warnings.Add(
                turnedOff.Contains(type)
                    ? $"{count} offers are priced in activity points of type {type}, a currency that is turned off here: they cost their credits only. Turn it on under Catalog > Currencies to charge it."
                : CanAdd(type)
                    ? $"{count} offers are priced in activity points of type {type}, which this hotel has no currency for: they cost their credits only, unless the import adds missing currencies."
                : $"{count} offers are priced in activity points of type {type}, which this hotel can have no currency for: they cost their credits only."
            );

        if (unopened.Count > 0)
            work.Warnings.Add(
                $"{unopened.Count} pages of the index were never opened in the capture, so a page here keeps what it shows and sells and a new one sells nothing: {string.Join(", ", unopened.Take(LISTED_MAX))}{(unopened.Count > LISTED_MAX ? $" and {unopened.Count - LISTED_MAX} more" : string.Empty)}."
            );

        work.MissingClasses.AddRange(missing);

        // The pictures the pages are to show that this hotel has no file of: the client shows
        // nothing there until they are taken in from Habbo and published.
        if (images is not null)
            work.MissingPictures.AddRange(
                work.Pictures.Where(x => !x.Contains('/') && !x.Contains('\\'))
                    .Where(x => images.FilePathOf(x) is null)
                    .Order(StringComparer.Ordinal)
            );

        // Last, once what moves off the pages that go has moved.
        work.DeleteRemoved();

        return work;

        // A currency staff turned off is there to be turned on again, not to be added a second time.
        bool CanAdd(int type) =>
            !turnedOff.Contains(type)
            && type is >= 0 and <= AdminCurrencyEditor.ACTIVITY_POINT_TYPE_MAX;

        // Sold from where staff set it up, and never in what an import brings.
        bool ByHand(SavedOffer offer) => !offer.Movable || limited.Contains(offer.Id);

        bool SellsByHand(SavedPage page) => offers[page.Id].Any(ByHand);

        // A Habbo Club membership on another page as long as the one the draft gives: the club
        // window lists every one shown in the normal catalogue, hidden pages' too.
        SavedOffer? ClubMembershipLike(CatalogOfferDraft draft, CatalogPageRef target) =>
            draft is { Visible: true, Product.Subscription: SubscriptionType.HabboClub }
                ? offers
                    .Where(x =>
                        x.Key != target.Id
                        && pagesById.TryGetValue(x.Key, out var on)
                        && on.Display != CatalogPageDisplay.BuildersClubOnly
                    )
                    .SelectMany(x => x)
                    .FirstOrDefault(x => x.Visible && SameItems(x, draft))
                : null;

        // Whether a page is one the capture lacks that can be deleted: this catalogue's alone (or
        // the normal one's, when its capture was given too and lacks it), selling nothing set up
        // by hand, with every page under it going too or put elsewhere by an import.
        bool Goes(SavedPage page) =>
            !matched.Contains(page.Id)
            && !page.Safe
            && page.Id != underId
            && page.Display switch
            {
                CatalogPageDisplay.Both => false,
                CatalogPageDisplay.BuildersClubOnly => builders,
                _ => !builders || known?.Contains(page.Id) == false,
            }
            && !SellsByHand(page)
            && Children(page.Id)
                .All(x => work.Placed.Contains(x.Id) || known?.Contains(x.Id) == true || Goes(x));

        // Whether a page this catalogue shows and an import leaves alone stays under this one.
        bool LeadsToSafe(SavedPage page) =>
            Children(page.Id)
                .Any(x =>
                    (x.Safe && Takes(x.Display)) || (!work.Placed.Contains(x.Id) && LeadsToSafe(x))
                );

        // A page here as the capture's pages are named: the link names of the pages down to it.
        string PathOf(SavedPage page) =>
            page.ParentId is { } parentId && pagesById.TryGetValue(parentId, out var above)
                ? $"{PathOf(above)}/{page.Name?.Trim() ?? page.Localization}"
                : string.Empty;

        // The safe page here that is the capture's page of a name: one this catalogue shows, when
        // no page an import can change is it.
        SavedPage? SafePage(string name) =>
            ownByName.GetValueOrDefault(name) is not { Count: > 0 }
            && (!builders || sharedByName.GetValueOrDefault(name) is not { Count: > 0 })
            && safeByName.TryGetValue(name, out var safe)
            && safe.TryDequeue(out var page)
                ? page
                : null;

        // Whether a page here is above a safe one that the capture has it under: as the safe page
        // stays where it is, the one above it has to as well.
        bool HoldsSafe(SavedPage page, CatalogPageRef parent)
        {
            var safe = false;

            for (
                var at = parent.Id;
                at is { } id && pagesById.TryGetValue(id, out var saved);
                at = saved.ParentId
            )
            {
                if (id == page.Id)
                    return safe;

                safe |= saved.Safe;
            }

            return false;
        }

        void Visit(
            CatalogCaptureNode node,
            CatalogPageRef parent,
            string above,
            bool hiddenAbove,
            bool tab = false
        )
        {
            var name = node.PageName?.Trim() ?? string.Empty;
            var path = $"{above}/{name}";
            source.Pages.TryGetValue(node.PageId, out var captured);
            var capturedOffers = Distinct(captured?.Offers ?? []);
            var hidden = hiddenAbove || !node.Visible;

            if (builders && !node.Visible)
            {
                work.Skipped.Add(
                    new CatalogImportSkip(
                        path,
                        "hidden in Habbo's Builders Club, and a page here is shown there or not in it",
                        capturedOffers.Count + Below(node)
                    )
                );

                return;
            }

            // Left as it is, whatever the capture has for it; the pages under it are still taken in.
            if (SafePage(name) is { } safePage)
            {
                work.Names.Add(name);
                matched.Add(safePage.Id);
                work.LeaveSafe(safePage, path);

                foreach (var child in node.Children ?? [])
                    Visit(child, CatalogPageRef.Saved(safePage.Id), path, hidden);

                OrderChildren(safePage.Id, node.Children ?? []);

                return;
            }

            var opened = node.PageId <= 0 || captured is not null;

            if (!opened)
                unopened.Add(path);

            // A page the other log shows too is one page here, shown in both catalogues; never a
            // tab, which the Builders Club does not show. So is one by the name of a page here
            // that both show already (in the Builders Club), or that only the other catalogue
            // shows - its import made alone, and given both logs, one the other log shows too.
            var sharing = !tab && !hidden && name.Length > 0;
            var other =
                sharing
                && (source.Shared?.Contains(name) ?? true)
                && otherByName.TryGetValue(name, out var others)
                && others.Count > 0;
            var shared =
                sharing
                && (
                    (source.Shared?.Contains(name) == true && !safeElsewhere.Contains(name))
                    || other
                    || (sharedByName.TryGetValue(name, out var left) && left.Count > 0)
                );

            var draft = new CatalogPageDraft(
                (node.Localization ?? name).Trim(),
                name.Length == 0 ? null : name,
                node.Icon,
                captured?.Layout is { Length: > 0 } layout ? layout : HEADING_LAYOUT,
                [.. captured?.Localization?.ImageDatas ?? []],
                [.. captured?.Localization?.TextDatas ?? []],
                shared ? CatalogPageDisplay.Both
                    : builders ? CatalogPageDisplay.BuildersClubOnly
                    : hidden ? CatalogPageDisplay.Invisible
                    : CatalogPageDisplay.Regular,
                // Habbo sends a heading with no page of its own, as "Hot now", as page -1.
                node.PageId < 0
            );

            if (editor.CheckNewPage(draft) is { } refusedPage)
            {
                work.Skipped.Add(
                    new CatalogImportSkip(path, refusedPage, capturedOffers.Count + Below(node))
                );

                return;
            }

            if (!builders && draft.Display == CatalogPageDisplay.Both)
            {
                work.BothNames.Add(name);
                makingTab?.LeadsToBuildersClub = true;
            }

            // What a page both show is and sells is the normal catalogue's to say, the Builders
            // Club having no prices; its import takes in only the pages under it that it alone has.
            var makeBoth = false;

            if (
                builders
                && shared
                && (
                    (
                        sharedByName.TryGetValue(name, out var both)
                        && both.TryDequeue(out var candidate)
                    ) || (other && (makeBoth = otherByName[name].TryDequeue(out candidate)))
                )
                && candidate is { } sharedPage
            )
            {
                work.Names.Add(name);
                sharedNames.Add(name);
                matched.Add(sharedPage.Id);
                matchedNodes[node] = sharedPage.Id;

                if (sharedPage.Safe)
                    work.LeaveSafe(sharedPage, path);
                else
                    work.Share(sharedPage, path, makeBoth);

                foreach (var child in node.Children ?? [])
                    Visit(child, CatalogPageRef.Saved(sharedPage.Id), path, hidden);

                OrderChildren(sharedPage.Id, node.Children ?? []);

                return;
            }

            work.Pictures.UnionWith(draft.ImageData.Select(x => x.Trim()).Where(x => x.Length > 0));

            // Planned beside the normal catalogue's plan, which makes the page in both: the
            // page it will be, with what only the Builders Club has under it.
            if (builders && shared && madeBoth?.Contains(name) == true)
            {
                work.Names.Add(name);
                sharedNames.Add(name);
                work.ShareMade(name, draft.Localization, path);

                foreach (var child in node.Children ?? [])
                    Visit(child, CatalogPageRef.Saved(0), path, hidden);

                return;
            }

            if (builders && shared)
            {
                sharedNames.Add(name);

                if (source.Shared?.Contains(name) == true)
                    madeShared.Add(path);
            }

            var wanted = new List<(int HabboId, CatalogOfferDraft Draft)>();

            foreach (var offer in capturedOffers)
                if (OfferDraft(offer, path) is { } offerDraft)
                    wanted.Add((offer.Id, offerDraft));

            work.Names.Add(name);

            // In the normal catalogue, a page by the name that only the Builders Club shows is
            // the one to show in both, when this catalogue has none of its own by it.
            if (
                name.Length > 0
                && !(builders && shared)
                && (
                    (ownByName.TryGetValue(name, out var same) && same.TryDequeue(out var found))
                    || (!builders && other && otherByName[name].TryDequeue(out found))
                )
                && found is { } existing
            )
            {
                // Without the Builders Club's log, what it shows is not this import's to change.
                if (
                    !builders
                    && source.Shared is null
                    && existing.Display == CatalogPageDisplay.Both
                    && !hidden
                )
                    draft = draft with { Display = CatalogPageDisplay.Both };

                // Never opened, what Habbo shows and sells on it is not known: that stays as it is.
                if (!opened)
                    draft = draft with
                    {
                        Layout = existing.Layout,
                        ImageData = [.. existing.ImageData ?? []],
                        TextData = [.. existing.TextData ?? []],
                    };

                matched.Add(existing.Id);
                matchedNodes[node] = existing.Id;
                var page = work.Keep(
                    existing,
                    draft,
                    path,
                    HoldsSafe(existing, parent)
                        ? CatalogPageRef.Saved(existing.ParentId!.Value)
                        : parent
                );
                var have = opened
                    ? offers[existing.Id].OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToList()
                    : [];
                var used = new HashSet<int>();
                var order = new List<int>();

                // An offer already as the capture has it first, then the first left that gives
                // the same: a page selling one item several ways pairs them up alike each time.
                var pairs = new SavedOffer?[wanted.Count];

                foreach (var exact in new[] { true, false })
                    for (var i = 0; i < wanted.Count; i++)
                    {
                        if (pairs[i] is not null)
                            continue;

                        pairs[i] = have.FirstOrDefault(x =>
                            !used.Contains(x.Id)
                            && SameItems(x, wanted[i].Draft)
                            && (!exact || !Differs(x, wanted[i].Draft))
                        );

                        if (pairs[i] is { } paired)
                            used.Add(paired.Id);
                    }

                for (var i = 0; i < wanted.Count; i++)
                {
                    var (habboId, offerDraft) = wanted[i];
                    var saved = pairs[i];

                    if (saved is null)
                    {
                        homeless.Add(
                            new Homeless(
                                page,
                                CatalogPageRef.Saved(existing.Id),
                                offerDraft,
                                habboId
                            )
                        );
                        continue;
                    }

                    ours.TryAdd(habboId, saved.Id);
                    order.Add(saved.Id);

                    if (Differs(saved, offerDraft))
                        work.ChangeOffer(page, saved.Id, offerDraft with { PageId = existing.Id });
                    else
                        work.UnchangedOffers++;
                }

                leaving.AddRange(have.Where(x => !used.Contains(x.Id)).Select(x => (page, x)));

                if (!opened)
                    work.KeptOffers += offers[existing.Id].Count();

                // The capture's offers in its order, after what stays that it does not have: each
                // moved to the end in turn, as a move takes the offer out before putting it back.
                var positions = have.Select((x, i) => (x.Id, i)).ToDictionary(x => x.Id, x => x.i);
                var kept = have.Count - used.Count;

                if (order.Where((id, i) => positions[id] != kept + i).Any())
                    foreach (var offerId in order)
                        work.Order.Add(
                            (who, token) =>
                                editor.MoveOfferAsync(
                                    who,
                                    offerId,
                                    existing.Id,
                                    int.MaxValue,
                                    token
                                )
                        );

                foreach (var child in node.Children ?? [])
                    Visit(child, CatalogPageRef.Saved(existing.Id), path, hidden);

                // The capture's pages under this one, in its order, after those it does not have.
                OrderChildren(existing.Id, node.Children ?? []);
            }
            else
            {
                var made = work.AddPage(parent, draft, path);

                if (tab && !hidden)
                    work.MadeTabs.Add(makingTab = new MadeTab(name, draft.Localization));

                foreach (var (habboId, offerDraft) in wanted)
                    homeless.Add(new Homeless(made, made.Ref, offerDraft, habboId));

                foreach (var child in node.Children ?? [])
                    Visit(child, made.Ref, path, hidden);
            }
        }

        // Each catalogue puts only its own pages in order, and the Builders Club leaves the pages
        // both show to the normal catalogue's: so neither import undoes the other's order.
        bool Orders(SavedPage page) =>
            builders
                ? page.Display == CatalogPageDisplay.BuildersClubOnly
                : page.Display != CatalogPageDisplay.BuildersClubOnly;

        void OrderChildren(int parentId, IEnumerable<CatalogCaptureNode> nodes)
        {
            var mine = nodes
                .Select(x => matchedNodes.GetValueOrDefault(x))
                .Where(x =>
                    x != 0
                    && pagesById[x].ParentId == parentId
                    && Orders(pagesById[x])
                    && !pagesById[x].Safe
                )
                .ToList();
            var siblings = Children(parentId).Where(Orders).ToList();

            // The pages the capture does not have, then its own, with each safe page in the place
            // it has now.
            List<int> wanted =
            [
                .. siblings.Where(x => !x.Safe && !mine.Contains(x.Id)).Select(x => x.Id),
                .. mine,
            ];

            for (var i = 0; i < siblings.Count; i++)
                if (siblings[i].Safe)
                    wanted.Insert(i, siblings[i].Id);

            // As many from the start as are in that order already stay; the rest are each moved to
            // the end in turn.
            var kept = 0;
            var last = -1;

            foreach (var pageId in wanted)
            {
                var at = siblings.FindIndex(x => x.Id == pageId);

                if (at <= last)
                    break;

                last = at;
                kept++;
            }

            foreach (var pageId in wanted.Skip(kept))
                work.Order.Add(
                    (who, token) => editor.MovePageAsync(who, pageId, parentId, int.MaxValue, token)
                );
        }

        CatalogOfferDraft? OfferDraft(CatalogCaptureOffer offer, string path)
        {
            var what = $"{path}: offer {offer.Id} {offer.LocalizationId}";

            if (builders && offer.Products is not [_])
                return Skip("it gives more or less than one item");

            var products = offer.Products ?? [];
            var gives = new List<CatalogProductDraft>(Math.Max(1, products.Length));

            foreach (var product in products)
            {
                if (ProductDraft(product, offer, what) is not { } productDraft)
                    return null;

                gives.Add(productDraft);
            }

            if (gives.Count == 0)
            {
                // Habbo sends its Builders Club offers with no products: the name key says what
                // each gives.
                if (
                    !BuildersClubProductCodes.TryRead(
                        offer.LocalizationId,
                        out var days,
                        out var furniLimitIncrease
                    )
                )
                    return Skip("it gives nothing");

                gives.Add(
                    new CatalogProductDraft(
                        ProductType.HabboClub,
                        null,
                        null,
                        1,
                        SubscriptionType.BuildersClub,
                        days,
                        furniLimitIncrease
                    )
                );
            }

            var costCurrency = Math.Max(0, offer.CostCurrency);
            int? currencyId = null;

            if (costCurrency > 0)
            {
                if (currencies.TryGetValue(offer.CostCurrencyType, out var id))
                    currencyId = id;
                else if (addMissingCurrencies && CanAdd(offer.CostCurrencyType))
                    currencyId = CURRENCY_TO_ADD;
                else
                {
                    unpriced[offer.CostCurrencyType] =
                        unpriced.GetValueOrDefault(offer.CostCurrencyType) + 1;
                    costCurrency = 0;
                }
            }

            // A badge, a bot, a pet or a membership is given once per purchase, so the editor never
            // lets one be bought in bulk; asking for it would differ from what is saved every time.
            var oncePerPurchase = gives.Any(x =>
                x.Type
                    is ProductType.Badge
                        or ProductType.Robot
                        or ProductType.Pet
                        or ProductType.HabboClub
            );
            var draft = new CatalogOfferDraft(
                0,
                (
                    offer.LocalizationId is { Length: > 0 } localization
                        ? localization
                        : products.FirstOrDefault()?.ClassName ?? string.Empty
                ).Trim(),
                Math.Max(0, offer.CostCredits),
                costCurrency,
                currencyId,
                offer.CanGift,
                offer.CanBundle && !oncePerPurchase,
                Math.Clamp(offer.ClubLevel, 0, 2),
                offer.Visible,
                gives.Count == 1 ? gives[0] : null,
                null,
                gives.Count == 1 ? null : gives
            );

            if (editor.CheckNewOffer(draft) is { } refused)
                return Skip(refused);

            // Only for an offer taken in, so a currency nothing is priced in is never added.
            if (currencyId == CURRENCY_TO_ADD)
                work.CurrenciesToAdd[offer.CostCurrencyType] =
                    work.CurrenciesToAdd.GetValueOrDefault(offer.CostCurrencyType) + 1;

            return draft;

            CatalogOfferDraft? Skip(string reason)
            {
                work.Skipped.Add(new CatalogImportSkip(what, reason, 1));

                return null;
            }
        }

        CatalogProductDraft? ProductDraft(
            CatalogCaptureProduct product,
            CatalogCaptureOffer offer,
            string what
        )
        {
            if (!ProductTypes.TryGetValue(product.ProductType ?? string.Empty, out var type))
                return Skip(
                    $"it gives a kind of product this hotel has none of ({product.ProductType})"
                );

            if (product.LimitedSize > 0)
                return Skip("it is a limited edition; set a limited series up here by hand");

            var quantity = Math.Max(1, product.Quantity);
            var extraParam = product.ExtraParam is { Length: > 0 } extra ? extra : null;

            if (type is ProductType.Floor or ProductType.Wall)
            {
                var className = product.ClassName is { Length: > 0 } named ? named : null;

                if (
                    builders
                    && className?.StartsWith(
                        CREDIT_FURNI_PREFIX,
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                    return Skip("credit furni are never lent");

                if (className is null && product.SpriteId <= 0)
                    return Skip("the capture names no class for it");

                var found = className is not null
                    ? byClass.TryGetValue((className, type), out var byName)
                        ? byName
                        : (int?)null
                    : bySprite.TryGetValue((type, product.SpriteId), out var sprite)
                        ? sprite
                        : null;

                if (found is not { } definitionId)
                {
                    var item = className
                        ?? $"{(type == ProductType.Floor ? "floor" : "wall")} sprite {product.SpriteId}";
                    missing.Add(item);

                    return Skip($"no furniture here is {item}");
                }

                return new CatalogProductDraft(type, definitionId, extraParam, quantity);
            }

            if (builders)
                return Skip("it gives no floor or wall item");

            switch (type)
            {
                // The client knows an effect by the sprite it sends; the editor keeps the id as
                // the extra parameter.
                case ProductType.Effect:
                    return new CatalogProductDraft(
                        type,
                        null,
                        product.SpriteId.ToString(CultureInfo.InvariantCulture),
                        quantity
                    );
                case ProductType.Badge:
                case ProductType.Robot:
                    return new CatalogProductDraft(type, null, extraParam, 1);
                // A pet's type is its extra parameter, or the digits the offer's name ends in
                // (a0 pet3), which the pet page reads too.
                case ProductType.Pet:
                    var petType = extraParam ?? TrailingDigits(offer.LocalizationId);

                    return petType is null
                        ? Skip("it names no pet type")
                        : new CatalogProductDraft(type, null, petType, 1);
                // Builders Club's come with no product at all, and are read from their name keys.
                case ProductType.HabboClub:
                    return product.SubscriptionDays > 0
                        ? new CatalogProductDraft(
                            type,
                            null,
                            null,
                            1,
                            SubscriptionType.HabboClub,
                            product.SubscriptionDays
                        )
                        : Skip(
                            "it is a Habbo Club membership, and the capture does not say of how many days"
                        );
                default:
                    return Skip(
                        $"it gives a kind of product this hotel has none of ({product.ProductType})"
                    );
            }

            CatalogProductDraft? Skip(string reason)
            {
                work.Skipped.Add(new CatalogImportSkip(what, reason, 1));

                return null;
            }
        }

        int Below(CatalogCaptureNode node) =>
            (node.Children ?? []).Sum(x =>
                (
                    source.Pages.TryGetValue(x.PageId, out var page)
                        ? Distinct(page.Offers ?? []).Count
                        : 0
                ) + Below(x)
            );

        // Habbo's featured items, to replace this hotel's: each opening what it opened there and
        // ending when it ended there. Saved now when every offer one opens is here; one that
        // opens an offer this import makes is saved once it is made, as the plan is worked out
        // again then.
        async Task PlanFeaturedAsync(CatalogCapturePage frontPage)
        {
            var now = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime;
            var readAt = source.ReadAt is { } at ? Utc(at) : now;
            var offerPages = OfferPages(source);
            var items = new List<(CatalogFeaturedItemDraft Draft, bool Making, string? Note)>();
            var skipped = new List<CatalogImportSkip>();
            var counted = false;

            foreach (var item in (frontPage.FrontPageItems ?? []).OrderBy(x => x.Position))
            {
                var title = item.ItemName?.Trim() ?? string.Empty;
                var what = $"featured item {item.Position} {title}".TrimEnd();
                DateTime? ends = null;

                if (item.ExpiresAtUtc is { } given)
                    ends = Utc(given);
                else if (item.ExpirationSeconds > 0)
                {
                    ends = readAt.AddSeconds(item.ExpirationSeconds);
                    counted = true;
                }

                if (ends is { } end)
                {
                    // In whole seconds, as Habbo counts them, so the end saved reads back the same.
                    end = end.AddTicks(-(end.Ticks % TimeSpan.TicksPerSecond));
                    ends = end;

                    if (end <= now)
                    {
                        skipped.Add(new CatalogImportSkip(what, $"it ended at {end:u}", 0));
                        continue;
                    }
                }

                CatalogFrontPageItemType type;
                string value;
                var making = false;
                string? note = null;

                switch ((CatalogFrontPageItemType)item.Type)
                {
                    case CatalogFrontPageItemType.Page:
                        type = CatalogFrontPageItemType.Page;
                        value = item.CataloguePageLocation?.Trim() ?? string.Empty;

                        if (value.Length > 0 && !HasPage(value))
                        {
                            skipped.Add(
                                new CatalogImportSkip(
                                    what,
                                    $"it opens the page {value}, which neither this catalogue nor the capture has",
                                    0
                                )
                            );
                            continue;
                        }

                        break;
                    case CatalogFrontPageItemType.Offer:
                        if (item.ProductOfferId is not ({ } habboId and > 0))
                        {
                            skipped.Add(new CatalogImportSkip(what, "it names no offer", 0));
                            continue;
                        }

                        if (ours.TryGetValue(habboId, out var offerId))
                        {
                            type = CatalogFrontPageItemType.Offer;
                            value = offerId.ToString(CultureInfo.InvariantCulture);
                            note = offerId == habboId ? null : $"Habbo's offer {habboId}";
                        }
                        else if (adding.Contains(habboId))
                        {
                            type = CatalogFrontPageItemType.Offer;
                            value = habboId.ToString(CultureInfo.InvariantCulture);
                            making = true;
                            note = $"Habbo's offer {habboId}, which this import makes";
                        }
                        else if (
                            offerPages.TryGetValue(habboId, out var pageName) && HasPage(pageName)
                        )
                        {
                            type = CatalogFrontPageItemType.Page;
                            value = pageName;
                            note =
                                $"Habbo's offer {habboId} is not taken in, so it opens the page it is on";
                        }
                        else
                        {
                            skipped.Add(
                                new CatalogImportSkip(
                                    what,
                                    $"it opens Habbo's offer {habboId}, which is not taken in and is on no page here",
                                    0
                                )
                            );
                            continue;
                        }

                        break;
                    case CatalogFrontPageItemType.Product:
                        type = CatalogFrontPageItemType.Product;
                        value = item.ProductCode?.Trim() ?? string.Empty;
                        break;
                    default:
                        skipped.Add(
                            new CatalogImportSkip(
                                what,
                                $"it opens a kind of thing this hotel has none of ({item.Type})",
                                0
                            )
                        );
                        continue;
                }

                var draft = new CatalogFeaturedItemDraft(
                    title,
                    item.ItemPromoImage?.Trim() ?? string.Empty,
                    type,
                    value,
                    ends
                );

                if (editor.CheckFeaturedItems([draft]) is { } refused)
                {
                    skipped.Add(new CatalogImportSkip(what, refused, 0));
                    continue;
                }

                if (items.Count == CatalogPageLayouts.FEATURED_ITEMS_MAX)
                {
                    skipped.Add(
                        new CatalogImportSkip(
                            what,
                            $"the front page shows {CatalogPageLayouts.FEATURED_ITEMS_MAX} at most",
                            0
                        )
                    );
                    continue;
                }

                items.Add((draft, making, note));
            }

            if (counted && source.ReadAt is null)
                work.Warnings.Add(
                    "The capture does not say when it was made, so the featured items' ends are counted from now."
                );

            if (items.Count == 0)
            {
                work.Featured = new CatalogImportFeatured([], [.. skipped], false);
                work.Warnings.Add(
                    "None of Habbo's featured items can be taken in, so this hotel's stay as they are."
                );

                return;
            }

            var current = await db
                .CatalogFeaturedItems.AsNoTracking()
                .OrderBy(x => x.Position)
                .ThenBy(x => x.Id)
                .Select(x => new CatalogFeaturedItemDraft(
                    x.Title,
                    x.Image,
                    x.Type,
                    x.Value,
                    x.ExpiresAt
                ))
                .ToListAsync(ct)
                .ConfigureAwait(false);
            var drafts = items.Select(x => x.Draft).ToList();
            var changes = items.Any(x => x.Making) || !current.SequenceEqual(drafts);

            if (changes && !items.Any(x => x.Making))
                work.Edits.Add((who, token) => editor.SaveFeaturedItemsAsync(who, drafts, token));

            work.Featured = new CatalogImportFeatured(
                [
                    .. items.Select(
                        (x, i) =>
                            new CatalogImportFeaturedItem(
                                i + 1,
                                x.Draft.Title,
                                x.Draft.Image,
                                AdminCatalogQueries.FeaturedTypeName(x.Draft.Type),
                                x.Draft.Value,
                                x.Draft.ExpiresAtUtc,
                                x.Note
                            )
                    ),
                ],
                [.. skipped],
                changes
            );
        }

        // A page a featured item can open: one here, or one this import brings in.
        bool HasPage(string name) =>
            work.Names.Contains(name)
            || pages.Any(x =>
                !work.RemovedPages.Contains(x.Id)
                && string.Equals(x.Name?.Trim(), name, StringComparison.Ordinal)
            );
    }

    /// <summary>
    /// The page that brought Habbo's featured items: its front page, the first in the index that
    /// has any, as the client keeps the items of the last page that sent them.
    /// </summary>
    private static CatalogCapturePage? FrontPageOf(Source source)
    {
        return Find(source.Root)
            ?? source
                .Pages.Values.OrderBy(x => x.PageId)
                .FirstOrDefault(x => x.FrontPageItems is { Length: > 0 });

        CatalogCapturePage? Find(CatalogCaptureNode node)
        {
            if (
                source.Pages.TryGetValue(node.PageId, out var page)
                && page.FrontPageItems is { Length: > 0 }
            )
                return page;

            foreach (var child in node.Children ?? [])
                if (Find(child) is { } found)
                    return found;

            return null;
        }
    }

    /// <summary>The name of the page each of Habbo's offers is on, by its id: the first in the index that lists it.</summary>
    private static Dictionary<int, string> OfferPages(Source source)
    {
        var pages = new Dictionary<int, string>();

        Add(source.Root);

        return pages;

        void Add(CatalogCaptureNode node)
        {
            if (
                node.PageName?.Trim() is { Length: > 0 } name
                && source.Pages.TryGetValue(node.PageId, out var page)
            )
                foreach (var offer in page.Offers ?? [])
                    pages.TryAdd(offer.Id, name);

            foreach (var child in node.Children ?? [])
                Add(child);
        }
    }

    /// <summary>A time read from a capture, as UTC.</summary>
    private static DateTime Utc(DateTime time) =>
        time.Kind == DateTimeKind.Local
            ? time.ToUniversalTime()
            : DateTime.SpecifyKind(time, DateTimeKind.Utc);

    private static string? TrailingDigits(string? text)
    {
        if (text is null)
            return null;

        var start = text.Length;

        while (start > 0 && char.IsAsciiDigit(text[start - 1]))
            start--;

        return start < text.Length ? text[start..] : null;
    }

    /// <summary>
    /// A page's offers once each: a capture can list a page's offers twice over (two replies to
    /// the client's one open read as one), and an offer is on its page once.
    /// </summary>
    private static List<CatalogCaptureOffer> Distinct(CatalogCaptureOffer[] offers)
    {
        var seen = new HashSet<int>();

        return [.. offers.Where(x => seen.Add(x.Id))];
    }

    private static IReadOnlyList<CatalogProductDraft> Gives(CatalogOfferDraft draft) =>
        draft.Products ?? [draft.Product!];

    private static bool SameItems(SavedOffer offer, CatalogOfferDraft draft)
    {
        var gives = Gives(draft);

        return offer.Products.Count == gives.Count
            && offer
                .Products.Zip(gives)
                .All(x =>
                    x.First.Type == x.Second.Type
                    && x.First.DefinitionId == x.Second.DefinitionId
                    && (x.First.ExtraParam ?? string.Empty) == (x.Second.ExtraParam ?? string.Empty)
                    && x.First.Subscription == x.Second.Subscription
                    && x.First.SubscriptionDays == x.Second.SubscriptionDays
                    && x.First.FurniLimitIncrease == x.Second.FurniLimitIncrease
                );
    }

    private static bool Differs(SavedOffer offer, CatalogOfferDraft draft) =>
        (draft.LocalizationId.Length > 0 && offer.LocalizationId != draft.LocalizationId)
        || offer.CostCredits != draft.CostCredits
        || offer.CostCurrency != draft.CostCurrency
        || (draft.CostCurrency > 0 && offer.CurrencyTypeId != draft.CurrencyTypeId)
        || offer.CanGift != draft.CanGift
        || offer.CanBundle != draft.CanBundle
        || offer.ClubLevel != draft.ClubLevel
        || offer.Visible != draft.Visible
        || !offer
            .Products.Select(x => x.Quantity)
            .SequenceEqual(Gives(draft).Select(x => x.Quantity));

    /// <summary>
    /// A catalogue's capture: its index's root and its pages by id. <see cref="ReadAt"/> is when
    /// it was made, if it says (a featured item's end is counted from it). <see cref="Shared"/> names
    /// the pages the other catalogue's capture, given with it, shows; null when it was not given.
    /// </summary>
    private sealed record Source(
        CatalogType Type,
        CatalogCaptureNode Root,
        IReadOnlyDictionary<int, CatalogCapturePage> Pages,
        DateTime? ReadAt = null,
        IReadOnlySet<string>? Shared = null
    );

    /// <summary>
    /// An offer of the capture with no offer like it on its page here: to go on
    /// <see cref="Target"/> (a page here, or one the plan makes), moved there or made.
    /// <see cref="HabboId"/> is its id at Habbo.
    /// </summary>
    private sealed record Homeless(
        PlanPage Page,
        CatalogPageRef Target,
        CatalogOfferDraft Draft,
        int HabboId
    );

    /// <summary>The names of the pages a capture's index shows, every page above them shown too.</summary>
    private static HashSet<string> ShownNames(CatalogCaptureNode root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        Add(root.Children ?? []);

        return names;

        void Add(IEnumerable<CatalogCaptureNode> nodes)
        {
            foreach (var node in nodes.Where(x => x.Visible))
            {
                if (node.PageName?.Trim() is { Length: > 0 } name)
                    names.Add(name);

                Add(node.Children ?? []);
            }
        }
    }

    private sealed record SavedPage(
        int Id,
        int? ParentId,
        string? Name,
        string Localization,
        int Icon,
        string Layout,
        List<string>? ImageData,
        List<string>? TextData,
        CatalogPageDisplay Display,
        int SortOrder,
        bool FolderOnly,
        bool Safe
    );

    private sealed record SavedOffer(
        int Id,
        int PageId,
        string LocalizationId,
        int CostCredits,
        int CostCurrency,
        int? CurrencyTypeId,
        bool CanGift,
        bool CanBundle,
        int ClubLevel,
        bool Visible,
        int SortOrder,
        List<SavedProduct> Products,
        bool Movable
    );

    private sealed record SavedProduct(
        ProductType Type,
        int? DefinitionId,
        string? ExtraParam,
        int Quantity,
        SubscriptionType? Subscription,
        int SubscriptionDays,
        int FurniLimitIncrease
    );

    private delegate Task<CatalogEditResult> Edit(PlayerId editor, CancellationToken ct);

    /// <summary>A page of the plan, with what happens to it and its offers.</summary>
    private sealed class PlanPage(
        string name,
        string title,
        string path,
        string action,
        int? pageId
    )
    {
        public CatalogPageRef Ref { get; init; } = CatalogPageRef.Saved(pageId ?? 0);

        public List<string> Fields { get; } = [];

        public int OffersAdded { get; set; }

        public int OffersChanged { get; set; }

        public int OffersMoved { get; set; }

        public int OffersRemoved { get; set; }

        public CatalogImportPageChange Describe() =>
            new(
                name,
                title,
                path,
                action == CatalogImportPageChange.UNCHANGED
                && (
                    Fields.Count > 0
                    || OffersAdded + OffersChanged + OffersMoved + OffersRemoved > 0
                )
                    ? CatalogImportPageChange.UPDATE
                    : action,
                pageId,
                [.. Fields],
                OffersAdded,
                OffersChanged,
                OffersMoved,
                OffersRemoved
            );
    }

    /// <summary>A tab the normal catalogue's plan makes, for the Builders Club's plan to go under.</summary>
    private sealed class MadeTab(string name, string localization)
    {
        public string Name => name;

        public string Localization => localization;

        /// <summary>Whether a page under it is made shown in both catalogues.</summary>
        public bool LeadsToBuildersClub { get; set; }
    }

    private sealed class Work(CatalogType catalog, string category, ICatalogEditService? editor)
    {
        private readonly List<CatalogNewPage> _newPages = [];
        private readonly List<CatalogNewOffer> _newOffers = [];
        private readonly List<CatalogPagePlacement> _pageMoves = [];
        private readonly List<CatalogOfferPlacement> _offerMoves = [];
        private readonly List<PlanPage> _pages = [];
        private readonly List<PlanPage> _out = [];
        private readonly List<int> _removedOffers = [];
        private int _offersChanged;
        private int _offersMoved;

        public string? Error { get; private init; }

        public List<Edit> Edits { get; } = [];

        public List<Edit> Order { get; } = [];

        public List<CatalogImportSkip> Skipped { get; } = [];

        public List<string> MissingClasses { get; } = [];

        /// <summary>The pictures the plan's pages show, by the names the pages give them.</summary>
        public HashSet<string> Pictures { get; } = [with(StringComparer.Ordinal)];

        public List<string> MissingPictures { get; } = [];

        /// <summary>The activity point numbers this hotel lacks that are to be added, with how many of the plan's offers each prices.</summary>
        public Dictionary<int, int> CurrenciesToAdd { get; } = [];

        /// <summary>The pages the plan makes, or leaves, shown in both catalogues, by name.</summary>
        public HashSet<string> BothNames { get; } = [with(StringComparer.Ordinal)];

        /// <summary>The shown tabs the plan makes, in the capture's order.</summary>
        public List<MadeTab> MadeTabs { get; } = [];

        public List<string> Warnings { get; } = [];

        public HashSet<string> Names { get; } = [with(StringComparer.Ordinal)];

        /// <summary>The pages here the capture has, each put where the capture has it.</summary>
        public HashSet<int> Placed { get; } = [];

        /// <summary>The pages here the plan deletes.</summary>
        public HashSet<int> RemovedPages { get; } = [];

        /// <summary>The pages here the plan takes out of this catalogue, as they are shown then.</summary>
        public Dictionary<int, CatalogPageDisplay> TakenOut { get; } = [];

        /// <summary>Whether the plan deletes anything.</summary>
        public bool Removes => RemovedPages.Count > 0 || _removedOffers.Count > 0;

        public int KeptOffers { get; set; }

        public int UnchangedOffers { get; set; }

        /// <summary>The front page's featured items as Habbo's replace them; null when the capture has none.</summary>
        public CatalogImportFeatured? Featured { get; set; }

        public bool HasNew =>
            _newPages.Count > 0
            || _newOffers.Count > 0
            || _pageMoves.Count > 0
            || _offerMoves.Count > 0;

        public bool Changes =>
            HasNew || Edits.Count > 0 || Order.Count > 0 || Featured?.Changes == true;

        public static Work Refused(string error) =>
            new(CatalogType.Normal, string.Empty, null) { Error = error };

        public CatalogTreeDraft Draft() => new(_newPages, _newOffers, _offerMoves, _pageMoves);

        public PlanPage AddPage(CatalogPageRef parent, CatalogPageDraft draft, string path)
        {
            var page = new PlanPage(
                draft.Name ?? string.Empty,
                draft.Localization,
                path,
                CatalogImportPageChange.ADD,
                null
            )
            {
                Ref = CatalogPageRef.Made(_newPages.Count),
            };

            _newPages.Add(new CatalogNewPage(parent, draft));
            _pages.Add(page);

            return page;
        }

        public PlanPage Keep(
            SavedPage saved,
            CatalogPageDraft draft,
            string path,
            CatalogPageRef parent
        )
        {
            var page = new PlanPage(
                draft.Name ?? string.Empty,
                draft.Localization,
                path,
                CatalogImportPageChange.UNCHANGED,
                saved.Id
            );

            if (saved.Localization != draft.Localization)
                page.Fields.Add("title");

            if (saved.Icon != draft.Icon)
                page.Fields.Add("icon");

            if (saved.Layout != draft.Layout)
                page.Fields.Add("layout");

            if (!(saved.ImageData ?? []).SequenceEqual(draft.ImageData))
                page.Fields.Add("images");

            if (!(saved.TextData ?? []).SequenceEqual(draft.TextData))
                page.Fields.Add("texts");

            if (saved.Display != draft.Display)
                page.Fields.Add(draft.Display.ToName());

            if (draft.FolderOnly is { } folderOnly && saved.FolderOnly != folderOnly)
                page.Fields.Add(folderOnly ? "folder only" : "page");

            if (page.Fields.Count > 0)
            {
                var id = saved.Id;
                Edits.Add((who, ct) => editor!.UpdatePageAsync(who, id, draft, ct));
            }

            // Somewhere else in the tree, the page is moved, with what is under it, to the end of
            // the page it is under in the capture: one saved already, or one the plan makes.
            if (parent.Id is { } wantedParent)
            {
                if (saved.ParentId != wantedParent)
                {
                    page.Fields.Add("place");
                    var id = saved.Id;
                    Edits.Add(
                        (who, ct) => editor!.MovePageAsync(who, id, wantedParent, int.MaxValue, ct)
                    );
                }
            }
            else
            {
                page.Fields.Add("place");
                _pageMoves.Add(new CatalogPagePlacement(saved.Id, parent));
            }

            _pages.Add(page);
            Placed.Add(saved.Id);

            return page;
        }

        /// <summary>
        /// A page both catalogues show, which the Builders Club's import leaves as it is; with
        /// <paramref name="makeBoth"/>, one only the normal catalogue showed, shown in both now
        /// and otherwise left as it is.
        /// </summary>
        public void Share(SavedPage saved, string path, bool makeBoth)
        {
            var page = new PlanPage(
                saved.Name ?? string.Empty,
                saved.Localization,
                path,
                CatalogImportPageChange.UNCHANGED,
                saved.Id
            );

            if (makeBoth)
            {
                var draft = new CatalogPageDraft(
                    saved.Localization,
                    saved.Name,
                    saved.Icon,
                    saved.Layout,
                    [.. saved.ImageData ?? []],
                    [.. saved.TextData ?? []],
                    CatalogPageDisplay.Both
                );
                var id = saved.Id;

                page.Fields.Add(CatalogPageDisplay.Both.ToName());
                Edits.Add((who, ct) => editor!.UpdatePageAsync(who, id, draft, ct));
            }

            _pages.Add(page);
        }

        /// <summary>A page set safe from imports, listed and left as it is.</summary>
        public void LeaveSafe(SavedPage saved, string path) =>
            _pages.Add(
                new PlanPage(
                    saved.Name ?? string.Empty,
                    saved.Localization,
                    path,
                    CatalogImportPageChange.SAFE,
                    saved.Id
                )
            );

        /// <summary>
        /// A page the normal catalogue's plan makes shown in both, as the Builders Club's plan
        /// lists it: left as that one makes it.
        /// </summary>
        public void ShareMade(string name, string title, string path) =>
            _pages.Add(new PlanPage(name, title, path, CatalogImportPageChange.UNCHANGED, null));

        public void AddOffer(PlanPage page, CatalogPageRef target, CatalogOfferDraft draft)
        {
            _newOffers.Add(new CatalogNewOffer(target, draft));
            page.OffersAdded++;
        }

        public void ChangeOffer(PlanPage page, int offerId, CatalogOfferDraft draft)
        {
            Edits.Add((who, ct) => editor!.UpdateOfferAsync(who, offerId, draft, ct));
            page.OffersChanged++;
            _offersChanged++;
        }

        /// <summary>
        /// A saved offer moved onto <paramref name="target"/>, last there: onto a page saved
        /// already, brought in line with <paramref name="draft"/> as it goes; onto one the plan
        /// makes, as it is, and brought in line once the page is there.
        /// </summary>
        public void MoveOffer(
            PlanPage page,
            int offerId,
            CatalogPageRef target,
            CatalogOfferDraft draft
        )
        {
            if (target.Id is { } pageId)
                Edits.Add(
                    (who, ct) =>
                        editor!.UpdateOfferAsync(who, offerId, draft with { PageId = pageId }, ct)
                );
            else
                _offerMoves.Add(new CatalogOfferPlacement(offerId, target));

            page.OffersMoved++;
            _offersMoved++;
        }

        /// <summary>A page the capture does not have, deleted with what is left on it.</summary>
        public PlanPage RemovePage(SavedPage saved)
        {
            var page = new PlanPage(
                saved.Name ?? string.Empty,
                saved.Localization,
                string.Empty,
                CatalogImportPageChange.REMOVE,
                saved.Id
            );

            RemovedPages.Add(saved.Id);
            _out.Add(page);

            return page;
        }

        /// <summary>An offer of <paramref name="page"/> that the capture does not have, deleted.</summary>
        public void RemoveOffer(PlanPage page, int offerId)
        {
            _removedOffers.Add(offerId);
            page.OffersRemoved++;
        }

        /// <summary>Deletes the pages and offers the plan removes, as its last edit.</summary>
        public void DeleteRemoved()
        {
            if (Removes)
                Edits.Add(
                    (who, ct) =>
                        editor!.DeleteManyAsync(who, REMOVE_LABEL, _removedOffers, RemovedPages, ct)
                );
        }

        /// <summary>
        /// Out of this catalogue and not deleted: a page both show stays in the other one, and one
        /// only this one shows is hidden.
        /// </summary>
        public void TakeOut(SavedPage page)
        {
            var display =
                page.Display != CatalogPageDisplay.Both ? CatalogPageDisplay.Invisible
                : catalog == CatalogType.BuildersClub ? CatalogPageDisplay.Regular
                : CatalogPageDisplay.BuildersClubOnly;
            var draft = new CatalogPageDraft(
                page.Localization,
                page.Name,
                page.Icon,
                page.Layout,
                [.. page.ImageData ?? []],
                [.. page.TextData ?? []],
                display
            );
            var id = page.Id;

            Edits.Add((who, ct) => editor!.UpdatePageAsync(who, id, draft, ct));
            _out.Add(
                new PlanPage(
                    page.Name ?? string.Empty,
                    page.Localization,
                    string.Empty,
                    CatalogImportPageChange.OUT,
                    page.Id
                )
                {
                    Fields = { display.ToName() },
                }
            );
            TakenOut[id] = display;
        }

        public CatalogImportPlan Describe(bool saved, bool published, int unpublished) =>
            new(
                catalog.ToLegacyString(),
                category,
                [.. _pages.Select(x => x.Describe())],
                [.. _out.Select(x => x.Describe())],
                _newOffers.Count,
                _offersChanged,
                KeptOffers,
                UnchangedOffers,
                [.. Skipped],
                [.. MissingClasses],
                [.. Warnings],
                saved,
                published,
                unpublished,
                [.. MissingPictures],
                _offersMoved,
                _removedOffers.Count
            );
    }
}
