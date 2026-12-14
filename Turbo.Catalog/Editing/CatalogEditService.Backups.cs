using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Extensions;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Players;

namespace Turbo.Catalog.Editing;

public sealed partial class CatalogEditService
{
    /// <summary>How many gone furniture or currency ids a refused rollback names.</summary>
    private const int MISSING_SHOWN_MAX = 5;

    /// <summary>The name of the backup a reset takes of the catalog it empties.</summary>
    public const string RESET_BACKUP_NAME = "Before resetting the catalog";

    /// <summary>What a file sent to restore from is called when it came with no name.</summary>
    private const string UNNAMED_FILE = "a file";

    public async Task<IReadOnlyList<CatalogBackupSummary>> GetBackupsAsync(CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .CatalogBackups.AsNoTracking()
            .OrderByDescending(x => x.Id)
            .Select(x => new CatalogBackupSummary(
                x.Id,
                x.Name,
                x.PlayerId,
                x.CreatedAt,
                x.Automatic,
                x.Pages,
                x.Offers,
                x.Products,
                x.FeaturedItems
            ))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<CatalogBackupFile?> GetBackupFileAsync(int backupId, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .CatalogBackups.AsNoTracking()
            .Where(x => x.Id == backupId)
            .Select(x => new CatalogBackupFile(x.Id, x.CreatedAt, x.Data))
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<CatalogEditResult> BackupAsync(
        PlayerId editor,
        string? name,
        CancellationToken ct
    )
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length > CatalogBackupEntity.NAME_MAX_LENGTH)
            return CatalogEditResult.Refused(
                $"A backup's name is at most {CatalogBackupEntity.NAME_MAX_LENGTH} characters."
            );

        if (trimmed.Length == 0)
            trimmed =
                $"Backup of {Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC";

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await CatalogEditJournal.ReadAllAsync(db, ct).ConfigureAwait(false);
        var backup = await SaveBackupAsync(db, editor, trimmed, automatic: false, rows, ct)
            .ConfigureAwait(false);

        logger.LogInformation(
            "Player {PlayerId} backed up the catalog as {BackupName} ({BackupId})",
            editor,
            backup.Name,
            backup.Id
        );

        return CatalogEditResult.Done(backup.Id);
    }

    public async Task<CatalogEditResult> RollbackAsync(
        PlayerId editor,
        int backupId,
        CancellationToken ct
    )
    {
        // Not while an undo or a redo is moving rows: both read the rows they then rewrite.
        await _historyGate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            var backup = await db
                .CatalogBackups.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == backupId, ct)
                .ConfigureAwait(false);

            if (backup is null)
                return CatalogEditResult.Refused("That backup is gone.");

            CatalogBackupContent? content;

            try
            {
                content = CatalogBackupFormat.Read(db.Model, backup.Data);
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                logger.LogError(ex, "The catalog backup {BackupId} can't be read", backupId);
                content = null;
            }

            if (content is null)
                return CatalogEditResult.Refused("That backup can't be read.");

            var (result, rows) = await PutBackAsync(
                    db,
                    editor,
                    content,
                    $"rolled back to the backup {backup.Name}",
                    $"Before rolling back to {backup.Name}",
                    "The catalog is already as that backup has it.",
                    ct
                )
                .ConfigureAwait(false);

            if (!result.Saved)
                return result;

            logger.LogInformation(
                "Player {PlayerId} rolled the catalog back to {BackupName} ({BackupId}), changing {Rows} rows; what was there is backup {KeptId}",
                editor,
                backup.Name,
                backupId,
                rows,
                result.Id
            );

