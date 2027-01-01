using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// What the hotel names, and so which bundles it uses: the asset names of its furniture
/// definitions (a definition's name without its <c>*N</c> colour), with the posters and campaign
/// versions of what it has (<see cref="FurnitureAssetNames"/>), and the pet types its breeds
/// are of. An effect or clothing bundle is always used: the client may be asked for any effect,
/// and figuredata names clothing by part, not by library.
/// </summary>
internal sealed class AssetBundleUsage
{
    private AssetBundleUsage(HashSet<string> furniture, HashSet<int> petTypes)
    {
        Furniture = furniture;
        PetTypes = petTypes;
    }

    /// <summary>The asset names the furniture definitions use.</summary>
    public HashSet<string> Furniture { get; }

    /// <summary>The pet types with breeds.</summary>
    public HashSet<int> PetTypes { get; }

    /// <summary>
    /// What the hotel names of the bundles of <paramref name="kind"/>, or of every kind when null:
    /// a list of effects reads neither the definitions nor the breeds. The names are told apart
    /// here, exactly: the database's <c>DISTINCT</c> takes a temporary table and its collation folds
    /// case, merging names the bundles keep apart. The definitions numbered one of
    /// <paramref name="leaving"/> are not counted: they are about to go.
    /// </summary>
    public static async Task<AssetBundleUsage> LoadAsync(
        TurboDbContext dbCtx,
        AssetBundleKind? kind,
        CancellationToken ct,
        IReadOnlyCollection<int>? leaving = null
    )
    {
        var names = kind is null or AssetBundleKind.Furniture
            ? await dbCtx
                .FurnitureDefinitions.AsNoTracking()
                .Where(x => leaving == null || !leaving.Contains(x.Id))
                .Select(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false)
            : [];
        var petTypes = kind is null or AssetBundleKind.Pet
            ? await PetTypesAsync(dbCtx, ct).ConfigureAwait(false)
            : [];

        return new AssetBundleUsage(
            names.Select(FurnitureAssetNames.BundleNameOf).ToHashSet(StringComparer.Ordinal),
            [.. petTypes]
        );
    }

    /// <summary>The pet types with breeds, each once.</summary>
    public static Task<List<int>> PetTypesAsync(TurboDbContext dbCtx, CancellationToken ct) =>
        dbCtx.PetBreeds.AsNoTracking().Select(x => x.TypeId).Distinct().ToListAsync(ct);

    /// <summary>Whether the hotel names the bundle of this kind and name, a pet's by the types it is.</summary>
    public bool IsUsed(AssetBundleKind kind, string name, AssetBundleNumbers numbers) =>
        kind switch
        {
            AssetBundleKind.Furniture => Furniture.Contains(name)
                || FurnitureAssetNames.SourceOf(name) is { } source && Furniture.Contains(source),
            AssetBundleKind.Pet => numbers.Of(kind, name).Any(PetTypes.Contains),
            _ => true,
        };
}
