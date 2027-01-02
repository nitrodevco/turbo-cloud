using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Extensions;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// What the bundles section (<see cref="AssetBundleContentSection"/>) reads and writes: the
/// bundles a pack may hold, a pack's bundle checked and kept as an upload is, and which bundles
/// the hotel still draws from.
/// </summary>
internal sealed partial class AssetBundleService
{
    /// <summary>The kinds whose libraries are named by numbers, Habbo's or the hotel's own.</summary>
    private static readonly AssetBundleKind[] NUMBERED =
    [
        AssetBundleKind.Figure,
        AssetBundleKind.Effect,
        AssetBundleKind.Pet,
    ];

    /// <summary>
    /// The bundles a pack may hold (<see cref="AssetBundleEntityExtensions.HeldAsync"/>). Clothing,
    /// an effect or a pet of Habbo's is none of them, whoever uploaded its file: what it draws is
    /// named by Habbo's numbers, and a pack's is an addition of its own.
    /// </summary>
    internal async Task<List<AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<AssetBundleKind> kinds,
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)>? named,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx.HeldAsync(kinds, named, ids, ct).ConfigureAwait(false);
        var habbo = await HabboLibrariesAsync(
                dbCtx,
                [.. rows.Where(x => NUMBERED.Contains(x.Kind)).Select(x => (x.Kind, x.Name))],
                ct
            )
            .ConfigureAwait(false);

        rows.RemoveAll(x => habbo.Contains((x.Kind, x.Name)));

        return rows;
    }

    /// <summary>
    /// Those of these clothing, effect and pet libraries that are Habbo's: by the file the hotel
    /// has of them, or by what is known of their parts, effect or pet, which stay Habbo's once
    /// staff replaced the file.
    /// </summary>
    internal async Task<HashSet<(AssetBundleKind Kind, string Name)>> HabboLibrariesAsync(
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)> libraries,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await HabboLibrariesAsync(dbCtx, libraries, ct).ConfigureAwait(false);
    }

    private static async Task<HashSet<(AssetBundleKind Kind, string Name)>> HabboLibrariesAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)> libraries,
        CancellationToken ct
    )
    {
        if (libraries.Count == 0)
            return [];

        var names = libraries.Select(x => x.Name).Distinct(StringComparer.Ordinal).ToArray();
        var habbo = new HashSet<(AssetBundleKind, string)>();

        void Found(AssetBundleKind kind, IEnumerable<string> found)
        {
            // A library is one whatever the case of its name, as its row is.
            var theirs = found.ToHashSet(AssetBundleNumbers.NAMES);

            habbo.UnionWith(libraries.Where(x => x.Kind == kind && theirs.Contains(x.Name)));
        }

        foreach (
            var kind in (
                await dbCtx
                    .AssetBundles.AsNoTracking()
                    .Where(x =>
                        NUMBERED.Contains(x.Kind)
                        && x.Source == AssetBundleSource.Habbo
                        && names.Contains(x.Name)
                    )
                    .Select(x => new { x.Kind, x.Name })
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).GroupBy(x => x.Kind, x => x.Name)
        )
            Found(kind.Key, kind);

        Found(
            AssetBundleKind.Figure,
            await dbCtx
                .FigureParts.AsNoTracking()
                .Where(x => x.HabboId != null && x.Library != null && names.Contains(x.Library))
                .Select(x => x.Library!)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        Found(
            AssetBundleKind.Effect,
            await dbCtx
                .AvatarEffects.AsNoTracking()
                .Where(x => x.HabboId != null && names.Contains(x.Library))
                .Select(x => x.Library)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );
        Found(
            AssetBundleKind.Pet,
            await dbCtx
                .PetTypes.AsNoTracking()
                .Where(x => x.HabboId != null && names.Contains(x.Library))
                .Select(x => x.Library)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        );

        return habbo;
    }

    /// <summary>
    /// The number a pack knows each part of these clothing libraries by, by the one the hotel
    /// has for it: the number its file had as it was taken in.
    /// </summary>
    internal async Task<
        Dictionary<string, Dictionary<(string Type, int Number), int>>
    > FileNumbersAsync(IReadOnlyCollection<string> libraries, CancellationToken ct)
    {
        if (libraries.Count == 0)
            return [];

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .FigureParts.AsNoTracking()
            .Where(x => x.Library != null && x.FileId != null && libraries.Contains(x.Library))
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Library,
                x.Type,
                x.Number,
                x.FileId,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows.GroupBy(x => x.Library!, AssetBundleNumbers.NAMES)
            .ToDictionary(
                x => x.Key,
                x => x.ToDictionary(part => (part.Type, part.Number), part => part.FileId!.Value),
                AssetBundleNumbers.NAMES
            );
    }

    /// <summary>
    /// What a library that is kept has that packs may wait for, as they name it
    /// (<see cref="ContentNames"/>): each part its file draws, its effect, or its pet.
    /// </summary>
    private static ImmutableArray<string> Brings(
        AssetBundleKind kind,
        string name,
        NitroBundle library
    ) =>
        kind switch
        {
            AssetBundleKind.Figure =>
            [
                .. FigureLibraryParts
                    .Read(library, name)
                    .Select(x => ContentNames.ClothingPart(name, x.Type, x.Number)),
            ],
            AssetBundleKind.Effect => [ContentNames.Effect(name)],
            AssetBundleKind.Pet => [ContentNames.Pet(name)],
            _ => [],
        };

    /// <summary>
    /// Why <paramref name="data"/> can't be kept as a pack's bundle of <paramref name="kind"/>
    /// called <paramref name="name"/>; null when it can. A pack's bundle is a <c>.nitro</c> the
    /// hotel keeps as it is, so the ledger tells it by its bytes: a library still to convert is
    /// uploaded on the Assets page, and the pack made from there.
    /// </summary>
    internal string? PackBundleProblem(AssetBundleKind kind, string name, byte[] data)
    {
        if (!store.IsValidName(kind, name))
            return "Its name can't be a bundle's: use letters, digits, _, - and .";

        try
        {
            CheckFile(data);

            if (LegacyNitroBundle.IsLegacy(data) || !NitroBundle.IsNitro(data))
                return "It is not a .nitro bundle as this server keeps them: upload the library on the Assets page and make the pack from the hotel's.";

            return
                AssetKindDetector.Of(NitroBundle.Read(data).AssetData(name)) is { } found
                && found != kind
                ? $"It is a library of another kind ({found}), not {kind}."
                : null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
        catch (AssetFormatException ex)
        {
            return $"The file can't be taken: {ex.Message}";
        }
    }

    /// <summary>
    /// Keeps a pack's bundle as an upload is kept, over the bundle of its name when there is
    /// one; the id of its row. <paramref name="data"/> is one
    /// <see cref="PackBundleProblem"/> found nothing wrong with.
    /// </summary>
    internal async Task<int> KeepPackBundleAsync(
        AssetBundleKind kind,
        string name,
        byte[] data,
        ContentActor actor,
        CancellationToken ct
    )
    {
        await KeepAsync(kind, name, data, actor.Player, ct).ConfigureAwait(false);

        logger.LogInformation(
            "The asset bundle {Kind} {Name} is the pack {PackKey}'s",
            kind,
            name,
            actor.PackKey
        );

        return (await HeldAsync([kind], [(kind, name)], null, ct).ConfigureAwait(false))
            .Single()
            .Id;
    }
}
