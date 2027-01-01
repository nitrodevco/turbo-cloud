using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// Brings a hotel whose catalog pictures, icons and badges are still in the folders they had before
/// (<see cref="AssetBundleStore.FORMER_FOLDERS"/>) to the image library's, as the server starts and
/// before anything reads them: the files move, and one the library kept there itself becomes its
/// kind's (<see cref="ImageLibraryPaths.OwnerOf"/>), so each file has one record. With nothing left
/// to move it only looks. What fails is logged and tried again at the next start, and until then a
/// sync takes Habbo's again.
/// </summary>
internal sealed class ImageLibraryMove(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    ILogger<ImageLibraryMove> logger
) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            await MoveAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Moving the catalog's pictures and the badges into the image library's folders failed; it is tried again at the next start"
            );
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    private async Task MoveAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var library = (
            await dbCtx
                .AssetBundles.Where(x =>
                    x.Kind == AssetBundleKind.LibraryImage
                    && (
                        x.Name.StartsWith(ImageLibraryPaths.CATALOGUE)
                        || x.Name.StartsWith(ImageLibraryPaths.BADGES)
                    )
                )
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(x => ImageLibraryPaths.OwnerOf(x.Name).Kind != AssetBundleKind.LibraryImage)
            .ToList();
        var files = AssetBundleStore
            .FORMER_FOLDERS.Select(x =>
                (Folder: Path.Combine(store.Root, x.Folder), x.LibraryFolder)
            )
            .Where(x => Directory.Exists(x.Folder))
            .SelectMany(x =>
                Directory
                    .EnumerateFiles(x.Folder)
                    .Select(file => (File: file, Path: x.LibraryFolder + Path.GetFileName(file)))
            )
            .ToList();

        if (library.Count > 0 || files.Count > 0)
        {
            var owned = (
                await dbCtx
                    .AssetBundles.Where(x =>
                        x.Kind != AssetBundleKind.LibraryImage
                        && ImageLibraryPaths.KINDS.Contains(x.Kind)
                    )
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToDictionary(x => (x.Kind, x.Name), AssetSyncPlan.KEYS);
            var replaced = HandOver(dbCtx, library, owned);
            var moved = files.Count(x => MoveFile(x.File, x.Path, owned, replaced));

            // After the files: a start that stopped in between finds the same rows and decides the same.
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            logger.LogInformation(
                "Moved {Files} catalog pictures, icons and badges into the image library's folders, and made {Rows} of the library's own records theirs",
                moved,
                library.Count
            );
        }

        foreach (var former in AssetBundleStore.FORMER_FOLDERS)
            DropEmpty(Path.Combine(store.Root, former.Folder));
    }

    /// <summary>
    /// Makes the library's records of those folders' pictures the ones of the kinds that keep them.
    /// Where the kind has one of the name its own stays, unless the library's is an upload, or the
    /// kind's has no file. Answers the hash each of Habbo's had that an upload replaced so.
    /// </summary>
    private static Dictionary<(AssetBundleKind Kind, string Name), string> HandOver(
        TurboDbContext dbCtx,
        List<AssetBundleEntity> library,
        Dictionary<(AssetBundleKind Kind, string Name), AssetBundleEntity> owned
    )
    {
        var replaced = new Dictionary<(AssetBundleKind Kind, string Name), string>(
            AssetSyncPlan.KEYS
        );

        foreach (var row in library)
        {
            var owner = ImageLibraryPaths.OwnerOf(row.Name);

            if (!owned.TryGetValue(owner, out var had))
            {
                row.Kind = owner.Kind;
                row.Name = owner.Name;
                owned[owner] = row;

                continue;
            }

            if (
                row.Hash is not null
                && (had.Hash is null || row.Source == AssetBundleSource.Upload)
            )
            {
                if (had is { Hash: { } hash, Source: not AssetBundleSource.Upload })
                    replaced[owner] = hash;

                had.Name = owner.Name;
                had.Source = row.Source;
                had.Revision = row.Revision;
                had.Hash = row.Hash;
                had.Size = row.Size;
                had.Error = row.Error;
                had.Retry = row.Retry;
                had.UpdatedAt = row.UpdatedAt;
            }

            dbCtx.AssetBundles.Remove(row);
        }

        return replaced;
    }

    /// <summary>
    /// Moves a file of a former folder to where its kind is kept now. With another picture there
    /// already the one on record is kept, and the other goes only when it is Habbo's. False, with
    /// why in the log, for a file that stays where it was.
    /// </summary>
    private bool MoveFile(
        string file,
        string path,
        Dictionary<(AssetBundleKind Kind, string Name), AssetBundleEntity> owned,
        Dictionary<(AssetBundleKind Kind, string Name), string> replaced
    )
    {
        var owner = ImageLibraryPaths.OwnerOf(path);

        if (!store.IsValidName(owner.Kind, owner.Name))
        {
            logger.LogWarning("{File} stays: a picture can't have its name", file);

            return false;
        }

        var target = store.FullPathOf(owner.Kind, owner.Name);

        if (!File.Exists(target))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target);

            return true;
        }

        var hash = GamedataBytes.Hash(File.ReadAllBytes(file));

        if (
            hash == GamedataBytes.Hash(File.ReadAllBytes(target))
            || hash == replaced.GetValueOrDefault(owner)
        )
        {
            File.Delete(file);

            return true;
        }

        if (hash == owned.GetValueOrDefault(owner)?.Hash)
        {
            File.Move(file, target, overwrite: true);

            return true;
        }

        logger.LogWarning("{File} stays: another picture is at {Target}", file, target);

        return false;
    }

    private static void DropEmpty(string folder)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            Directory.Delete(folder);
    }
}