            return CatalogEditResult.Done(backupId);
        }
        finally
        {
            _historyGate.Release();
        }
    }

    public async Task<CatalogEditResult> RestoreFromFileAsync(
        PlayerId editor,
        string fileName,
        byte[] file,
        CancellationToken ct
    )
    {
        var name = Path.GetFileName(fileName.Trim());

        if (name.Length == 0)
            name = UNNAMED_FILE;

        // Not while an undo or a redo is moving rows: both read the rows they then rewrite.
        await _historyGate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            CatalogBackupContent content;

            try
            {
                content = ReadFile(db.Model, file, Now, ct);
            }
            catch (InvalidDataException ex)
            {
                logger.LogWarning(
                    ex,
                    "Player {PlayerId} sent {FileName} to restore the catalog from, which can't be read",
                    editor,
                    name
                );

                return CatalogEditResult.Refused(ex.Message);
            }

            var (result, rows) = await PutBackAsync(
                    db,
                    editor,
                    content,
                    $"restored the catalog from {name}",
                    $"Before restoring {name}",
                    "The catalog is already as that file has it.",
                    ct
                )
                .ConfigureAwait(false);

            if (!result.Saved)
                return result;

            logger.LogInformation(
                "Player {PlayerId} restored the catalog from {FileName}, changing {Rows} rows; what was there is backup {KeptId}",
                editor,
                name,
                rows,
                result.Id
            );

            return result;
        }
        finally
        {
            _historyGate.Release();
        }
    }

    /// <summary>
    /// The rows a file sent to restore from gives the catalog: a backup's file as it is
    /// downloaded (gzipped JSON), or SQL that puts the catalog's tables back, gzipped or not.
    /// Throws <see cref="InvalidDataException"/>, saying why, when it is neither.
    /// </summary>
    private static CatalogBackupContent ReadFile(
        IModel model,
        byte[] file,
        DateTime now,
        CancellationToken ct
    )
    {
        if (file is not [0x1f, 0x8b, ..])
            return CatalogSqlBackup.Read(model, new MemoryStream(file), now, ct);

        if (!HoldsJson(file))
            return CatalogSqlBackup.Read(
                model,
                new GZipStream(new MemoryStream(file), CompressionMode.Decompress),
                now,
                ct
            );

        CatalogBackupContent? content;

        try
        {
            content = CatalogBackupFormat.Read(model, file);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            throw new InvalidDataException(
                "The file is gzipped JSON, but not a catalog backup downloaded from here.",
                ex
            );
        }

        return content
            ?? throw new InvalidDataException(
                "The file is a catalog backup written by a version of the server this one does not read."
            );

        // A backup's file is JSON inside; a gzipped SQL dump is SQL.
        static bool HoldsJson(byte[] file)
        {
            try
            {
                using var unzip = new GZipStream(
                    new MemoryStream(file),
                    CompressionMode.Decompress
                );
                int first;

                do first = unzip.ReadByte();
                while (first is ' ' or '\t' or '\r' or '\n');

                return first == '{';
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("The file is gzipped, but can't be unpacked.", ex);
            }
        }
    }

    /// <summary>
    /// Puts the saved catalog back as <paramref name="content"/> has it, ids included, as one
    /// step called <paramref name="label"/>; a table it does not hold is left as it is. What was
    /// there is backed up first as <paramref name="keptName"/>, so it can be gone back to after a
    /// publish. Refused, with why, when the catalog is already as it has it (<paramref name="same"/>),
    /// when it would leave a row naming one that is not there, when it sells furniture or prices
    /// in a currency that is gone, when it would take away what something leans on, or when the
    /// database refuses the rows. Done with the kept backup's id, and how many rows it changed.
    /// </summary>
    private async Task<(CatalogEditResult Result, int Rows)> PutBackAsync(
        TurboDbContext db,
        PlayerId editor,
        CatalogBackupContent content,
        string label,
        string keptName,
        string same,
        CancellationToken ct
    )
    {
        var target = content.Rows;

        var current = await CatalogEditJournal.ReadAllAsync(db, ct).ConfigureAwait(false);
        var step = new CatalogEditStep(label, editor, Now);

        // A table the content does not hold (a backup taken before it was kept, one a file
        // leaves out) is left as it is, not emptied.
        step.Add([
            .. current
                .Keys.Union(target.Keys)
                .Where(row => content.Tables.Contains(row.Type))
                .Select(row => new CatalogRowChange(
                    row,
                    current.GetValueOrDefault(row),
                    target.GetValueOrDefault(row)
                ))
                .Where(x =>
                    x.Before is null
                    || x.After is null
                    || !CatalogEditJournal.Same(x.Before, x.After)
                ),
        ]);

        if (!step.Changed)
            return (CatalogEditResult.Refused(same), 0);

        if (CheckLinks(current, content) is { } broken)
            return (CatalogEditResult.Refused(broken), 0);

        if (await CheckGoneAsync(db, step, ct).ConfigureAwait(false) is { } gone)
            return (CatalogEditResult.Refused(gone), 0);

        string? error;

        try
        {
            error = await CatalogEditJournal
                .RestoreAsync(db, step, towardsBefore: false, ct)
                .ConfigureAwait(false);
        }
        // Rows from a file can break a rule of the database's that the checks above don't know.
        // The rows are written in one transaction, so none of them stay.
        catch (Exception ex) when (ex is DbException or DbUpdateException)
        {
            logger.LogWarning(
                ex,
                "The database refused the catalog rows player {PlayerId} put back ({Step})",
                editor,
                label
            );

            return (
                CatalogEditResult.Refused(
                    $"The database refused the rows: {(ex.InnerException ?? ex).Message}"
                ),
                0
            );
        }

        if (error is not null)
            return (CatalogEditResult.Refused(error), 0);

        // What was there is kept too, so the change can itself be gone back on after a publish.
        var kept = await SaveBackupAsync(
                db,
                editor,
                keptName[..Math.Min(keptName.Length, CatalogBackupEntity.NAME_MAX_LENGTH)],
                automatic: true,
                current,
                ct
            )
            .ConfigureAwait(false);

        Interlocked.Increment(ref _unpublished);
        Push(step);

        return (CatalogEditResult.Done(kept.Id), step.Rows.Count());
    }

    /// <summary>
    /// Why the catalog a rollback or a restore would leave can't be: a page under a page, an
    /// offer on a page, a product of an offer or a countdown to a page that it would not have; a
    /// page under itself; two countdowns to one page; or no root, which every page is under. Null
    /// when it holds together, as a backup taken here always does; a file from elsewhere may not.
    /// </summary>
    private static string? CheckLinks(
        Dictionary<CatalogRow, CatalogRowImage> current,
        CatalogBackupContent content
    )
    {
        var pages = Rows<CatalogPageEntity>()
            .ToDictionary(x => x.Id, x => (int?)x.Values[nameof(CatalogPageEntity.ParentEntityId)]);

        if (!pages.ContainsValue(null))
            return "It would leave the catalog with no root page, which every page is under.";

        foreach (var (id, parent) in pages)
            if (parent is { } under && !pages.ContainsKey(under))
                return $"Page {id} would be under page {under}, which would not be there.";

        var rooted = new HashSet<int>();

        foreach (var id in pages.Keys)
        {
            var path = new HashSet<int>();

            for (int? at = id; at is { } page && !rooted.Contains(page); at = pages[page])
                if (!path.Add(page))
                    return $"Page {page} would be under itself.";

            rooted.UnionWith(path);
        }

        var offers = new HashSet<int>();

        foreach (var offer in Rows<CatalogOfferEntity>())
        {
            var page = (int)offer.Values[nameof(CatalogOfferEntity.CatalogPageEntityId)]!;

            if (!pages.ContainsKey(page))
                return $"Offer {offer.Id} would be on page {page}, which would not be there.";

            offers.Add(offer.Id);
        }

        foreach (var product in Rows<CatalogProductEntity>())
        {
            var offer = (int)product.Values[nameof(CatalogProductEntity.CatalogOfferEntityId)]!;

            if (!offers.Contains(offer))
                return $"Product {product.Id} would be of offer {offer}, which would not be there.";
        }

        var counted = new HashSet<int>();

        foreach (var expiry in Rows<CatalogPageExpiryEntity>())
        {
            var page = (int)expiry.Values[nameof(CatalogPageExpiryEntity.CatalogPageEntityId)]!;

            if (!pages.ContainsKey(page))
                return $"A countdown would be to page {page}, which would not be there.";

            if (!counted.Add(page))
                return $"Page {page} would have two countdowns.";
        }

        return null;

        // The catalog as it would be: the content's rows in the tables it holds.
        List<CatalogRowImage> Rows<T>() =>
            [
                .. (content.Tables.Contains(typeof(T)) ? content.Rows : current)
                    .Where(x => x.Key.Type == typeof(T))
                    .Select(x => x.Value),
            ];
    }

    public async Task<CatalogEditResult> ResetAsync(
        PlayerId editor,
        bool withLimited,
        CancellationToken ct
    )
    {
        // Not while an undo or a redo is moving rows: both read the rows they then rewrite.
        await _historyGate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            CatalogEditStep? done = null;
            List<int> series = [];

            // One transaction: a reset refused, or one that fails, leaves the series, the
            // catalog and the backups as they were.
            var result = await dbCtxFactory
                .InTransactionAsync(
                    async db =>
                    {
                        var current = await CatalogEditJournal
                            .ReadAllAsync(db, ct)
                            .ConfigureAwait(false);
                        var step = new CatalogEditStep("reset the catalog", editor, Now);

                        // The root stays: every page is made under one, and the editor never
                        // takes it away; so does a countdown to it.
                        var roots = current
                            .Where(x =>
                                x.Key.Type == typeof(CatalogPageEntity)
                                && x.Value.Values[nameof(CatalogPageEntity.ParentEntityId)] is null
                            )
                            .Select(x => x.Key.Id)
                            .ToHashSet();

                        step.Add([
                            .. current
                                .Where(x =>
                                    x.Key.Type == typeof(CatalogPageEntity)
                                        ? !roots.Contains(x.Key.Id)
                                    : x.Key.Type == typeof(CatalogPageExpiryEntity)
                                        ? !roots.Contains(
                                            (int)
                                                x.Value.Values[
                                                    nameof(
                                                        CatalogPageExpiryEntity.CatalogPageEntityId
                                                    )
                                                ]!
                                        )
                                    : true
                                )
                                .Select(x => new CatalogRowChange(x.Key, x.Value, null)),
                        ]);

                        if (!step.Changed)
                            return UnitOfWork.Rollback(
                                CatalogEditResult.Refused("The catalog is already empty.")
                            );

                        series = await db
                            .LtdSeries.Select(x => x.Id)
                            .ToListAsync(ct)
                            .ConfigureAwait(false);

                        if (series.Count > 0 && !withLimited)
                            return UnitOfWork.Rollback(
                                CatalogEditResult.Refused(
                                    $"The catalog sells {series.Count} limited series: reset it with them taken away too, with their raffle entries and sales."
                                )
                            );

                        // Kept before anything is taken away.
                        var kept = await SaveBackupAsync(
                                db,
                                editor,
                                RESET_BACKUP_NAME,
                                automatic: true,
                                current,
                                ct
                            )
                            .ConfigureAwait(false);

                        await RemoveSeriesAsync(db, series, ct).ConfigureAwait(false);
                        await EmptyAsync(db, current, step, ct).ConfigureAwait(false);

                        done = step;

                        return UnitOfWork.Commit(CatalogEditResult.Done(kept.Id));
                    },
                    ct
                )
                .ConfigureAwait(false);

            if (done is null)
                return result;

            Interlocked.Increment(ref _unpublished);
            Push(done);

            logger.LogWarning(
                "Player {PlayerId} reset the catalog, taking away {Rows} rows and {Series} limited series; what was there is backup {KeptId}",
                editor,
                done.Rows.Count(),
                series.Count,
                result.Id
            );

            await ForgetRafflesAsync(series).ConfigureAwait(false);

            return result;
        }
        finally
        {
            _historyGate.Release();
        }
    }

    /// <summary>
    /// Takes away the rows a reset's step names, a thousand at a time by id. Not through the
    /// change tracker, as an undo puts rows back: a catalog of tens of thousands of offers would
    /// be loaded and deleted a row at a time, minutes against a database across a network, all
    /// while the panel waits. The step already holds each row as it was, for the undo, and the
    /// series that leaned on its products are gone before this runs.
    /// </summary>
    private static async Task EmptyAsync(
        TurboDbContext db,
        Dictionary<CatalogRow, CatalogRowImage> current,
        CatalogEditStep step,
        CancellationToken ct
    )
    {
        var rootId = current
            .Where(x =>
                x.Key.Type == typeof(CatalogPageEntity)
                && x.Value.Values[nameof(CatalogPageEntity.ParentEntityId)] is null
            )
            .Min(x => x.Key.Id);

        List<int> Ids<T>() =>
            [.. step.Rows.Where(x => x.Key.Type == typeof(T)).Select(x => x.Key.Id)];

        foreach (var chunk in Ids<CatalogPageExpiryEntity>().Chunk(1000))
            await db
                .CatalogPageExpiries.Where(x => chunk.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);

        foreach (var chunk in Ids<CatalogFeaturedItemEntity>().Chunk(1000))
            await db
                .CatalogFeaturedItems.Where(x => chunk.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);

        foreach (var chunk in Ids<CatalogProductEntity>().Chunk(1000))
            await db
                .CatalogProducts.Where(x => chunk.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);

        foreach (var chunk in Ids<CatalogOfferEntity>().Chunk(1000))
            await db
                .CatalogOffers.Where(x => chunk.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);

        // Pages hang off one another, so each is moved straight under the root first; then no
        // page being taken away is under another, and they can go in any order.
        var pages = Ids<CatalogPageEntity>();

        foreach (var chunk in pages.Chunk(1000))
            await db
                .CatalogPages.Where(x => chunk.Contains(x.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ParentEntityId, rootId), ct)
                .ConfigureAwait(false);

        foreach (var chunk in pages.Chunk(1000))
            await db
                .CatalogPages.Where(x => chunk.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);
    }

    public async Task<CatalogEditResult> DeleteBackupAsync(
        PlayerId editor,
        int backupId,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var deleted = await db
            .CatalogBackups.Where(x => x.Id == backupId)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        if (deleted == 0)
            return CatalogEditResult.Refused("That backup is gone.");

        logger.LogInformation(
            "Player {PlayerId} deleted the catalog backup {BackupId}",
            editor,
            backupId
        );

        return CatalogEditResult.Done(backupId);
    }

    private static async Task<CatalogBackupEntity> SaveBackupAsync(
        TurboDbContext db,
        PlayerId editor,
        string name,
        bool automatic,
        Dictionary<CatalogRow, CatalogRowImage> rows,
        CancellationToken ct
    )
    {
        var backup = new CatalogBackupEntity
        {
            Name = name,
            PlayerId = editor.Value,
            Automatic = automatic,
            Pages = Count<CatalogPageEntity>(),
            Offers = Count<CatalogOfferEntity>(),
            Products = Count<CatalogProductEntity>(),
            FeaturedItems = Count<CatalogFeaturedItemEntity>(),
            Data = CatalogBackupFormat.Write(db.Model, rows),
        };

        db.CatalogBackups.Add(backup);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return backup;

        int Count<T>() => rows.Keys.Count(x => x.Type == typeof(T));
    }

    /// <summary>
    /// Why a rollback can't write its rows: a product names furniture, or an offer a currency,
    /// that the hotel no longer has. Null when everything it names is there.
    /// </summary>
    private static async Task<string?> CheckGoneAsync(
        TurboDbContext db,
        CatalogEditStep step,
        CancellationToken ct
    )
    {
        var written = step.Rows.Where(x => x.Value.After is not null).ToList();
        var definitions = IdsNamed(
            written,
            typeof(CatalogProductEntity),
            nameof(CatalogProductEntity.FurnitureDefinitionEntityId)
        );
        var currencies = IdsNamed(
            written,
            typeof(CatalogOfferEntity),
            nameof(CatalogOfferEntity.CurrencyTypeId)
        );
        var knownDefinitions = new HashSet<int>();

        // A thousand at a time, so no statement carries a whole generated catalog's ids.
        foreach (var chunk in definitions.Chunk(1000))
        {
            var part = chunk.ToList();

            knownDefinitions.UnionWith(
                await db
                    .FurnitureDefinitions.Where(x => part.Contains(x.Id))
                    .Select(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            );
        }

        var knownCurrencies = await db
            .CurrencyTypes.Where(x => currencies.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var goneDefinitions = definitions.Except(knownDefinitions).Order().ToList();
        var goneCurrencies = currencies.Except(knownCurrencies).Order().ToList();

        if (goneDefinitions.Count > 0)
            return $"The backup sells furniture the hotel no longer has ({Ids(goneDefinitions)}).";

        if (goneCurrencies.Count > 0)
            return $"The backup prices offers in a currency the hotel no longer has ({Ids(goneCurrencies)}).";

        return null;

        static HashSet<int> IdsNamed(
            List<KeyValuePair<CatalogRow, (CatalogRowImage? Before, CatalogRowImage? After)>> rows,
            Type type,
            string column
        ) =>
            [
                .. rows.Where(x => x.Key.Type == type)
                    .Select(x => x.Value.After!.Values.GetValueOrDefault(column))
                    .OfType<int>(),
            ];

        static string Ids(List<int> ids) =>
            ids.Count <= MISSING_SHOWN_MAX
                ? $"ids {string.Join(", ", ids)}"
                : $"ids {string.Join(", ", ids.Take(MISSING_SHOWN_MAX))} and {ids.Count - MISSING_SHOWN_MAX} more";
    }
}
