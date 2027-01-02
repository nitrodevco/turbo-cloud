using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Admin.Content;
using Turbo.Admin.Content.Sections;
using Turbo.Database.Entities.Pets;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Texts;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Pets.Providers;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;

namespace Turbo.Tests.Packs;

/// <summary>
/// A pet of a pack's own (<c>docs/packs.md</c>, <i>Effects and pets</i>), over the real installer
/// and the panel's pet editor: its name, palettes and lines are saved under the number the hotel
/// gave its bundle, and a newer pack's take their place.
/// </summary>
public sealed class PetContentTests : IDisposable
{
    private const int DRAGONFLY = 103;

    private const string PET = """
        [{ "library": "dragonfly", "name": "Dragonfly",
           "breeds": [
             { "palette": 1, "breed": 1, "name": "Blue" },
             { "palette": 2, "breed": 2, "name": "Red", "rarity": 3, "sellable": false } ],
           "speech": ["Bzzz!", "Bzz?"] }]
        """;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly PetBreedProvider _breeds;
    private readonly PackHarness _packs;

    public PetContentTests()
    {
        var config = Options.Create(new GamedataConfig());

        _breeds = new PetBreedProvider(_db, NullLogger<IPetBreedProvider>.Instance);
        _packs = new PackHarness(
            _db,
            new PetContentSection(
                new AdminPetEditor(
                    _db,
                    _breeds,
                    new PetSpeechProvider(_db, NullLogger<IPetSpeechProvider>.Instance),
                    new GamedataTextService(
                        _db,
                        config,
                        _fakes.Create<IGamedataFileService>(),
                        new GamedataWriteLock(),
                        TimeProvider.System,
                        new HotelTextProvider(_db, config, TimeProvider.System),
                        NullLogger<GamedataTextService>.Instance
                    )
                )
            )
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task A_pet_waits_for_its_bundle_and_is_named_and_bred_under_the_hotels_number()
    {
        (await InstallAsync("1.0.0", PET))
            .Report!.Sections.Single()
            .Items.Single()
            .Missing.Should()
            .Equal(ContentNames.Pet("dragonfly"));

        _db.Insert(new PetTypeEntity { Id = DRAGONFLY, Library = "dragonfly" });
        PackHarness.Outcomes(await InstallAsync("1.0.1", PET)).Should().Equal(("dragonfly", Given));

        // What pets in rooms and the catalog use is read again at once.
        _breeds.GetPalettes(DRAGONFLY).Select(x => x.PaletteId).Should().BeEquivalentTo([1, 2]);
        (await TextsAsync())
            .Should()
            .BeEquivalentTo([
                (GamedataTextKeys.PetType(DRAGONFLY), "Dragonfly"),
                (GamedataTextKeys.PetBreed(DRAGONFLY, 1), "Blue"),
                (GamedataTextKeys.PetBreed(DRAGONFLY, 2), "Red"),
            ]);
        (await LinesAsync()).Should().Equal("Bzzz!", "Bzz?");
        PackHarness
            .Outcomes(await InstallAsync("1.0.2", PET))
            .Should()
            .Equal(("dragonfly", Unchanged));
    }

    [Fact]
    public async Task A_newer_packs_palettes_names_and_lines_take_the_place_of_the_ones_it_gave()
    {
        _db.Insert(new PetTypeEntity { Id = DRAGONFLY, Library = "dragonfly" });
        await InstallAsync("1.0.0", PET);

        PackHarness
            .Outcomes(
                await InstallAsync(
                    "1.1.0",
                    """
                    [{ "library": "dragonfly", "name": "Firefly",
                       "breeds": [{ "palette": 1, "breed": 1, "name": "Blue" }], "speech": ["Glow!"] }]
                    """
                )
            )
            .Should()
            .Equal(("dragonfly", Updated));

        _breeds.GetPalettes(DRAGONFLY).Should().ContainSingle().Which.PaletteId.Should().Be(1);
        (await TextsAsync())
            .Should()
            .BeEquivalentTo([
                (GamedataTextKeys.PetType(DRAGONFLY), "Firefly"),
                (GamedataTextKeys.PetBreed(DRAGONFLY, 1), "Blue"),
            ]);
        (await LinesAsync()).Should().Equal("Glow!");
    }

    private Task<PackResult> InstallAsync(string version, string pets) =>
        _packs.InstallAsync(
            PackHarness.Zip(
                PackHarness.KEY,
                version,
                ($"content/{PetContentSection.NAME}.json", Encoding.UTF8.GetBytes(pets))
            )
        );

    private async Task<(string Key, string Value)[]> TextsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return
        [
            .. (await db.GamedataTexts.AsNoTracking().ToListAsync(Ct)).Select(x =>
                (x.Key, x.Value)
            ),
        ];
    }

    private async Task<string[]> LinesAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .PetSpeech.AsNoTracking()
            .Where(x => x.TypeId == DRAGONFLY)
            .OrderBy(x => x.Id)
            .Select(x => x.Line)
            .ToArrayAsync(Ct);
    }
}
