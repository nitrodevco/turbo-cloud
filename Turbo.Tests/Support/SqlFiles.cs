using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Tests.Support;

/// <summary>
/// The SQL files an operator runs by hand (<c>scripts/sql</c>): what a new hotel starts with, a file
/// per group of data, and the two only a real server can run whole.
/// </summary>
internal static class SqlFiles
{
    public const string REMOVE_ALL_PLAYERS = "remove-all-players.sql";
    public const string UPGRADE_OLD_ROWS = "upgrade-old-rows.sql";

    private const string FRESH_START = "fresh-start";

    private const string HEADING = "-- == ";

    public static string Read(string file) =>
        File.ReadAllText(Path.Combine(RepositoryRoot(), "scripts", "sql", file));

    /// <summary>Every file of what a new hotel starts with, in the order <c>*.sql</c> gives them.</summary>
    public static IReadOnlyList<string> FreshStart() =>
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(RepositoryRoot(), "scripts", "sql", FRESH_START),
                    "*.sql"
                )
                .Select(x => $"{FRESH_START}/{Path.GetFileName(x)}")
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>Gives <paramref name="db"/> what a new hotel starts with.</summary>
    public static async Task GiveWhatAHotelStartsWithAsync(SqliteDb db, CancellationToken ct)
    {
        foreach (var file in FreshStart())
            await RunAsync(db, file, ct);
    }

    /// <summary>Runs one file of <see cref="FreshStart"/>.</summary>
    public static async Task RunAsync(SqliteDb db, string file, CancellationToken ct)
    {
        await using var ctx = await db.CreateDbContextAsync(ct);

        Run((SqliteConnection)ctx.Database.GetDbConnection(), Read(file));
    }

    /// <summary>Runs the part of <see cref="UPGRADE_OLD_ROWS"/> under <paramref name="heading"/>.</summary>
    public static async Task UpgradeAsync(SqliteDb db, string heading, CancellationToken ct)
    {
        await using var ctx = await db.CreateDbContextAsync(ct);

        Run((SqliteConnection)ctx.Database.GetDbConnection(), Part(UPGRADE_OLD_ROWS, heading));
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql.Replace(
            "SET FOREIGN_KEY_CHECKS = ",
            "PRAGMA foreign_keys = ",
            StringComparison.Ordinal
        );
        command.ExecuteNonQuery();
    }

    private static string Part(string file, string heading)
    {
        var text = Read(file).ReplaceLineEndings("\n");
        var start = text.IndexOf(HEADING + heading + "\n", StringComparison.Ordinal);

        if (start < 0)
            throw new InvalidOperationException($"{file} has no part '{heading}'.");

        var end = text.IndexOf("\n" + HEADING, start, StringComparison.Ordinal);

        return end < 0 ? text[start..] : text[start..end];
    }

    // The test binaries may be built anywhere (-p:OutDir), so fall back to this source file.
    private static string RepositoryRoot([CallerFilePath] string sourceFile = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(sourceFile) })
            for (
                var dir = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start);
                dir is not null;
                dir = dir.Parent
            )
                if (File.Exists(Path.Combine(dir.FullName, "Turbo.Cloud.sln")))
                    return dir.FullName;

        throw new InvalidOperationException("Turbo.Cloud.sln was not found above the tests.");
    }
}
