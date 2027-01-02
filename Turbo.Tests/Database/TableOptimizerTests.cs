using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Database.Backups;
using Turbo.Database.Configuration;
using Turbo.Database.Tables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// Giving the room of deleted rows back to the disk (<see cref="TableOptimizer"/>) on a real
/// MySQL or MariaDB: what the panel lists, what a rebuild gives back, and a table somebody holds.
/// </summary>
public sealed class TableOptimizerTests
{
    private const string TABLE = "optimizer_rows";
    private const long MEGABYTE = 1024 * 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // MySQL 8 says what it found up to a day ago, so the room a cleanup left this morning would
    // not be listed before tomorrow: the table is looked up once before anything is deleted.
    [Fact]
    public async Task The_room_deleted_rows_left_is_listed_at_once_and_given_back()
    {
        await using var server = await MySqlDb.CreateAsync(Ct);
        await using var db = await server.CreateDbContextAsync(Ct);

        await FillAsync(db, rows: 3000);

        (await InfoAsync(db)).Bytes.Should().BeGreaterThan(0);

        await db.Database.ExecuteSqlRawAsync($"DELETE FROM {TABLE} WHERE id > 100", Ct);

        // The server takes deleted rows out of the file a moment after the delete.
        var before = await InfoAsync(db);

        for (var i = 0; i < 300 && before.FreeBytes < 10 * MEGABYTE; i++)
        {
            await Task.Delay(100, Ct);
            before = await InfoAsync(db);
        }

        before.FreeBytes.Should().BeGreaterThan(10 * MEGABYTE);

        (await Optimizer(waitSeconds: 10).OptimizeAsync(db, TABLE, Ct)).Should().BeNull();

        var after = await InfoAsync(db);

        after.FreeBytes.Should().BeLessThan(10 * MEGABYTE);
        (after.Bytes + after.FreeBytes)
            .Should()
            .BeLessThan((before.Bytes + before.FreeBytes)!.Value - 10 * MEGABYTE);
        (await CountAsync(db)).Should().Be(100);
    }

    // Left to itself the database waits a day or a year, and every player whose query needs the
    // table waits behind it.
    [Fact]
    public async Task A_table_somebody_goes_on_using_is_given_up_on_and_left_as_it_was()
    {
        await using var server = await MySqlDb.CreateAsync(Ct);
        await using var db = await server.CreateDbContextAsync(Ct);
        await using var reader = await server.CreateDbContextAsync(Ct);

        await FillAsync(db, rows: 10);

        await using (var reading = await reader.Database.BeginTransactionAsync(Ct))
        {
            (await CountAsync(reader)).Should().Be(10);

            (await Optimizer(waitSeconds: 1).OptimizeAsync(db, TABLE, Ct))
                .Should()
                .Contain("Lock wait timeout");

            await reading.RollbackAsync(Ct);
        }

        (await CountAsync(db)).Should().Be(10);
        (await Optimizer(waitSeconds: 1).OptimizeAsync(db, TABLE, Ct)).Should().BeNull();
    }

    private static TableOptimizer Optimizer(int waitSeconds) =>
        new(Options.Create(new DatabaseConfig { OptimizeLockWaitSeconds = waitSeconds }));

    /// <summary>A table of its own with this many rows of 8 KB.</summary>
    private static async Task FillAsync(DbContext db, int rows)
    {
        await db.Database.ExecuteSqlRawAsync(
            $"CREATE TABLE {TABLE} (id INT AUTO_INCREMENT PRIMARY KEY, payload TEXT NOT NULL) ENGINE=InnoDB",
            Ct
        );
        await db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO {TABLE} (payload) SELECT REPEAT('x', 8000) FROM INFORMATION_SCHEMA.COLUMNS a JOIN (SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3) b LIMIT {{0}}",
            [rows],
            Ct
        );
    }

    private static async Task<DatabaseTableInfo> InfoAsync(
        Turbo.Database.Context.TurboDbContext db
    ) => (await DatabaseDump.TablesAsync(db, Ct)).Single(x => x.Name == TABLE);

    private static async Task<int> CountAsync(DbContext db) =>
        await db
            .Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS Value FROM {TABLE}")
            .SingleAsync(Ct);
}
