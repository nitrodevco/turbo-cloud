using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Pets;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Pets.Providers;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// A publish makes its pets known first: the client's pet types (<c>renderer.petTypes</c>) name
/// each pet type's library at the type's place (<c>pet_types</c>), keeping what the hotel's list
/// had at a place no type has, and each palette a bundle can be drawn in gets its
/// <c>pet_breeds</c> row.
/// </summary>
public sealed class PublishedPetsTests : IDisposable
{
    private readonly AssetPublishHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task A_publish_places_the_pet_bundles_in_the_client_types_and_adds_their_breeds()
    {
        await SetTypesAsync("""["dog","cat","croco"]""");
        // Habbo's: cat is its type 1, gnome its 3 and 4, frog its 2 (which the hotel has as croco).
        await _hotel.PutPetAsync("cat", Pet("cat"), [1], Ct);
        await _hotel.PutPetAsync("gnome", Pet("gnome"), [3, 4], Ct);
        await _hotel.PutPetAsync("frog", Pet("frog"), [2], Ct);
        // The hotel's own, with no type of Habbo's.
        await _hotel.PutPetAsync("dragondog", Pet("dragondog"), null, Ct);
        await KeepBreedAsync(
            new PetBreedEntity
            {
                TypeId = 1,
                PaletteId = 3,
                BreedId = 9,
                RarityLevel = 4,
                Sellable = false,
            }
        );

        var target = await _hotel.AddFolderTargetAsync(Ct);
        var dry = await _hotel.PublishAsync(target.Id, Ct, dryRun: true);

        dry.Log.Should().NotContain(x => x.StartsWith("Pets:"));
        (await TypesAsync()).Should().Equal("dog", "cat", "croco");

        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Log.Should().Contain(x => x.StartsWith("Pets: 7 types"));
        // The hotel's croco keeps type 2; frog and the hotel's own have places of the hotel's own,
        // and those between name no pet.
        (await TypesAsync())
            .Should()
            .Equal(["dog", "cat", "croco", "gnome", "gnome", .. Empty(5), "frog", "dragondog"]);

        var breeds = await BreedsAsync();

        // The master palette and the one for the hair alone are left out; breed and tag as the bundle has them.
        breeds
            .Where(x => x.TypeId == 3)
            .Select(x => (x.PaletteId, x.BreedId, x.ColorTag))
            .Should()
            .Equal((1, 2, 5), (3, 3, -1));
        breeds.Select(x => x.TypeId).Distinct().Order().Should().Equal(1, 3, 4, 100, 101);
        breeds.Should().NotContain(x => x.TypeId == 2 || x.TypeId == 0);

        // A row the hotel had is kept as it set it.
        breeds
            .Single(x => x.TypeId == 1 && x.PaletteId == 3)
            .Should()
            .Match<PetBreedEntity>(x => x.BreedId == 9 && x.RarityLevel == 4 && !x.Sellable);
        _hotel.Fakes.Log.Of(nameof(IPetBreedProvider.ReloadAsync)).Should().ContainSingle();

        // Nothing new the next time: the types are not saved again, nor breeds added.
        var again = await _hotel.PublishAsync(target.Id, Ct);

        again.Log.Should().Contain(x => x.StartsWith("Pets:") && x.Contains("0 breeds added"));
        _hotel.Fakes.Log.Of(nameof(IGamedataVariableService.SaveAsync)).Should().ContainSingle();
    }

    [Fact]
    public void A_pet_type_list_is_grown_to_the_places_the_types_have()
    {
        PublishedPets.Arrange(["dog"], [(2, "cat")]).Should().Equal("dog", "", "cat");
    }

