using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Database.Backups;
using Turbo.Database.Configuration;
using Turbo.Database.Context;

namespace Turbo.Database.Tables;

/// <summary>
/// Rebuilds a table so its file gives the room of its deleted rows back to the disk (MySQL's
/// <c>OPTIMIZE TABLE</c>): the database only ever keeps that room for the table's own new rows.
/// The hotel reads and writes the table while it is rebuilt, except for a moment at the start and
/// at the end. The disk needs room for a second copy of the table meanwhile.
/// </summary>
public sealed class TableOptimizer(IOptions<DatabaseConfig> config)
{
    /// <summary>
    /// Rebuilds <paramref name="table"/>, a table the database has. Answers why it could not, in
    /// the database's words, or null when it did: a table that failed is as it was.
    /// </summary>
    public async Task<string?> OptimizeAsync(TurboDbContext db, string table, CancellationToken ct)
    {
        var usualTimeout = db.Database.GetCommandTimeout();

        // One connection for both statements: the wait is set for the session.
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);

        try
        {
            // While it waits for the table, whoever asks for the table next waits behind it, and
            // the database would let it wait for a day (MariaDB) or a year (MySQL).
            var wait = Math.Max(1, config.Value.OptimizeLockWaitSeconds);

            await db
                .Database.ExecuteSqlAsync($"SET SESSION lock_wait_timeout = {wait}", ct)
                .ConfigureAwait(false);

            // A large table takes as long as it takes to copy; the token stops it.
            db.Database.SetCommandTimeout(0);

            var said = await db
#pragma warning disable EF1002 // A table name cannot be a parameter; it is one the database listed, quoted.
                .Database.SqlQueryRaw<Said>($"OPTIMIZE TABLE {DatabaseDump.Quote(db, table)}")
#pragma warning restore EF1002
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Failure(said);
        }
        catch (DbException ex) when (!ct.IsCancellationRequested)
        {
            return ex.Message;
        }
        finally
        {
            db.Database.SetCommandTimeout(usualTimeout);
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>It answers with rows, and a failure is one of them, not an error of the statement.</summary>
    private static string? Failure(List<Said> said) =>
        said.FirstOrDefault(x =>
            string.Equals(x.Type, "error", StringComparison.OrdinalIgnoreCase)
        )?.Text;

    /// <summary>A row of <c>OPTIMIZE TABLE</c>'s answer, by its column names.</summary>
    private sealed record Said(
        [property: Column("Msg_type")] string Type,
        [property: Column("Msg_text")] string Text
    );
}
