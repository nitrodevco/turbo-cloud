using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Admin.Content.Sections;
using Turbo.Database.Entities.Pets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Packs;

namespace Turbo.Admin.Content;

/// <summary>
/// What the pets section (<see cref="PetContentSection"/>) reads and writes: each pet of the
/// hotel's own with its name, its palettes and its lines.
/// </summary>
public sealed partial class AdminPetEditor
{
    /// <summary>The pet types drawn by one of <paramref name="libraries"/> or numbered one of <paramref name="ids"/>, Habbo's too.</summary>
    internal async Task<List<PetTypeEntity>> FindTypesAsync(
        IReadOnlyCollection<string> libraries,
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .PetTypes.AsNoTracking()
            .Where(x => libraries.Contains(x.Library) || ids.Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The hotel's own pets as a pack would hold them, each with its type's number: those drawn by
    /// one of <paramref name="libraries"/> or numbered one of <paramref name="ids"/>, and every one
    /// when both are null.
    /// </summary>
    internal async Task<List<(int Type, PetContentItem Item)>> HeldPetsAsync(
        IReadOnlyCollection<string>? libraries,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx.PetTypes.AsNoTracking().Where(x => x.HabboId == null);

        if (libraries is not null || ids is not null)
        {
            var named = libraries ?? [];
            var numbered = ids ?? [];

            query = query.Where(x => named.Contains(x.Library) || numbered.Contains(x.Id));
        }

        var types = await query.OrderBy(x => x.Library).ToListAsync(ct).ConfigureAwait(false);
        var numbers = types.Select(x => x.Id).ToList();
        var breedRows = (
            await dbCtx
                .PetBreeds.AsNoTracking()
                .Where(x => numbers.Contains(x.TypeId))
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToLookup(x => x.TypeId);
        var lines = (
            await dbCtx
                .PetSpeech.AsNoTracking()
                .Where(x => x.TypeId != null && numbers.Contains(x.TypeId.Value))
                .OrderBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToLookup(x => x.TypeId!.Value, x => x.Line);
        var names = await texts
            .GetValuesAsync(
                [
                    .. numbers.Select(GamedataTextKeys.PetType),
                    .. breedRows
                        .SelectMany(x => x)
                        .Select(x => GamedataTextKeys.PetBreed(x.TypeId, x.BreedId))
                        .Distinct(StringComparer.Ordinal),
                ],
                ct
            )
            .ConfigureAwait(false);

        return
        [
            .. types.Select(x =>
                (
                    x.Id,
                    new PetContentItem(
                        x.Library,
                        names.GetValueOrDefault(GamedataTextKeys.PetType(x.Id)),
                        [
                            .. breedRows[x.Id]
                                .Select(breed => new PetContentBreed(
                                    breed.PaletteId,
                                    breed.BreedId,
                                    names.GetValueOrDefault(
                                        GamedataTextKeys.PetBreed(x.Id, breed.BreedId)
                                    ),
                                    breed.RarityLevel,
                                    breed.Sellable,
                                    breed.Rare,
                                    breed.ColorTag
                                )),
                        ],
                        [.. lines[x.Id]]
                    )
                )
            ),
        ];
    }

    /// <summary>
    /// Makes each pet type what its item says: its palettes and its lines are the item's and no
    /// others, and so are the texts that name it and its breeds.
    /// </summary>
    internal async Task GivePetsAsync(
        IReadOnlyList<(int Type, PetContentItem Item)> pets,
        ContentActor actor,
        CancellationToken ct
    )
    {
        var types = pets.Select(x => x.Type).ToList();
        var named = new Dictionary<string, string?>(StringComparer.Ordinal);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        await using (dbCtx.ConfigureAwait(false))
        {
            var breedRows = (
                await dbCtx
                    .PetBreeds.Where(x => types.Contains(x.TypeId))
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToLookup(x => x.TypeId);
            var lines = (
                await dbCtx
                    .PetSpeech.Where(x => x.TypeId != null && types.Contains(x.TypeId.Value))
                    .OrderBy(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToLookup(x => x.TypeId!.Value);

            foreach (var (type, item) in pets)
            {
                named[GamedataTextKeys.PetType(type)] = item.Name;

                // A breed it no longer has is named no more.
                foreach (var breed in breedRows[type])
                    named[GamedataTextKeys.PetBreed(type, breed.BreedId)] = null;

                var held = breedRows[type].ToDictionary(x => x.PaletteId);

                foreach (var breed in item.Breeds!.Value)
                {
                    named[GamedataTextKeys.PetBreed(type, breed.Breed!.Value)] = breed.Name;

                    if (!held.Remove(breed.Palette!.Value, out var row))
                    {
                        row = new PetBreedEntity
                        {
                            TypeId = type,
                            PaletteId = breed.Palette.Value,
                            BreedId = breed.Breed.Value,
                        };
                        dbCtx.PetBreeds.Add(row);
                    }

                    row.BreedId = breed.Breed.Value;
                    row.RarityLevel = breed.Rarity!.Value;
                    row.Sellable = breed.Sellable!.Value;
                    row.Rare = breed.Rare!.Value;
                    row.ColorTag = breed.ColorTag!.Value;
                }

                dbCtx.PetBreeds.RemoveRange(held.Values);

                if (lines[type].Select(x => x.Line).SequenceEqual(item.Speech!.Value))
                    continue;

                dbCtx.PetSpeech.RemoveRange(lines[type]);
                dbCtx.PetSpeech.AddRange(
                    item.Speech.Value.Select(x => new PetSpeechEntity { TypeId = type, Line = x })
                );
            }

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        await texts
            .SetAsync(
                named,
                $"The names of {pets.Count} pets from the pack {actor.PackKey}",
                actor.Player.Value > 0 ? actor.Player : null,
                ct
            )
            .ConfigureAwait(false);
        await breeds.ReloadAsync(ct).ConfigureAwait(false);
        await speech.ReloadAsync(ct).ConfigureAwait(false);
    }
}
