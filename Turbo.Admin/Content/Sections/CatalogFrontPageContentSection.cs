using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The catalog's front page as plugin content (<c>content/catalog-front-page.json</c>, one
/// item): its featured items, which the front page shows whole or not at all, so they are one
/// thing a hotel takes from a pack or keeps as its own. An item opens a page or an offer by
/// name, since a pack knows no id of the hotel's, and waits for a page the hotel lacks. Saved
/// through <see cref="ICatalogEditService"/>, so it is an unpublished change like any other
/// unless the install publishes; taken back, the front page features nothing.
/// </summary>
internal sealed class CatalogFrontPageContentSection(
    ICatalogEditService catalog,
    IDbContextFactory<TurboDbContext> database
) : JsonContentSection<CatalogFrontPageContentItem>
{
    public const string NAME = "catalog-front-page";

    /// <summary>The key of the section's one item.</summary>
    public const string KEY = "front-page";

    /// <summary>What the ledger knows the front page by: it is one thing, with no row of its own.</summary>
    private const int FRONT_PAGE = 1;

    public override string Name => NAME;

    public override string Title => "Catalog front page";

    /// <summary>After the pages and offers its items open.</summary>
    public override int Order => 115;

    public override string InstallNode => PermissionNodes.Catalog.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CATALOG_VIEW;

    protected override string KeyOf(CatalogFrontPageContentItem item) => KEY;

    protected override CatalogFrontPageContentItem Normalize(CatalogFrontPageContentItem item) =>
        item.Featured is { Length: > 0 } featured
            ? new([.. featured.Select(Whole)])
            : throw new ArgumentException("It has no featured items.");

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        if (
            lookup is not null
            && !lookup.Keys.Contains(KEY, StringComparer.Ordinal)
            && !lookup.TargetIds.Contains(TargetOf(FRONT_PAGE), StringComparer.Ordinal)
        )
            return [];

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var featured = await db
            .CatalogFeaturedItems.AsNoTracking()
            .OrderBy(x => x.Position)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (featured.Count == 0)
            return [];

        var offerIds = featured
            .Where(x => x.Type == CatalogFrontPageItemType.Offer)
            .Select(x => OfferIdOf(x.Value))
            .OfType<int>()
            .ToList();
        var offers = await db
            .CatalogOffers.AsNoTracking()
            .Where(x => offerIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.LocalizationId,
                Page = x.Page.Name,
            })
            .ToDictionaryAsync(x => x.Id, ct)
            .ConfigureAwait(false);

        return
        [
            RowOf(
                new([
                    .. featured.Select(x =>
                        Whole(
                            x.Type switch
                            {
                                CatalogFrontPageItemType.Page => new(
                                    x.Title,
                                    x.Image,
                                    x.Value,
                                    null,
                                    null,
                                    x.ExpiresAt
                                ),
                                // An offer that is gone, or on a page with no name, is one no pack can name.
                                CatalogFrontPageItemType.Offer => OfferIdOf(x.Value) is { } id
                                && offers.TryGetValue(id, out var offer)
                                    ? new(
                                        x.Title,
                                        x.Image,
                                        offer.Page,
                                        offer.LocalizationId,
                                        null,
                                        x.ExpiresAt
                                    )
                                    : new(x.Title, x.Image, null, x.Value, null, x.ExpiresAt),
                                _ => new(x.Title, x.Image, null, null, x.Value, x.ExpiresAt),
                            }
                        )
                    ),
                ]),
                FRONT_PAGE
            ),
        ];
    }

    /// <summary>An item waits for the pages its featured items open.</summary>
    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    )
    {
        var named = items.ToDictionary(
            x => x.Key,
            x =>
                ItemOf(x.Value)
                    .Featured!.Select(f => f.Page)
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal)
                    .ToList(),
            StringComparer.Ordinal
        );
        var names = named.Values.SelectMany(x => x).Distinct(StringComparer.Ordinal).ToList();

        if (names.Count == 0)
            return ImmutableDictionary<string, ImmutableArray<string>>.Empty;

        var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var known = (
            await db
                .CatalogPages.AsNoTracking()
                .Where(x => x.Name != null && names.Contains(x.Name))
                .Select(x => x.Name!)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToHashSet(StringComparer.Ordinal);

        return named
            .Select(x =>
                (
                    x.Key,
                    Missing: x.Value.Where(page => !known.Contains(page))
                        .Select(ContentNames.CatalogPage)
                        .ToImmutableArray()
                )
            )
            .Where(x => !x.Missing.IsEmpty)
            .ToImmutableDictionary(x => x.Key, x => x.Missing, StringComparer.Ordinal);
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var written = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);

        foreach (var write in batch.Items)
        {
            var (drafts, refusal) = await DraftsAsync(ItemOf(write.Value), ct)
                .ConfigureAwait(false);

            refusal ??= catalog.CheckFeaturedItems(drafts);

            if (refusal is null && !batch.DryRun)
            {
                var result = await catalog
                    .SaveFeaturedItemsAsync(batch.Actor.Player, drafts, ct)
                    .ConfigureAwait(false);

                refusal = result.Saved ? null : result.Error ?? "It was refused.";
            }

            written.Add(
                refusal is null
                    ? ContentWritten.Done(
                        write.Key,
                        batch.DryRun ? write.TargetId ?? string.Empty : TargetOf(FRONT_PAGE)
                    )
                    : ContentWritten.Refused(write.Key, refusal)
            );
        }

        return written.MoveToImmutable();
    }

    public override Task InstalledAsync(
        ContentActor actor,
        PluginContentOptions options,
        CancellationToken ct
    ) => catalog.PublishInstalledAsync(actor, options, ct);

    /// <summary>Taken back, the front page features nothing: there is no front page from before to return to.</summary>
    public override async Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        if (rows.IsEmpty)
            return [];

        var refusal =
            dryRun ? null
            : await catalog.SaveFeaturedItemsAsync(actor.Player, [], ct).ConfigureAwait(false)
                is { Saved: false } refused
                ? refused.Error ?? "It was refused."
            : null;

        return
        [
            .. rows.Select(x =>
                refusal is null
                    ? ContentWritten.Done(x.Key, x.TargetId)
                    : ContentWritten.Refused(x.Key, refusal)
            ),
        ];
    }

    /// <summary>
    /// The featured items as the editor saves them, an offer by the id it has here: the first
    /// offer of its name on its page. Why not, when a page sells no such offer.
    /// </summary>
    private async Task<(List<CatalogFeaturedItemDraft> Drafts, string? Refusal)> DraftsAsync(
        CatalogFrontPageContentItem item,
        CancellationToken ct
    )
    {
        var pages = item.Featured!.Where(x => x.Offer is not null)
            .Select(x => x.Page)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var offers = new List<(int Id, string Name, string? Page)>();

        if (pages.Count > 0)
        {
            var db = await database.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            offers =
            [
                .. (
                    await db
                        .CatalogOffers.AsNoTracking()
                        .Where(x => x.Page.Name != null && pages.Contains(x.Page.Name))
                        .OrderBy(x => x.SortOrder)
                        .ThenBy(x => x.Id)
                        .Select(x => new
                        {
                            x.Id,
                            x.LocalizationId,
                            Page = x.Page.Name,
                        })
                        .ToListAsync(ct)
                        .ConfigureAwait(false)
                ).Select(x => (x.Id, x.LocalizationId, x.Page)),
            ];
        }

        var drafts = new List<CatalogFeaturedItemDraft>(item.Featured!.Length);

        foreach (var featured in item.Featured)
        {
            var (type, value) = featured switch
            {
                { Product: { } code } => (CatalogFrontPageItemType.Product, code),
                { Offer: null } => (CatalogFrontPageItemType.Page, featured.Page ?? string.Empty),
                _ => (
                    CatalogFrontPageItemType.Offer,
                    offers.FirstOrDefault(x => x.Page == featured.Page && x.Name == featured.Offer)
                        is { Id: > 0 } found
                        ? found.Id.ToString(CultureInfo.InvariantCulture)
                        : null
                ),
            };

            if (value is null)
                return (
                    drafts,
                    featured.Page is null
                        ? $"The offer {featured.Offer} names no page it is on."
                        : $"The page {featured.Page} sells no offer {featured.Offer}."
                );

            drafts.Add(
                new(
                    featured.Title ?? string.Empty,
                    featured.Image ?? string.Empty,
                    type,
                    value,
                    featured.Expires
                )
            );
        }

        return (drafts, null);
    }

    /// <summary>
    /// A featured item made whole: trimmed, opening one thing (a product code leaves out the
    /// page), and its end in UTC to the second, as every database keeps it.
    /// </summary>
    private static CatalogFeaturedContentItem Whole(CatalogFeaturedContentItem item)
    {
        var product = Said(item.Product);

        return new(
            (item.Title ?? string.Empty).Trim(),
            (item.Image ?? string.Empty).Trim(),
            product is null ? Said(item.Page) : null,
            product is null ? Said(item.Offer) : null,
            product,
            item.Expires is { } ends
                ? new DateTime(
                    (ends.Kind == DateTimeKind.Local ? ends.ToUniversalTime() : ends).Ticks
                        / TimeSpan.TicksPerSecond
                        * TimeSpan.TicksPerSecond,
                    DateTimeKind.Utc
                )
                : null
        );
    }

    private static string? Said(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int? OfferIdOf(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
}