    [Fact]
    public async Task A_removed_pet_leaves_its_place_empty_and_no_later_type_moves()
    {
        await _hotel.PutPetAsync("dog", Pet("dog"), [0], Ct);
        await _hotel.PutPetAsync("cat", Pet("cat"), [1], Ct);
        await _hotel.PutPetAsync("frog", Pet("frog"), [2], Ct);

        var target = await _hotel.AddFolderTargetAsync(Ct);

        await _hotel.PublishAsync(target.Id, Ct);
        (await TypesAsync()).Should().Equal("dog", "cat", "frog");

        await _hotel.DropBundleAsync("cat", Ct, AssetBundleKind.Pet);
        await _hotel.PublishAsync(target.Id, Ct);

        // A frog is type 2 still: every pet of that type, and its breeds, name it by that.
        (await TypesAsync()).Should().Equal("dog", "", "frog");

        // And a pet uploaded after takes a place of its own, not the one left empty.
        await _hotel.PutPetAsync("dragondog", Pet("dragondog"), null, Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        (await TypesAsync()).Should().Equal(["dog", "", "frog", .. Empty(3), "dragondog"]);
    }

    [Fact]
    public async Task A_pet_of_Habbos_whose_place_the_hotel_gave_its_own_takes_the_next_free_one()
    {
        // The hotel's own pet came first: the list it published before has it at place 0.
        await SetTypesAsync("""["dragondog"]""");
        await _hotel.PutPetAsync("dragondog", Pet("dragondog"), null, Ct);
        // A sync reads Habbo's whole list before it takes a file.
        await _hotel.Pets.ListHabboAsync([(0, "dog"), (1, "cat")], Ct);
        await _hotel.PutPetAsync("dog", Pet("dog"), [0], Ct);
        await _hotel.PutPetAsync("cat", Pet("cat"), [1], Ct);

        var target = await _hotel.AddFolderTargetAsync(Ct);

        await _hotel.PublishAsync(target.Id, Ct);

        // Habbo's dog gives way to a place of the hotel's own, so the cat keeps Habbo's.
        (await TypesAsync()).Should().Equal(["dragondog", "cat", .. Empty(2), "dog"]);

        // The next sync finds each by Habbo's place and moves nothing.
        await _hotel.Pets.ListHabboAsync([(0, "dog"), (1, "cat")], Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        (await TypesAsync()).Should().Equal(["dragondog", "cat", .. Empty(2), "dog"]);
    }

    /// <summary>A pet bundle whose palettes are a master, one for the body, one for the hair alone, and a plain one.</summary>
    private static byte[] Pet(string name) =>
        NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    [$"{name}.json"] = Encoding.UTF8.GetBytes(
                        """
                        {"type":"pet","palettes":[
                          {"id":0,"source":"p0","master":true,"tags":["body"]},
                          {"id":1,"source":"p1","tags":["body","head"],"breed":2,"colorTag":5},
                          {"id":2,"source":"p2","tags":["hair"],"breed":1},
                          {"id":3,"source":"p3"}
                        ]}
                        """
                    ),
                }
            )
            .Write();

    /// <summary>The places that name no pet, from this one to where the hotel's own start.</summary>
    private static IEnumerable<string> Empty(int from) =>
        Enumerable.Repeat(string.Empty, 100 - from);

    private async Task SetTypesAsync(string json)
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);

        dbCtx.GamedataVariables.Add(
            new GamedataVariableEntity { Key = PublishedPets.PET_TYPES_VARIABLE, Value = json }
        );
        await dbCtx.SaveChangesAsync(Ct);
    }

    private async Task<string[]> TypesAsync()
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);
        var value = await dbCtx
            .GamedataVariables.Where(x => x.Key == PublishedPets.PET_TYPES_VARIABLE)
            .Select(x => x.Value)
            .SingleAsync(Ct);

        return JsonSerializer.Deserialize<string[]>(value)!;
    }

    private async Task KeepBreedAsync(PetBreedEntity breed)
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);

        dbCtx.PetBreeds.Add(breed);
        await dbCtx.SaveChangesAsync(Ct);
    }

    private async Task<List<PetBreedEntity>> BreedsAsync()
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);

        return await dbCtx
            .PetBreeds.AsNoTracking()
            .OrderBy(x => x.TypeId)
            .ThenBy(x => x.PaletteId)
            .ToListAsync(Ct);
    }
}
