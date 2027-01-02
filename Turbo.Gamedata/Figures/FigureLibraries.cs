using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// The clothing libraries and the parts they draw (<c>figure_parts</c>,
/// <see cref="FigurePartBook"/>). A library is given here before it is written to the bundle
/// folder, by a sync or an upload alike: its parts become rows, and where the hotel knows one by
/// another number than its file has - the number was taken - the file is renamed to it
/// (<see cref="FigureLibraryParts.Renumber"/>), so the folder holds every library as the client
/// is to load it and can be served or published as it is. Giving parts numbers takes turns with
/// the figure data's own writes (<see cref="GamedataWriteLock"/>), which give them too.
/// </summary>
internal sealed class FigureLibraries(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    IGamedataFileService files,
    GamedataWriteLock writes,
    ILogger<FigureLibraries> logger
)
{
    private volatile bool _adopted;

    /// <summary>
    /// One of Habbo's libraries as Habbo ships it: its parts are rows, found by Habbo's numbers.
    /// The bundle to keep: the one given, or it renamed to the hotel's numbers.
    /// </summary>
    public Task<byte[]> KeepHabboAsync(string name, byte[] bundle, CancellationToken ct) =>
        KeepAsync(name, bundle, (book, parts) => book.KeepHabbo(name, parts), ct);

    /// <summary>
    /// An uploaded library: its parts are rows, each under the number its file has unless that is
    /// taken. The bundle to keep: the one given, or it renamed to the hotel's numbers.
    /// </summary>
    public Task<byte[]> KeepUploadAsync(string name, byte[] bundle, CancellationToken ct) =>
        KeepAsync(name, bundle, (book, parts) => book.KeepUpload(name, parts), ct);

    /// <summary>Whether a library's name is one Habbo lists, so that an upload under it replaces Habbo's.</summary>
    public async Task<bool> IsHabboAsync(string name, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .FigureParts.AnyAsync(x => x.Library == name && x.HabboId != null, ct)
            .ConfigureAwait(false);
    }

    private async Task<byte[]> KeepAsync(
        string name,
        byte[] bundle,
        Func<
            FigurePartBook,
            List<(string Type, int Number)>,
            Dictionary<(string Type, int Number), int>
        > keep,
        CancellationToken ct
    )
    {
        var library = NitroBundle.Read(bundle);
        var parts = FigureLibraryParts.Read(library, name);

        if (parts.Count == 0)
            return bundle;

        var moved = await writes
            .RunAsync(
                async () =>
                {
                    await AdoptHeldAsync(ct).ConfigureAwait(false);

                    var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    await using var dbCtxScope = dbCtx.ConfigureAwait(false);

                    var book = await FigurePartBook
                        .LoadAsync(
                            dbCtx,
                            tracked: true,
                            ct,
                            numbers: [.. parts.Select(x => x.Number).Distinct()],
                            library: name
                        )
                        .ConfigureAwait(false);
                    var renamed = keep(book, parts);

                    await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

                    return renamed;
                },
                ct
            )
            .ConfigureAwait(false);

        if (moved.Count == 0)
            return bundle;

        logger.LogInformation(
            "The clothing library {Name} draws {Count} parts under numbers that were taken; its pictures were renamed to the next free ones: {Moved}",
            name,
            moved.Count,
            string.Join(", ", moved.Select(x => $"{x.Key.Type} {x.Key.Number} -> {x.Value}"))
        );

        return FigureLibraryParts.Renumber(library, name, moved).Write();
    }

    /// <summary>
    /// What Habbo's figure map lists: each library's parts are listed under it, and no others of
    /// its. A library of the hotel's own that only shares one of Habbo's names is left as it is.
    /// </summary>
    public async Task ListHabboAsync(
        IReadOnlyList<(string Name, IReadOnlyList<(string Type, int Number)> Parts)> libraries,
        CancellationToken ct
    )
    {
        if (libraries.Count == 0)
            return;

        await writes
            .RunAsync(
                async () =>
                {
                    await AdoptHeldAsync(ct).ConfigureAwait(false);

                    var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    await using var dbCtxScope = dbCtx.ConfigureAwait(false);

                    var uploads = (
                        await dbCtx
                            .AssetBundles.AsNoTracking()
                            .Where(x =>
                                x.Kind == AssetBundleKind.Figure
                                && x.Source == AssetBundleSource.Upload
                            )
                            .Select(x => x.Name)
                            .ToListAsync(ct)
                            .ConfigureAwait(false)
                    ).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var book = await FigurePartBook
                        .LoadAsync(dbCtx, tracked: true, ct)
                        .ConfigureAwait(false);

                    book.Expect(libraries.SelectMany(x => x.Parts).Select(x => x.Number));

                    foreach (var (name, parts) in libraries)
                        if (!uploads.Contains(name) || book.IsHabbo(name))
                            book.ListHabbo(name, parts);

                    return await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
                },
                ct
            )
            .ConfigureAwait(false);

        files.Invalidate(GamedataFiles.FIGURE_MAP);
    }

    /// <summary>
    /// Gives the libraries uploaded before parts were rows theirs, from their files: the first
    /// start after the migration, and before any number is given out. Such a file can't be
    /// renamed now, so it keeps every part of its that no library draws.
    /// </summary>
    public async Task AdoptAsync(CancellationToken ct)
    {
        if (_adopted)
            return;

        await writes
            .RunAsync(
                async () =>
                {
                    await AdoptHeldAsync(ct).ConfigureAwait(false);

                    return true;
                },
                ct
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="AdoptAsync"/> for a caller that has the write lock: whoever gives parts
    /// numbers asks first, so an upload the hotel already had keeps its own.
    /// </summary>
    public async Task AdoptHeldAsync(CancellationToken ct)
    {
        if (_adopted)
            return;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var uploads = await dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x =>
                x.Kind == AssetBundleKind.Figure
                && x.Source == AssetBundleSource.Upload
                && x.Hash != null
                && !dbCtx.FigureParts.Any(p => p.Library == x.Name)
            )
            .OrderBy(x => x.Id)
            .Select(x => x.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var adopted = 0;

        foreach (var name in uploads)
        {
            var parts = await PartsOfFileAsync(name, ct).ConfigureAwait(false);

            if (parts.Count == 0)
                continue;

            var book = await FigurePartBook
                .LoadAsync(
                    dbCtx,
                    tracked: true,
                    ct,
                    numbers: [.. parts.Select(x => x.Number).Distinct()],
                    library: name
                )
                .ConfigureAwait(false);

            book.KeepUpload(name, parts, move: false);
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
            adopted++;
        }

        _adopted = true;

        if (adopted == 0)
            return;

        files.Invalidate(GamedataFiles.FIGURE_MAP);
        logger.LogInformation(
            "Gave {Count} uploaded clothing libraries the parts their files hold",
            adopted
        );
    }

    /// <summary>The parts a kept library's file holds; none for a file that is gone or does not read.</summary>
    private async Task<List<(string Type, int Number)>> PartsOfFileAsync(
        string name,
        CancellationToken ct
    )
    {
        var path = store.FullPathOf(AssetBundleKind.Figure, name);

        try
        {
            return File.Exists(path)
                ? FigureLibraryParts.Read(
                    NitroBundle.Read(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false)),
                    name
                )
                : [];
        }
        catch (Exception ex) when (ex is AssetFormatException or JsonException or IOException)
        {
            logger.LogWarning(
                ex,
                "The clothing bundle {Name} gives no parts: it does not read",
                name
            );

            return [];
        }
    }
}
