using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Backups;
using Turbo.Database.Context;
using Turbo.Database.Tables;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Tables;

/// <summary>
/// Frees up the room deleted rows still take in the tables staff choose
/// (<see cref="TableOptimizer"/>), one table after another, and says what each gave back. One that
/// fails is left as it was, and the rest still have their turn.
/// </summary>
internal sealed class AdminTableOptimizer(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    TableOptimizer optimizer,
    DatabaseWorkLock work,
    ILogger<AdminTableOptimizer> logger
)
{
    /// <summary>
    /// Rebuilds <paramref name="tables"/>, tables the database has, in that order. Null when
    /// other work on the database is running.
    /// </summary>
    public async Task<ImmutableArray<OptimizedTable>?> RunAsync(
        PlayerId by,
        IReadOnlyList<string> tables,
        CancellationToken ct
    )
    {
        if (!work.TryTake())
            return null;

        try
        {
            var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            var before = await SizesAsync(db, ct).ConfigureAwait(false);
            var errors = new Dictionary<string, string?>(StringComparer.Ordinal);

            foreach (var table in tables)
            {
                errors[table] = await optimizer.OptimizeAsync(db, table, ct).ConfigureAwait(false);

                if (errors[table] is { } error)
                    logger.LogWarning(
                        "The table {Table} could not be rebuilt for player {PlayerId}: {Error}",
                        table,
                        by.Value,
                        error
                    );
            }

            var after = await SizesAsync(db, ct).ConfigureAwait(false);
            ImmutableArray<OptimizedTable> optimized =
            [
                .. tables.Select(x => new OptimizedTable(
                    x,
                    // The hotel goes on writing: a table may have grown by more than it gave back.
                    Math.Max(0, before.GetValueOrDefault(x) - after.GetValueOrDefault(x)),
                    errors[x]
                )),
            ];

            logger.LogInformation(
                "Player {PlayerId} freed up {Bytes} bytes in {Tables} tables of the database",
                by.Value,
                optimized.Sum(x => x.FreedBytes),
                optimized.Count(x => x.Error is null)
            );

            return optimized;
        }
        finally
        {
            work.Release();
        }
    }

    /// <summary>The room each table takes on the disk, what it does not use included.</summary>
    private static async Task<Dictionary<string, long>> SizesAsync(
        TurboDbContext db,
        CancellationToken ct
    ) =>
        (await DatabaseDump.TablesAsync(db, ct).ConfigureAwait(false)).ToDictionary(
            x => x.Name,
            x => (x.Bytes ?? 0) + (x.FreeBytes ?? 0),
            StringComparer.Ordinal
        );
}
