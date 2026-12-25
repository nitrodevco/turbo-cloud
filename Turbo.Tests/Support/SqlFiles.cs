using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Turbo.Tests.Support;

/// <summary>
/// The SQL files an operator runs by hand (<c>scripts/sql</c>), whole for a real server or one part
/// (<c>-- == heading</c>) for the in-memory SQLite.
/// </summary>
internal static class SqlFiles
{
    public const string FRESH_START = "fresh-start.sql";
    public const string UPGRADE_OLD_ROWS = "upgrade-old-rows.sql";

    /// <summary>What a new hotel starts with, the part of <see cref="FRESH_START"/> SQLite can run.</summary>
    private const string STARTS_WITH = "Part 2: what a hotel starts with";

    private const string HEADING = "-- == ";

    public static string Read(string file) =>
        File.ReadAllText(Path.Combine(RepositoryRoot(), "scripts", "sql", file));

    /// <summary>Gives <paramref name="db"/> what a new hotel starts with.</summary>
    public static async Task GiveWhatAHotelStartsWithAsync(SqliteDb db, CancellationToken ct)
    {
        await using var ctx = await db.CreateDbContextAsync(ct);

        Run((SqliteConnection)ctx.Database.GetDbConnection(), Part(FRESH_START, STARTS_WITH));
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
