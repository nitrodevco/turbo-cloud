using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Context;

namespace Turbo.Admin.Content;

/// <summary>
/// How an editor saves or removes several rows at once, one of them or a plugin's whole section
/// (<c>docs/packs.md</c>): every item is checked as one row is, an item that is refused is left
/// out with why, and the rest are saved together. The editor's own save of one row is a batch of
/// one, so both paths check the same things.
/// </summary>
internal static class BatchSaves
{
    /// <summary>
    /// Stages each item on <paramref name="db"/> and saves them together; on a dry run nothing
    /// is saved. <paramref name="stage"/> answers the row it added or changed, null when the row
    /// to change is gone, and throws <see cref="ArgumentException"/> to refuse the item. It
    /// checks everything before it touches a row: a refused item must leave nothing behind for
    /// the others' save to carry.
    /// </summary>
    public static async Task<ImmutableArray<BatchSaved>> SaveAsync<TRequest, TRow>(
        TurboDbContext db,
        IReadOnlyList<BatchSave<TRequest>> items,
        Func<BatchSave<TRequest>, TRow?> stage,
        Func<TRow, int> idOf,
        bool dryRun,
        CancellationToken ct
    )
        where TRow : class
    {
        var staged = new (TRow? Row, string? Refusal)[items.Count];

        for (var i = 0; i < items.Count; i++)
        {
            try
            {
                staged[i] = (stage(items[i]), null);
            }
            catch (ArgumentException ex)
            {
                staged[i] = (null, ex.Message);
            }
        }

        if (!dryRun && staged.Any(x => x.Row is not null))
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return
        [
            .. staged.Select(x =>
                x.Refusal is { } why ? new BatchSaved(0, why)
                : x.Row is null ? new BatchSaved(0, null, Gone: true)
                : new BatchSaved(idOf(x.Row), null)
            ),
        ];
    }

    /// <summary>
    /// Removes the rows with these ids together; on a dry run nothing is removed, and each
    /// answers as it would. One that is not among <paramref name="rows"/> is gone already; one
    /// <paramref name="refuse"/> gives a reason for stays.
    /// </summary>
    public static async Task<ImmutableArray<BatchSaved>> RemoveAsync<TRow>(
        TurboDbContext db,
        IReadOnlyList<int> ids,
        IReadOnlyDictionary<int, TRow> rows,
        Func<TRow, string?> refuse,
        bool dryRun,
        CancellationToken ct
    )
        where TRow : class
    {
        var removed = ImmutableArray.CreateBuilder<BatchSaved>(ids.Count);
        var seen = new HashSet<int>();

        foreach (var id in ids)
        {
            if (!seen.Add(id) || !rows.TryGetValue(id, out var row))
                removed.Add(new BatchSaved(id, null, Gone: true));
            else if (refuse(row) is { } why)
                removed.Add(new BatchSaved(id, why));
            else
            {
                db.Remove(row);
                removed.Add(new BatchSaved(id, null));
            }
        }

        if (!dryRun && removed.Any(x => x.Done))
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return removed.MoveToImmutable();
    }
}
