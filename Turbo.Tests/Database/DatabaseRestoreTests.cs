using System.Data.Common;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Backups;
using Turbo.Database.Context;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// A whole database backed up to a file and put back (<see cref="BackupFile"/>, <see cref="DatabaseRestore"/>), as
/// an update does when the new version doesn't come up: what changed since is undone, tables made since are
/// gone, and a file that is not whole touches nothing.
/// </summary>
public sealed class DatabaseRestoreTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-restore-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData("backup.sql")]
    [InlineData("backup.sql.gz")]
    public async Task A_restore_undoes_what_changed_and_drops_the_tables_made_since(string name)
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        // A text that ends as a statement does, with every kind of quote in it.
        await ComesBackAsync(
            db,
            Path.Combine(_folder, name),
            "one; -- it's \"two\";\n`three`\\;\nand 🎉"
        );
    }

    [Fact]
    public async Task On_MySQL_a_restore_undoes_what_changed_and_drops_the_tables_made_since()
    {
        await using var mysql = await MySqlDb.CreateAsync(Ct);
        await using var db = await mysql.CreateDbContextAsync(Ct);

        await ComesBackAsync(
            db,
            Path.Combine(_folder, "backup.sql.gz"),
            "one; -- it's \"two\";\n`three`\\;\r\nand 🎉"
        );
    }

    [Fact]
    public async Task A_file_that_was_cut_off_is_refused_before_anything_is_dropped()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);
        var path = Path.Combine(_folder, "backup.sql");

        await BackUpAsync(db, path);

        var whole = await File.ReadAllTextAsync(path, Ct);
        var tables = await DatabaseDump.TableNamesAsync(db, Ct);

        foreach (
            var cut in new[]
            {
                whole.Length / 2,
                whole.LastIndexOf("PRAGMA", StringComparison.Ordinal),
            }
        )
        {
            await File.WriteAllTextAsync(path, whole[..cut], Ct);

            await FluentActions
                .Awaiting(() => DatabaseRestore.RunAsync(db, path, Ct))
                .Should()
                .ThrowAsync<InvalidDataException>();
            (await DatabaseDump.TableNamesAsync(db, Ct)).Should().Equal(tables);
        }
    }

    [Fact]
    public async Task A_backup_that_fails_leaves_no_file()
    {
        var path = Path.Combine(_folder, "backup.sql.gz");

        await FluentActions
            .Awaiting(() => BackupFile.WriteAsync<int>(path, NullLogger.Instance, async writer =>
                {
                    await writer.WriteLineAsync("-- half a backup");

                    throw new IOException("The database went away.");
                }))
            .Should()
            .ThrowAsync<IOException>()
            .WithMessage("The database went away.");

        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
    }

    private static async Task ComesBackAsync(TurboDbContext db, string path, string text)
    {
        var connection = db.Database.GetDbConnection();

        await db.Database.OpenConnectionAsync(Ct);
        await ExecuteAsync(
            connection,
            "CREATE TABLE restore_texts (id INTEGER PRIMARY KEY, text TEXT)"
        );
        await ExecuteAsync(connection, "INSERT INTO restore_texts VALUES (1, @text)", text);

        var tables = await DatabaseDump.TableNamesAsync(db, Ct);

        await BackUpAsync(db, path);

        // What a new version did before it failed: changed rows, a table of its own, one gone.
        await ExecuteAsync(connection, "UPDATE restore_texts SET text = 'changed'");
        await ExecuteAsync(connection, "CREATE TABLE made_since (id INTEGER PRIMARY KEY)");
        await ExecuteAsync(connection, "DROP TABLE packet_manifests");

        await DatabaseRestore.RunAsync(db, path, Ct);

        (await DatabaseDump.TableNamesAsync(db, Ct)).Should().Equal(tables);

        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT text FROM restore_texts WHERE id = 1";
        (await command.ExecuteScalarAsync(Ct)).Should().Be(text);
    }

    private static async Task BackUpAsync(TurboDbContext db, string path)
    {
        var tables = await DatabaseDump.TableNamesAsync(db, Ct);

        await BackupFile.WriteAsync(path, NullLogger.Instance, writer =>
            TestDatabaseDump.Create().WriteAsync(db, tables, "A test", writer, Ct)
        );
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql, string? text = null)
    {
        await using var command = connection.CreateCommand();

        command.CommandText = sql;

        if (text is not null)
        {
            var parameter = command.CreateParameter();

            parameter.ParameterName = "@text";
            parameter.Value = text;
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }
}
