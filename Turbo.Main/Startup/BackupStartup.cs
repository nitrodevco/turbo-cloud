using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Turbo.Database.Backups;
using Turbo.Database.Context;
using Turbo.Database.Migrations;

namespace Turbo.Main.Startup;

/// <summary>
/// <c>Turbo.Main backup</c> and <c>Turbo.Main restore</c>: the hotel's whole database to a file and back. An
/// update backs it up while the hotel is stopped, and puts it back when the new version doesn't come up
/// (<c>docs/deployment.md</c>).
/// </summary>
internal static class BackupStartup
{
    /// <summary>
    /// How much of the tables' size on disk a compressed backup may take at most. It is a tenth to a fifth on a
    /// hotel's tables, whose indexes aren't in it.
    /// </summary>
    private const int ROOM_DIVISOR = 3;

    /// <summary>Returns the process exit code.</summary>
    public static async Task<int> RunCommandAsync(
        IServiceProvider services,
        BackupCommandOptions options,
        ILogger log,
        CancellationToken ct
    )
    {
        var path = Path.GetFullPath(options.Path);

        try
        {
            return await DatabaseStartup
                .WithCoreAsync(
                    services,
                    db =>
                        options.Restore ? RestoreAsync(db, path, log, ct)
                        : options.Check ? CheckAsync(db, path, log, ct)
                        : BackupAsync(
                            db,
                            services.GetRequiredService<DatabaseDump>(),
                            path,
                            log,
                            ct
                        ),
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
            when (ex
                    is MigrationException
                        or IOException
                        or InvalidDataException
                        or UnauthorizedAccessException
            )
        {
            log.LogCritical("{Message}", ex.Message);

            return DatabaseStartup.EXIT_FAILED;
        }
    }

    public static void PrintUsage(ILogger log, string? error)
    {
        if (error is not null)
            log.LogError("{Error}", error);

        // Not through the logger: it puts a message on one line, and this is read, not parsed.
        System.Console.WriteLine(BackupCommandLine.USAGE);
    }

    private static async Task<int> BackupAsync(
        TurboDbContext db,
        DatabaseDump dump,
        string path,
        ILogger log,
        CancellationToken ct
    )
    {
        if (File.Exists(path))
            throw new IOException($"There is a file {path} already. A backup goes to a new one.");

        var tables = await DatabaseDump.TableNamesAsync(db, ct).ConfigureAwait(false);
        var database = db.Database.GetDbConnection().Database;
        var rows = await BackupFile
            .WriteAsync(path, log, writer =>
                dump.WriteAsync(
                    db,
                    tables,
                    $"A backup of the whole database {database}, made by the server.",
                    writer,
                    ct
                )
            )
            .ConfigureAwait(false);

        log.LogInformation(
            "Backed up {Tables} tables ({Rows} rows) to {File} ({Megabytes} MB)",
            tables.Count,
            rows,
            path,
            Megabytes(new FileInfo(path).Length)
        );

        return DatabaseStartup.EXIT_OK;
    }

    private static async Task<int> CheckAsync(
        TurboDbContext db,
        string path,
        ILogger log,
        CancellationToken ct
    )
    {
        var tables = await DatabaseDump.TablesAsync(db, ct).ConfigureAwait(false);
        var needed = tables.Sum(x => x.Bytes ?? 0) / ROOM_DIVISOR;
        var folder = Path.GetDirectoryName(path)!;
        var free = new DriveInfo(folder).AvailableFreeSpace;

        if (free >= needed)
        {
            log.LogInformation(
                "There is room for a backup: {Needed} MB at most, and {Free} MB is free",
                Megabytes(needed),
                Megabytes(free)
            );

            return DatabaseStartup.EXIT_OK;
        }

        log.LogCritical(
            "There is no room for a backup of the database in {Folder}: it may take {Needed} MB, and {Free} MB is free.",
            folder,
            Megabytes(needed),
            Megabytes(free)
        );

        return DatabaseStartup.EXIT_FAILED;
    }

    private static async Task<int> RestoreAsync(
        TurboDbContext db,
        string path,
        ILogger log,
        CancellationToken ct
    )
    {
        var (dropped, statements) = await DatabaseRestore
            .RunAsync(db, path, ct)
            .ConfigureAwait(false);

        log.LogInformation(
            "Restored the database from {File}: {Dropped} tables dropped, {Statements} statements run",
            path,
            dropped,
            statements
        );

        return DatabaseStartup.EXIT_OK;
    }

    private static string Megabytes(long bytes) =>
        Math.Ceiling(bytes / (1024m * 1024m)).ToString("0", CultureInfo.InvariantCulture);
}
