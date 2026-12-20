using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A content section over one of the panel's editors (<c>docs/packs.md</c>): what a plugin brings
/// is saved and removed through the editor's own batch methods, so it is checked, reloaded and
/// logged as a row staff typed is. The section says what an item is, what the editor is asked to
/// save for it, and how the hotel's rows read as items.
/// </summary>
internal abstract class EditorContentSection<TItem, TRequest> : JsonContentSection<TItem>
    where TItem : class
{
    private const string GONE = "The row it was is gone.";

    /// <summary>The id an editor is asked for when the ledger's row is none of the section's: it has no such row.</summary>
    private const int NO_ROW = -1;

    public override string InstallNode => PermissionNodes.Content.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CONTENT_VIEW;

    /// <summary>What the editor is asked to save for a whole item.</summary>
    protected abstract TRequest RequestOf(TItem item);

    /// <summary>
    /// The hotel's rows a pack may hold as whole items, each with its id: at least those under
    /// <paramref name="keys"/> or with <paramref name="ids"/>, and every one when both are null.
    /// </summary>
    protected abstract Task<IReadOnlyList<(int Id, TItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    );

    protected abstract Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<TRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    );

    protected abstract Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    );

    public sealed override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var keys = lookup?.Keys.ToHashSet(StringComparer.Ordinal);
        var ids = lookup?.TargetIds.Select(IdOf).OfType<int>().ToHashSet();
        var rows = await RowsAsync(keys, ids, ct).ConfigureAwait(false);

        // A key is matched exactly, whatever the editor's own query took a name to be.
        return
        [
            .. rows.Where(x => keys is null || keys.Contains(KeyOf(x.Item)) || ids!.Contains(x.Id))
                .Select(x => RowOf(x.Item, x.Id)),
        ];
    }

    public sealed override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var saved = await SaveAsync(
                [
                    .. batch.Items.Select(x => new BatchSave<TRequest>(
                        x.TargetId is null ? 0 : IdOf(x.TargetId) ?? NO_ROW,
                        RequestOf(ItemOf(x.Value))
                    )),
                ],
                batch.Actor,
                batch.DryRun,
                ct
            )
            .ConfigureAwait(false);

        return
        [
            .. batch.Items.Zip(saved, (item, x) =>
                x.Refusal is { } why ? ContentWritten.Refused(item.Key, why)
                : x.Gone ? ContentWritten.Refused(item.Key, GONE)
                // A dry run has no id for a row it would add.
                : ContentWritten.Done(item.Key, x.Id == 0 ? string.Empty : TargetOf(x.Id))
            ),
        ];
    }

    public sealed override async Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var removed = await DeleteAsync(
                [.. rows.Select(x => IdOf(x.TargetId) ?? NO_ROW)],
                actor,
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        // A row that is gone already is as removed as one this removed.
        return
        [
            .. rows.Zip(removed, (row, x) =>
                x.Refusal is { } why
                    ? ContentWritten.Refused(row.Key, why)
                    : ContentWritten.Done(row.Key, row.TargetId)
            ),
        ];
    }
}
