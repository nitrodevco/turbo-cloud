using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Database.Entities.Pets;
using Turbo.Gamedata.Pets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Assets.Publishing;

/// <summary>
/// The pets a publish sends, made known to the client and the server before it does:
/// <list type="bullet">
/// <item><c>renderer.petTypes</c>, the client's pet types by type id: a type's id is its place
/// in the list, and the place is its row's id (<c>pet_types</c>,
/// <see cref="PetLibraries"/>). Each row's place names its library, or nothing while the hotel
/// has no file for it - a pet that was removed leaves its place empty, so no other pet's type
/// moves. A place no row has stays as the list has it.</item>
/// <item><c>pet_breeds</c>: each palette a type's bundle can be drawn in that has no row yet -
/// not a master palette, nor one for a part alone (hair, a tail, a hat) - with its breed and
/// colour tag as the bundle has them. A row there is kept as the hotel set it.</item>
/// </list>
/// </summary>
internal sealed class PublishedPets(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    IGamedataVariableService variables,
    IPetBreedProvider breeds,
    PetLibraries libraries,
    ILogger<PublishedPets> logger
)
{
    public const string PET_TYPES_VARIABLE = "renderer.petTypes";

    private const string BODY_TAG = "body";

    /// <summary>What it did, in words for the job's log.</summary>
    public async Task<string> ApplyAsync(PlayerId player, CancellationToken ct)
    {
        // A publish may come before the libraries the hotel already had were given their types.
        await libraries.AdoptAsync(ct).ConfigureAwait(false);

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var withFile = (
            await dbCtx
                .AssetBundles.AsNoTracking()
                .Where(x => x.Kind == AssetBundleKind.Pet && x.Hash != null)
                .Select(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(store.IsValidName)
            .ToHashSet(AssetBundleNumbers.NAMES);
        var rows = await dbCtx
            .PetTypes.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Library })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var before = await PetLibraries.PublishedAsync(dbCtx, ct).ConfigureAwait(false);
        var types = Arrange(
            before,
            [
                .. rows.Select(x =>
                    (x.Id, withFile.TryGetValue(x.Library, out var name) ? name : null)
                ),
            ]
        );
        var changedTypes = !types.SequenceEqual(before, StringComparer.Ordinal);

        if (changedTypes)
            await variables
                .SaveAsync(PET_TYPES_VARIABLE, JsonSerializer.Serialize(types), player, ct)
                .ConfigureAwait(false);

        var added = await AddBreedsAsync(dbCtx, types, ct).ConfigureAwait(false);

        if (added > 0)
            await breeds.ReloadAsync(ct).ConfigureAwait(false);

        if (changedTypes || added > 0)
            logger.LogInformation(
                "Publishing pets: {Types} pet types ({Added} new), {Breeds} breeds added",
                Named(types),
                Named(types) - Named(before),
                added
            );

        return $"Pets: {Named(types)} types{(changedTypes ? $", {PET_TYPES_VARIABLE} changed" : "")}, {added} breeds added.";
    }

    /// <summary>How many pet types a list has: the places between Habbo's and the hotel's own name none.</summary>
    private static int Named(IReadOnlyList<string> types) => types.Count(x => x.Length > 0);

    /// <summary>
    /// The client's pet types from the hotel's list and the pet types' rows: the list as it is,
    /// grown to the rows' places, each row's place naming its library - or nothing, for a row
    /// whose library the hotel has no file of.
    /// </summary>
    /// <param name="rows">Each pet type's place, and its library when the hotel has its file.</param>
    internal static List<string> Arrange(
        IReadOnlyList<string> current,
        IReadOnlyList<(int Type, string? Library)> rows
    )
    {
        var types = current.ToList();

        foreach (var (type, library) in rows.Where(x => x.Type >= 0))
        {
            while (types.Count <= type)
                types.Add(string.Empty);

            types[type] = library ?? string.Empty;
        }

        return types;
    }

    /// <summary>The breed rows a type's bundle palettes give: <c>(palette, breed, colour tag)</c>.</summary>
    internal static List<(int Palette, int Breed, int ColorTag)> BreedsOf(JsonNode? asset)
    {
        var found = new List<(int, int, int)>();

        if (asset?["palettes"] is not JsonArray palettes)
            return found;

        foreach (var palette in palettes.OfType<JsonObject>())
        {
            if (
                palette["id"]?.GetValue<int>() is not { } id
                || palette["master"]?.GetValue<bool>() == true
            )
                continue;

            if (
                palette["tags"] is JsonArray tags
                && tags.Count > 0
                && !tags.Any(x => x?.GetValue<string>() == BODY_TAG)
            )
                continue;

            found.Add(
                (
                    id,
                    palette["breed"]?.GetValue<int>() ?? id,
                    palette["colorTag"]?.GetValue<int>() ?? -1
                )
            );
        }

        return found;
    }

    private async Task<int> AddBreedsAsync(
        TurboDbContext dbCtx,
        IReadOnlyList<string> types,
        CancellationToken ct
    )
    {
        var have = (
            await dbCtx
                .PetBreeds.AsNoTracking()
                .Select(x => new { x.TypeId, x.PaletteId })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Select(x => (x.TypeId, x.PaletteId))
            .ToHashSet();
        var palettes = new Dictionary<string, List<(int Palette, int Breed, int ColorTag)>>(
            StringComparer.Ordinal
        );
        var added = 0;

        for (var type = 0; type < types.Count; type++)
        {
            var name = types[type];

            if (name.Length == 0 || !store.IsValidName(name))
                continue;

            if (!palettes.TryGetValue(name, out var found))
                palettes[name] = found = await ReadBreedsAsync(name, ct).ConfigureAwait(false);

            foreach (var (palette, breed, colorTag) in found)
            {
                if (!have.Add((type, palette)))
                    continue;

                dbCtx.PetBreeds.Add(
                    new PetBreedEntity
                    {
                        TypeId = type,
                        PaletteId = palette,
                        BreedId = breed,
                        ColorTag = colorTag,
                    }
                );
                added++;
            }
        }

        if (added > 0)
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        return added;
    }

    /// <summary>A pet bundle's breeds; none when it has no file, or the file does not read.</summary>
    private async Task<List<(int, int, int)>> ReadBreedsAsync(string name, CancellationToken ct)
    {
        var path = store.FullPathOf(AssetBundleKind.Pet, name);

        if (!File.Exists(path))
            return [];

        try
        {
            var bundle = NitroBundle.Read(
                await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false)
            );

            return bundle.Files.TryGetValue($"{name}.json", out var json)
                ? BreedsOf(JsonNode.Parse(json))
                : [];
        }
        catch (Exception ex)
            when (ex
                    is InvalidDataException
                        or JsonException
                        or InvalidOperationException
                        or FormatException
            )
        {
            logger.LogWarning(ex, "The pet bundle {Name} gives no breeds: it does not read", name);

            return [];
        }
    }

    /// <summary>The names in the variable's value, each at its type's place, empty where it has none.</summary>
    internal static List<string> TypesOf(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return [];

        try
        {
            return JsonNode.Parse(stored) is JsonArray array
                ?
                [
                    .. array.Select(x =>
                        x is JsonValue value && value.TryGetValue<string>(out var name)
                            ? name
                            : string.Empty
                    ),
                ]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
