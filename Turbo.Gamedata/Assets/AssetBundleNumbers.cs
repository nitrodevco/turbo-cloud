using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// The numbers that load a bundle, by the rows that hold them: an effect library's effect
/// (<c>avatar_effects</c>) and a pet library's types (<c>pet_types</c>). A bundle of another kind
/// has none: a furniture is found by its name, and a clothing library by its parts.
/// </summary>
internal sealed class AssetBundleNumbers
{
    /// <summary>
    /// A library's name as the database tells names apart: its collation ignores case, and a
    /// name is ASCII (<see cref="AssetBundleStore.IsValidName(AssetBundleKind, string)"/>).
    /// </summary>
    public static readonly StringComparer NAMES = StringComparer.OrdinalIgnoreCase;

    private readonly ILookup<string, int> _effects;
    private readonly ILookup<string, int> _petTypes;

    private AssetBundleNumbers(ILookup<string, int> effects, ILookup<string, int> petTypes)
    {
        _effects = effects;
        _petTypes = petTypes;
    }

    /// <summary>
    /// The numbers of the bundles of <paramref name="kind"/>, or of every kind when null; of
    /// only the named ones when <paramref name="names"/> is given.
    /// </summary>
    public static async Task<AssetBundleNumbers> LoadAsync(
        TurboDbContext dbCtx,
        AssetBundleKind? kind,
        CancellationToken ct,
        IReadOnlyCollection<string>? names = null
    )
    {
        var effects = kind is null or AssetBundleKind.Effect
            ? await dbCtx
                .AvatarEffects.AsNoTracking()
                .Where(x => names == null || names.Contains(x.Library))
                .OrderBy(x => x.Id)
                .Select(x => new Numbered(x.Library, x.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false)
            : [];
        var petTypes = kind is null or AssetBundleKind.Pet
            ? await dbCtx
                .PetTypes.AsNoTracking()
                .Where(x => names == null || names.Contains(x.Library))
                .OrderBy(x => x.Id)
                .Select(x => new Numbered(x.Library, x.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false)
            : [];

        return new AssetBundleNumbers(
            effects.ToLookup(x => x.Library, x => x.Number, NAMES),
            petTypes.ToLookup(x => x.Library, x => x.Number, NAMES)
        );
    }

    /// <summary>The numbers that load the bundle, ascending; none for a kind that has none.</summary>
    public ImmutableArray<int> Of(AssetBundleKind kind, string name) =>
        kind switch
        {
            AssetBundleKind.Effect => [.. _effects[name]],
            AssetBundleKind.Pet => [.. _petTypes[name]],
            _ => [],
        };

    /// <summary>Every bundle's numbers as text, the same while none of them changed.</summary>
    public string Text =>
        string.Join(
            '\n',
            new[] { _effects, _petTypes }.Select(x =>
                string.Join(',', x.Select(y => $"{y.Key}={string.Join('+', y)}"))
            )
        );

    /// <summary>Every number the bundles of the kind have between them.</summary>
    public HashSet<int> OfAll(AssetBundleKind kind, IEnumerable<string> names) =>
        [.. names.SelectMany(x => Of(kind, x))];

    private sealed record Numbered(string Library, int Number);
}
