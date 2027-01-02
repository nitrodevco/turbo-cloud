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
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Habbo;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Effects;

/// <summary>
/// The effect libraries and the effects they are (<c>avatar_effects</c>). One library is one
/// effect, under the number its row has: Habbo's for Habbo's, unless an effect had that number
/// already, and else one of the hotel's own range (<see cref="CustomNumbers.EFFECTS"/>). A library is given here before it is written to the bundle folder, by a
/// sync or an upload alike, and is renamed to the hotel's numbers where they differ from its
/// file's (<see cref="EffectLibraryNumbers"/>), so the folder holds every library as the client
/// is to load it and can be served or published as it is. A dance library is no numbered effect
/// and has no row.
/// </summary>
internal sealed class EffectLibraries(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    IGamedataFileService files,
    IAvatarEffectProvider effects,
    HabboReleaseItems habboItems,
    TimeProvider time,
    ILogger<EffectLibraries> logger
)
{
    // Numbers are given one caller at a time: a sync and an upload may run together.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _adopted;

    /// <summary>
    /// What Habbo's effect map lists: each effect is a row, found by Habbo's number, and a new
    /// one takes Habbo's number unless an effect of the hotel's has it. A library of the hotel's
    /// own under the name Habbo lists is the effect Habbo means, and keeps its number.
    /// </summary>
    /// <param name="listed">Each numbered effect of Habbo's map, with the library it is drawn from.</param>
    public async Task ListHabboAsync(
        IReadOnlyList<(int Number, string Library)> listed,
        CancellationToken ct
    )
    {
        // One effect a number and one effect a library: the client loads a library for the
        // first effect its map lists it under, and skips it for any other.
        var habbo = listed
            .Where(x => x.Number > 0)
            .OrderBy(x => x.Number)
            .DistinctBy(x => x.Number)
            .DistinctBy(x => x.Library, AssetBundleNumbers.NAMES)
            .ToList();

        if (habbo.Count == 0)
            return;

        var moved = new List<(int Habbo, int Number, string Library)>();

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            await AdoptHeldAsync(ct).ConfigureAwait(false);

            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            var rows = await dbCtx.AvatarEffects.ToListAsync(ct).ConfigureAwait(false);
            var byHabbo = rows.Where(x => x.HabboId is not null)
                .ToDictionary(x => x.HabboId!.Value);
            var byLibrary = rows.ToDictionary(x => x.Library, AssetBundleNumbers.NAMES);
            // The next free number passes over those Habbo lists, so one of Habbo's that gives
            // way does not take another of Habbo's in turn.
            var numbers = new RowNumbers(
                CustomNumbers.EFFECTS,
                rows.Select(x => x.Id),
                aside: habbo.Select(x => x.Number)
            );

            foreach (var (number, library) in habbo)
            {
                if (byHabbo.TryGetValue(number, out var row))
                {
                    // Habbo draws the effect from another library now.
                    if (
                        !AssetBundleNumbers.NAMES.Equals(row.Library, library)
                        && !byLibrary.ContainsKey(library)
                    )
                    {
                        byLibrary.Remove(row.Library);
                        row.Library = library;
                        byLibrary[library] = row;
                    }

                    continue;
                }

                if (byLibrary.TryGetValue(library, out row))
                {
                    if (row.HabboId is null)
                    {
                        row.HabboId = number;
                        byHabbo[number] = row;
                    }

                    continue;
                }

                row = new AvatarEffectEntity
                {
                    Id = numbers.Take(number),
                    Library = library,
                    HabboId = number,
                };
                dbCtx.AvatarEffects.Add(row);
                byHabbo[number] = row;
                byLibrary[library] = row;

                if (row.Id != number)
                    moved.Add((number, row.Id, library));
            }

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        files.Invalidate(GamedataFiles.EFFECT_MAP);

        if (moved.Count == 0)
            return;

        // Habbo's furni that put one of them on are read in the hotel's numbers from here on.
        habboItems.Forget();
        logger.LogInformation(
            "{Count} of Habbo's effects have numbers the hotel had given its own, and take the next free ones: {Moved}",
            moved.Count,
            string.Join(", ", moved.Select(x => $"{x.Library} {x.Habbo} -> {x.Number}"))
        );
    }

    /// <summary>
    /// One of Habbo's libraries as Habbo ships it, in Habbo's numbers. The bundle to keep: the
    /// one given, or it renamed where the hotel knows an effect it names by another number.
    /// Habbo's effects are listed first (<see cref="ListHabboAsync"/>).
    /// </summary>
    public async Task<byte[]> KeepHabboAsync(string name, byte[] bundle, CancellationToken ct)
    {
        Dictionary<int, int> moved;
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        await using (dbCtx.ConfigureAwait(false))
            moved = await HabboEffectNumbers.MovedAsync(dbCtx, ct).ConfigureAwait(false);

        if (moved.Count == 0)
            return bundle;

        var library = NitroBundle.Read(bundle);
        var renamed = EffectLibraryNumbers.Renumber(library, name, moved);

        if (ReferenceEquals(renamed, library))
            return bundle;

        logger.LogInformation(
            "The effect library {Name} names effects the hotel knows by other numbers than Habbo; it was renamed to the hotel's",
            name
        );

        return renamed.Write();
    }

    /// <summary>
    /// An uploaded library: it is an effect under the number its row has, or - new - one of the
    /// hotel's own range, its file's when that is a free one of it. The bundle to keep: the one given, or it renamed to
    /// the effect's number. A library that is no numbered effect (a dance) is kept as it is,
    /// and a copy of Habbo's own file, in Habbo's number, is read as Habbo ships it
    /// (<see cref="KeepHabboAsync"/>).
    /// </summary>
    public async Task<byte[]> KeepUploadAsync(string name, byte[] bundle, CancellationToken ct)
    {
        var library = NitroBundle.Read(bundle);

        if (EffectLibraryNumbers.Read(library, name) is not { } had || had <= 0)
            return bundle;

        int number;
        int? habbo;

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            await AdoptHeldAsync(ct).ConfigureAwait(false);

            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            (number, habbo) = await GiveAsync(dbCtx, name, numbers => numbers.TakeOwn(had), ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        if (habbo == had)
            return await KeepHabboAsync(name, bundle, ct).ConfigureAwait(false);

        if (number == had)
            return bundle;

        logger.LogInformation(
            "The effect library {Name} is effect {Number} here, and {Had} in its file, so it was renamed",
            name,
            number,
            had
        );

        return EffectLibraryNumbers.RenumberOwn(library, name, number).Write();
    }

    /// <summary>
    /// Sets how long one use of an effect lasts, or - null - leaves it to the hotel's usual
    /// length; false when no effect has the number.
    /// </summary>
    public async Task<bool> SetDurationAsync(int effectId, int? seconds, CancellationToken ct) =>
        await SetDurationsAsync(new Dictionary<int, int?> { [effectId] = seconds }, ct)
            .ConfigureAwait(false) > 0;

    /// <summary>
    /// Sets how long one use of each effect lasts (<see cref="SetDurationAsync"/>); how many of
    /// them there are.
    /// </summary>
    public async Task<int> SetDurationsAsync(
        IReadOnlyDictionary<int, int?> seconds,
        CancellationToken ct
    )
    {
        var ids = seconds.Keys.ToList();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<AvatarEffectEntity> rows;

        await using (dbCtx.ConfigureAwait(false))
        {
            rows = await dbCtx
                .AvatarEffects.Where(x => ids.Contains(x.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false);

            foreach (var row in rows)
                row.DurationSeconds = seconds[row.Id];

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (rows.Count > 0)
            await effects.ReloadAsync(ct).ConfigureAwait(false);

        return rows.Count;
    }

    /// <summary>The effects drawn by one of <paramref name="libraries"/> or numbered one of <paramref name="ids"/>, Habbo's too.</summary>
    public async Task<List<AvatarEffectEntity>> FindAsync(
        IReadOnlyCollection<string> libraries,
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .AvatarEffects.AsNoTracking()
            .Where(x => libraries.Contains(x.Library) || ids.Contains(x.Id))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>The hotel's own effects, by library.</summary>
    public async Task<List<AvatarEffectEntity>> OwnAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .AvatarEffects.AsNoTracking()
            .Where(x => x.HabboId == null)
            .OrderBy(x => x.Library)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// After an effect bundle was kept or removed: the effect map is built again, and the
    /// effects the hotel has are read again (<see cref="IAvatarEffectProvider"/>).
    /// </summary>
    public Task ChangedAsync(CancellationToken ct)
    {
        files.Invalidate(GamedataFiles.EFFECT_MAP);

        return effects.ReloadAsync(ct);
    }

    /// <summary>
    /// Gives the effect libraries the hotel had before effects were rows theirs, from their
    /// files: the first start after the migration, and before any number is given out. Each
    /// keeps its file's number; one whose number an effect has gets the next free one, and its file is renamed to it: such a
    /// library was in no effect map, so nothing wore it under the number it had.
    /// </summary>
    public async Task AdoptAsync(CancellationToken ct)
    {
        if (_adopted)
            return;

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            await AdoptHeldAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task AdoptHeldAsync(CancellationToken ct)
    {
        if (_adopted)
            return;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var bundles = await dbCtx
            .AssetBundles.Where(x =>
                x.Kind == AssetBundleKind.Effect
                && x.Hash != null
                && !dbCtx.AvatarEffects.Any(e => e.Library == x.Name)
            )
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var adopted = 0;

        foreach (var bundle in bundles)
        {
            if (await ReadFileAsync(bundle.Name, ct).ConfigureAwait(false) is not { } library)
                continue;

            if (EffectLibraryNumbers.Read(library, bundle.Name) is not { } had || had <= 0)
                continue;

            var (number, _) = await GiveAsync(dbCtx, bundle.Name, numbers => numbers.Take(had), ct)
                .ConfigureAwait(false);

            adopted++;

            if (number == had)
                continue;

            var renamed = EffectLibraryNumbers.RenumberOwn(library, bundle.Name, number).Write();

            bundle.Hash = await store
                .WriteAsync(AssetBundleKind.Effect, bundle.Name, renamed, ct)
                .ConfigureAwait(false);
            bundle.Size = renamed.LongLength;
            bundle.UpdatedAt = time.GetUtcNow().UtcDateTime;
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            logger.LogInformation(
                "The effect library {Name} is effect {Number}: its file's number {Had} is another effect's, so it was renamed",
                bundle.Name,
                number,
                had
            );
        }

        _adopted = true;

        if (adopted == 0)
            return;

        await ChangedAsync(ct).ConfigureAwait(false);
        logger.LogInformation(
            "Gave {Count} effect libraries the effects their files hold",
            adopted
        );
    }

    /// <summary>
    /// The number the library's effect has, and Habbo's for it when it is one of Habbo's: its
    /// row's, or - a new row - the one <paramref name="take"/> takes. Under the gate.
    /// </summary>
    private static async Task<(int Number, int? HabboId)> GiveAsync(
        TurboDbContext dbCtx,
        string name,
        Func<RowNumbers, int> take,
        CancellationToken ct
    )
    {
        var rows = await dbCtx
            .AvatarEffects.AsNoTracking()
            .Select(x => new
            {
                x.Id,
                x.Library,
                x.HabboId,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (rows.FirstOrDefault(x => AssetBundleNumbers.NAMES.Equals(x.Library, name)) is { } row)
            return (row.Id, row.HabboId);

        var number = take(new RowNumbers(CustomNumbers.EFFECTS, rows.Select(x => x.Id)));

        dbCtx.AvatarEffects.Add(new AvatarEffectEntity { Id = number, Library = name });
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        return (number, null);
    }

    /// <summary>A kept library's file; null for a file that is gone or does not read.</summary>
    private async Task<NitroBundle?> ReadFileAsync(string name, CancellationToken ct)
    {
        var path = store.FullPathOf(AssetBundleKind.Effect, name);

        try
        {
            return File.Exists(path)
                ? NitroBundle.Read(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false))
                : null;
        }
        catch (Exception ex) when (ex is AssetFormatException or JsonException or IOException)
        {
            logger.LogWarning(
                ex,
                "The effect bundle {Name} gives no effect: it does not read",
                name
            );

            return null;
        }
    }
}
