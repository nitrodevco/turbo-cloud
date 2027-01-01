using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;

namespace Turbo.Database.Backups;

/// <summary>
/// Puts a whole database back as a backup of it has it (<see cref="DatabaseDump"/> wrote the file). The tables
/// that came after the backup go: a migration would otherwise find one it is about to make. Nothing else may use
/// the database meanwhile, so the hotel is stopped first.
/// </summary>
public static class DatabaseRestore
{
    /// <summary>
    /// Restores <paramref name="path"/> and answers how many tables were dropped and how many statements ran. The
    /// file is read to its end first, so a damaged one throws <see cref="InvalidDataException"/> before anything
    /// is touched.
    /// </summary>
    public static async Task<(int Dropped, long Statements)> RunAsync(
        TurboDbContext db,
        string path,
        CancellationToken ct
    )
    {
        var sqlite = DatabaseDump.IsSqlite(db);

        await CheckAsync(path, sqlite, ct).ConfigureAwait(false);

        var tables = await DatabaseDump.TableNamesAsync(db, ct).ConfigureAwait(false);
        var statements = 0L;

        // One session for all of it: what the file sets at its start holds for the rest.
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);

        try
        {
            await ExecuteAsync(db, DatabaseDump.ForeignKeys(sqlite, on: false), ct)
                .ConfigureAwait(false);

            foreach (var table in tables)
                await ExecuteAsync(db, $"DROP TABLE {DatabaseDump.Quote(table, sqlite)}", ct)
                    .ConfigureAwait(false);

            using var file = BackupFile.Open(path);
            var reader = new SqlStatementReader(file, backslashEscapes: !sqlite);

            while (await reader.ReadAsync(ct).ConfigureAwait(false) is { } statement)
            {
                await ExecuteAsync(db, statement, ct).ConfigureAwait(false);
                statements++;
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }

        return (tables.Count, statements);
    }

    /// <summary>Throws for a file that isn't a whole backup: every one ends by turning foreign keys on again.</summary>
    private static async Task CheckAsync(string path, bool sqlite, CancellationToken ct)
    {
        using var file = BackupFile.Open(path);
        var reader = new SqlStatementReader(file, backslashEscapes: !sqlite);
        string? last = null;

        while (await reader.ReadAsync(ct).ConfigureAwait(false) is { } statement)
            last = statement;

        if (last != DatabaseDump.ForeignKeys(sqlite, on: true))
            throw new InvalidDataException(
                "The file is not a whole backup: it doesn't end as the server ends one."
            );
    }

    private static async Task ExecuteAsync(TurboDbContext db, string sql, CancellationToken ct)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        await using var commandScope = command.ConfigureAwait(false);

        command.CommandText = sql;
        // A large table's indexes take as long as they take; the token stops it.
        command.CommandTimeout = 0;
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
