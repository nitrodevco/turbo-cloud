using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Catalog.Content;

/// <summary>
/// The catalog's root as plugin content (<c>content/catalog-root.json</c>, one item): the page
/// every tab is under, which a hotel with an empty catalog has none of, so nothing can be added
/// to its catalog until it has. It is saved through <see cref="ICatalogEditService"/>, so it is
/// an unpublished change like any other, and it is never taken back with its plugin: the hotel's
/// pages stand on it.
/// </summary>
internal sealed class CatalogRootContentSection(
    ICatalogEditService editor,
    IDbContextFactory<TurboDbContext> dbCtxFactory
) : JsonContentSection<CatalogRootContentItem>
{
    /// <summary>The key of the section's one item.</summary>
    public const string KEY = "root";

    private const string STAYS = "The catalog's root stays: the hotel's pages are under it.";

    public override string Name => "catalog-root";

    public override string Title => "Catalog root";

    public override int Order => 100;

    public override string InstallNode => PermissionNodes.Catalog.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CATALOG_VIEW;

    protected override string KeyOf(CatalogRootContentItem item) => KEY;

    protected override CatalogRootContentItem Normalize(CatalogRootContentItem item) =>
        new(
            (item.Title ?? string.Empty).Trim(),
            string.IsNullOrWhiteSpace(item.Name) ? null : item.Name.Trim(),
            item.Icon ?? 0,
            (item.Layout ?? string.Empty).Trim()
        );

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        await RootAsync(ct).ConfigureAwait(false) is { } root
        && (
            lookup is null
            || lookup.Keys.Contains(KEY, StringComparer.Ordinal)
            || lookup.TargetIds.Contains(TargetOf(root.Id), StringComparer.Ordinal)
        )
            ?
            [
                // Made whole as a pack's item is: a root named "" reads as one with no name.
                RowOf(
                    Normalize(
                        new CatalogRootContentItem(
                            root.Localization,
                            root.Name,
                            root.Icon,
                            root.Layout
                        )
                    ),
                    root.Id
                ),
            ]
            : [];

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var written = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);
        var root = await RootAsync(ct).ConfigureAwait(false);

        foreach (var write in batch.Items)
        {
            var item = ItemOf(write.Value);

            // Only the root itself is written over: a ledger that names another page is of a
            // catalog that was reset since.
            if (write.TargetId is not null && (root is null || IdOf(write.TargetId) != root.Id))
            {
                written.Add(ContentWritten.Refused(write.Key, "The page it was is gone."));
                continue;
            }

            // What the item does not say stays as the root has it.
            var draft = new CatalogPageDraft(
                item.Title ?? string.Empty,
                item.Name,
                item.Icon ?? 0,
                item.Layout ?? string.Empty,
                root?.ImageData ?? [],
                root?.TextData ?? [],
                root?.Display ?? CatalogPageDisplay.Regular
            );

            if (write.TargetId is null && root is not null)
                written.Add(ContentWritten.Refused(write.Key, "The catalog has a root already."));
            else if (batch.DryRun)
                written.Add(
                    editor.CheckNewPage(draft) is { } why
                        ? ContentWritten.Refused(write.Key, why)
                        : ContentWritten.Done(write.Key, write.TargetId ?? string.Empty)
                );
            else
            {
                var saved = root is null
                    ? await editor
                        .CreateRootAsync(batch.Actor.Player, draft, ct)
                        .ConfigureAwait(false)
                    : await editor
                        .UpdatePageAsync(batch.Actor.Player, root.Id, draft, ct)
                        .ConfigureAwait(false);

                written.Add(
                    saved.Saved
                        ? ContentWritten.Done(write.Key, TargetOf(saved.Id))
                        : ContentWritten.Refused(write.Key, saved.Error ?? "It was refused.")
                );

                // One root: a second item of a batch finds the first.
                root ??= await RootAsync(ct).ConfigureAwait(false);
            }
        }

        return written.MoveToImmutable();
    }

    public override Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) =>
        Task.FromResult<ImmutableArray<ContentWritten>>([
            .. rows.Select(x => ContentWritten.Refused(x.Key, STAYS)),
        ]);

    /// <summary>The catalog's root, as the catalog itself picks it: the oldest page under no other.</summary>
    private async Task<CatalogPageEntity?> RootAsync(CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .CatalogPages.AsNoTracking()
            .Where(x => x.ParentEntityId == null)
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }
}
