using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Backups;
using Turbo.Admin.Commands;
using Turbo.Admin.Tables;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// Backing up the database from the panel, for staff with <c>admin.database.backup</c>: the
/// tables to choose from, a backup of those chosen built as SQL (as a job: a large database
/// outlasts the panel's proxy), the backups kept to download, the file itself, and deleting one.
/// It also frees up the space deleted rows still take in the tables chosen, as a job too. All but
/// looking is in the command log (<see cref="AdminActionLog.DATABASE"/>).
/// </summary>
internal sealed class DatabaseEndpoints(
    AdminDatabaseBackups backups,
    AdminTableOptimizer optimizer,
    AdminJobs jobs,
    AdminActionLog audit
)
{
    private const string NO_ACCESS = "You can't back up the database or free up its space.";
    private const string GONE =
        "That backup is gone: a backup is kept for a while after it is built, then deleted. Build it again.";
    private const string BUSY =
        "A backup is being built or space is being freed up already. Try again when that is done.";
    private const string BACKUP = "backup";
    private const string BACKUP_TITLE = "The database backup";
    private const string OPTIMIZE = "optimize";
    private const string OPTIMIZE_TITLE = "Freeing up space";

    public void Map(RouteGroupBuilder secured)
    {
        // One node for all of it: seeing the tables is the start of a backup, and a backup is
        // what building, downloading and deleting one are about. Freeing up space asks far less
        // of whoever does it than reading every table does.
        var group = secured
            .MapGroup("/database")
            .RequirePermission(PermissionNodes.Admin.DATABASE_BACKUP, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Admin.DATABASE_BACKUP, NO_ACCESS);

        group.MapGet("/tables", TablesAsync);
        group.MapGet("/backups", List);
        group.MapPost("/backups", BuildAsync);
        group.MapGet("/backups/{id:guid}/file", DownloadAsync);
        group.MapDelete("/backups/{id:guid}", DeleteAsync);
        group.MapPost("/optimize", OptimizeAsync);
    }

    private async Task<IResult> TablesAsync(CancellationToken ct) =>
        Results.Ok(
            new DatabaseTablesResponse([
                .. (await backups.TablesAsync(ct).ConfigureAwait(false)).Select(
                    x => new DatabaseTableItem(
                        x.Name,
                        x.Rows,
                        x.RowsEstimated,
                        x.Bytes,
                        x.FreeBytes
                    )
                ),
            ])
        );

    private IResult List() =>
        Results.Ok(
            new DatabaseBackupsResponse([.. backups.List().Select(View)], backups.KeepMinutes)
        );

    private Task<IResult> BuildAsync(
        HttpContext http,
        DatabaseTablesRequest request,
        CancellationToken ct
    )
    {
        var identity = AdminIdentity.Of(http);

        return RunAsync(
            identity,
            request,
            BACKUP,
            BACKUP_TITLE,
            async (tables, chosen, workCt) =>
            {
                if (
                    await backups
                        .BuildAsync(identity.PlayerId, identity.Name, tables, workCt)
                        .ConfigureAwait(false)
                    is not { } backup
                )
                    return null;

                return new Done(
                    View(backup),
                    $"{BACKUP} {backup.FileName} {chosen}",
                    CommandOutcome.Completed
                );
            },
            ct
        );
    }

    private Task<IResult> OptimizeAsync(
        HttpContext http,
        DatabaseTablesRequest request,
        CancellationToken ct
    )
    {
        var identity = AdminIdentity.Of(http);

        return RunAsync(
            identity,
            request,
            OPTIMIZE,
            OPTIMIZE_TITLE,
            async (tables, chosen, workCt) =>
            {
                if (
                    await optimizer
                        .RunAsync(identity.PlayerId, tables, workCt)
                        .ConfigureAwait(false)
                    is not { } optimized
                )
                    return null;

                return new Done(
                    new DatabaseOptimizedResponse([
                        .. optimized.Select(x => new DatabaseOptimizedItem(
                            x.Name,
                            x.FreedBytes,
                            x.Error
                        )),
                    ]),
                    $"{OPTIMIZE} {chosen}",
                    optimized.Any(x => x.Error is not null)
                        ? CommandOutcome.Failed
                        : CommandOutcome.Completed
                );
            },
            ct
        );
    }

    /// <summary>
    /// Runs long work on the tables chosen as a job, and logs it as <paramref name="verb"/> and
    /// those tables, also when it fails. The work is given the tables in the database's order and
    /// how the log names them, and answers null when other work is running.
    /// </summary>
    private async Task<IResult> RunAsync(
        AdminIdentity identity,
        DatabaseTablesRequest request,
        string verb,
        string title,
        Func<List<string>, string, CancellationToken, Task<Done?>> work,
        CancellationToken ct
    )
    {
        var requested = (request.Tables ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.Ordinal);

        if (requested.Count == 0)
            return AdminResults.Error(StatusCodes.Status400BadRequest, "Choose the tables first.");

        return await jobs.RunAsync(
                identity.PlayerId,
                title,
                async workCt =>
                {
                    var known = await backups.TablesAsync(workCt).ConfigureAwait(false);
                    var missing = requested
                        .Except(known.Select(x => x.Name), StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                        .ToList();

                    if (missing.Count > 0)
                        return AdminResults.Error(
                            StatusCodes.Status400BadRequest,
                            $"The database has no table {string.Join(", ", missing)}. Load the list again."
                        );

                    var tables = known.Select(x => x.Name).Where(requested.Contains).ToList();
                    var chosen =
                        tables.Count == known.Length ? "all tables" : string.Join(" ", tables);
                    Done? done;

                    try
                    {
                        done = await work(tables, chosen, workCt).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Kept in the command log as failed; AdminJobs logs the exception and answers 500.
                        await LogAsync(identity, $"{verb} {chosen}", CommandOutcome.Failed)
                            .ConfigureAwait(false);

                        throw;
                    }

                    if (done is null)
                        return AdminResults.Error(StatusCodes.Status409Conflict, BUSY);

                    await LogAsync(identity, done.Logged, done.Outcome).ConfigureAwait(false);

                    return Results.Ok(done.Answer);
                },
                ct
            )
            .ConfigureAwait(false);
    }

    private Task LogAsync(AdminIdentity identity, string arguments, CommandOutcome outcome) =>
        audit.WriteAsync(
            AdminActionLog.DATABASE,
            identity.PlayerId,
            arguments,
            outcome,
            // Never the request's: it is done, and a download's file is closed only by sending it.
            CancellationToken.None
        );

    private async Task<IResult> DownloadAsync(Guid id, HttpContext http)
    {
        if (backups.Open(id) is not { } open)
            return AdminResults.Error(StatusCodes.Status404NotFound, GONE);

        await LogAsync(
                AdminIdentity.Of(http),
                $"download {open.Backup.FileName}",
                CommandOutcome.Completed
            )
            .ConfigureAwait(false);

        // Streamed from its file, which the result closes when it is sent.
        return Results.File(open.File, "application/sql", open.Backup.FileName);
    }

    private async Task<IResult> DeleteAsync(Guid id, HttpContext http)
    {
        if (backups.Delete(id) is not { } backup)
            return AdminResults.Error(StatusCodes.Status404NotFound, GONE);

        await LogAsync(
                AdminIdentity.Of(http),
                $"delete {backup.FileName}",
                CommandOutcome.Completed
            )
            .ConfigureAwait(false);

        return Results.NoContent();
    }

    private static DatabaseBackupItem View(AdminDatabaseBackup backup) =>
        new(
            backup.Id,
            backup.FileName,
            [.. backup.Tables],
            backup.Rows,
            backup.Bytes,
            backup.BuiltBy.Value,
            backup.BuiltByName,
            backup.BuiltAtUtc,
            backup.KeptUntilUtc
        );

    /// <summary>Work that was done: what the panel is answered, and how the command log has it.</summary>
    private sealed record Done(object Answer, string Logged, CommandOutcome Outcome);
}
