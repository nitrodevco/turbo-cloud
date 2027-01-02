using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Texts;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Tests.Assets;
using Turbo.Tests.Gamedata;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;

namespace Turbo.Tests.Packs;

/// <summary>
/// Clothing and effects in a pack (<c>docs/packs.md</c>, <i>Clothing</i>), over the real
/// installer, ledger, bundle service and figure data: a bundle's parts and the pieces made of
/// them take numbers of the hotel's own, which a newer pack keeps.
/// </summary>
public sealed class ClothingContentTests
{
    private const string JACKET = "shirt_u_neon";
    private const string SLEEVES = "sleeves_u_neon";

    private const string PIECE = """
        { "key": "neon-shirt", "type": "ch", "access": "owned",
          "parts": [
            { "bundle": "shirt_u_neon", "type": "ch", "number": 77, "layer": 0, "colour": 1 },
            { "bundle": "shirt_u_neon", "type": "ls", "number": 77, "layer": 0, "colour": 1 } ] }
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_bundle_with_Habbos_numbers_gets_the_hotels_own_and_its_piece_is_drawn_from_them()
    {
        using var hotel = await Hotel.OpenAsync();

        await hotel.Figures.HabboShipsAsync("shirt_U_habbo", ("ch", 77), ("ls", 77));

        var first = await hotel.InstallAsync("1.0.0", Clothing(PIECE), Shirt());

        Outcomes(first, PackBundles.SECTION).Should().Equal(("clothing/" + JACKET, Given));
        Outcomes(first, ClothingContentSection.NAME).Should().Equal(("neon-shirt", Given));

        var piece = await hotel.PieceAsync("neon-shirt");

        piece.Id.Should().BeInRange(20_000, 99_998);
        piece.Sellable.Should().BeTrue("only who was given it may wear it");
        piece
            .Parts!.Select(x => (x.Part!.Type, x.Part.Number, x.Part.FileId))
            .Should()
            .Equal(("ch", 20_000, 77), ("ls", 20_000, 77));

        var map = await hotel.MapAsync();

        map[JACKET].Should().BeEquivalentTo(["ch 20000", "ls 20000"]);
        map["shirt_U_habbo"].Should().BeEquivalentTo(["ch 77", "ls 77"]);
    }

    [Fact]
    public async Task A_newer_pack_changes_the_piece_and_keeps_its_number()
    {
        using var hotel = await Hotel.OpenAsync();

        await hotel.InstallAsync("1.0.0", Clothing(PIECE), Shirt());

        var number = (await hotel.PieceAsync("neon-shirt")).Id;

        // The same pack again is the same pieces.
        var again = await hotel.InstallAsync("1.0.1", Clothing(PIECE), Shirt());

        Outcomes(again, PackBundles.SECTION).Should().Equal(("clothing/" + JACKET, Unchanged));
        Outcomes(again, ClothingContentSection.NAME).Should().Equal(("neon-shirt", Unchanged));

        // A bundle drawn anew with another part before the two, and a piece for everyone.
        var newer = await hotel.InstallAsync(
            "1.1.0",
            Clothing(PIECE.Replace("\"owned\"", "\"everyone\"", StringComparison.Ordinal)),
            Bundle(JACKET, ("ch", 1), ("ch", 77), ("ls", 77))
        );

        Outcomes(newer, PackBundles.SECTION).Should().Equal(("clothing/" + JACKET, Updated));
        Outcomes(newer, ClothingContentSection.NAME).Should().Equal(("neon-shirt", Updated));

        var piece = await hotel.PieceAsync("neon-shirt");

        // An outfit saved with the piece is the same outfit.
        piece.Id.Should().Be(number);
        piece.Sellable.Should().BeFalse();
        piece.Parts!.Select(x => x.Part!.Number).Should().Equal(20_000, 20_000);
    }

    [Fact]
    public async Task Two_packs_that_number_their_parts_alike_can_be_worn_together()
    {
        using var hotel = await Hotel.OpenAsync();

        await hotel.InstallAsync("1.0.0", Clothing(PIECE), Shirt());
        await hotel.Packs.InstallAsync(
            PackHarness.Zip(
                "other",
                "1.0.0",
                Clothing(
                    PIECE
                        .Replace("neon-shirt", "green-shirt", StringComparison.Ordinal)
                        .Replace(JACKET, "shirt_u_green", StringComparison.Ordinal)
                ),
                Bundle("shirt_u_green", ("ch", 77), ("ls", 77))
            )
        );

        var neon = await hotel.PieceAsync("neon-shirt");
        var green = await hotel.PieceAsync("green-shirt");

        green.Id.Should().NotBe(neon.Id);
        green
            .Parts!.Select(x => x.Part!.Number)
            .Should()
            .NotIntersectWith(neon.Parts!.Select(x => x.Part!.Number));
    }

    [Fact]
    public async Task A_piece_is_drawn_from_two_bundles_and_Habbos_parts()
    {
        using var hotel = await Hotel.OpenAsync();

        await hotel.Figures.HabboShipsAsync("shirt_U_habbo", ("ch", 210), ("ls", 210));
        await hotel.InstallAsync(
            "1.0.0",
            Clothing(
                """
                { "key": "patchwork", "type": "ch",
                  "parts": [
                    { "bundle": "shirt_u_neon", "type": "ch", "number": 77, "layer": 0, "colour": 1 },
                    { "bundle": "sleeves_u_neon", "type": "rs", "number": 77, "layer": 0, "colour": 1 },
                    { "habbo": 210, "type": "ls", "layer": 0, "colour": 0 } ] }
                """
            ),
            Shirt(),
            Bundle(SLEEVES, ("rs", 77))
        );

        (await hotel.PieceAsync("patchwork"))
            .Parts!.Select(x => (x.Part!.Type, x.Part.Library?.ToLowerInvariant()))
            .Should()
            .Equal(("ch", JACKET), ("rs", SLEEVES), ("ls", "shirt_u_habbo"));
    }

    [Fact]
    public async Task A_piece_waits_for_its_bundle_and_is_made_as_staff_import_it()
    {
        using var hotel = await Hotel.OpenAsync();

        var installed = await hotel.InstallAsync("1.0.0", Clothing(PIECE));
        var waiting = installed
            .Report!.Sections.Single(x => x.Section == ClothingContentSection.NAME)
            .Items.Single();

        waiting.Outcome.Should().Be(Waiting);
        waiting
            .Missing.Should()
            .Equal(
                ContentNames.ClothingPart(JACKET, "ch", 77),
                ContentNames.ClothingPart(JACKET, "ls", 77)
            );

        await hotel.Packs.InstallAsync(PackHarness.Zip("bundles", "1.0.0", Shirt()));

        (await hotel.PieceAsync("neon-shirt")).Parts.Should().HaveCount(2);
        (await hotel.Packs.Packs.FindAsync(PackHarness.KEY, Ct))!
            .Value.Ledger.Sections.Single(x => x.Section == ClothingContentSection.NAME)
            .Items.Single()
            .Outcome.Should()
            .Be(Given);
    }

    [Fact]
    public async Task A_staff_edit_is_shown_and_the_pack_wins_unless_staff_keep_theirs()
    {
        using var hotel = await Hotel.OpenAsync();

        await hotel.InstallAsync("1.0.0", Clothing(PIECE), Shirt());
        await hotel.ChangeAsync("neon-shirt", x => x.Gender = "F");

        var pack = PackHarness.Zip(
            PackHarness.KEY,
            "1.1.0",
            Clothing(
                PIECE.Replace(
                    "\"access\"",
                    "\"gender\": \"M\", \"access\"",
                    StringComparison.Ordinal
                )
            ),
            Shirt()
        );
        var conflict = (await hotel.Packs.PlanAsync(pack))
            .Report!.Sections.Single(x => x.Section == ClothingContentSection.NAME)
            .Items.Single();

        conflict.Conflict.Should().Be(PackConflict.StaffChanged);
        (await hotel.PieceAsync("neon-shirt")).Gender.Should().Be("F", "a plan saves nothing");

        await hotel.Packs.InstallAsync(
            pack,
            PackHarness.Choose(ClothingContentSection.NAME, ("neon-shirt", false))
        );
        (await hotel.PieceAsync("neon-shirt")).Gender.Should().Be("F");

        await hotel.Packs.InstallAsync(pack);
        (await hotel.PieceAsync("neon-shirt")).Gender.Should().Be("M");
    }

    [Fact]
    public async Task A_piece_a_newer_pack_no_longer_has_stays_whatever_the_install_is_asked()
    {
        using var hotel = await Hotel.OpenAsync();

        var other = PIECE.Replace("neon-shirt", "other-shirt", StringComparison.Ordinal);

        await hotel.InstallAsync("1.0.0", Clothing(PIECE, other), Shirt());

        foreach (var prune in new[] { false, true })
        {
            var newer = await hotel.Packs.InstallAsync(
                PackHarness.Zip(PackHarness.KEY, "1.1.0", Clothing(other), Shirt()),
                new PackInstallOptions(PackHarness.STAFF) { Prune = prune }
            );

            newer
                .Report!.Sections.Single(x => x.Section == ClothingContentSection.NAME)
                .Items.Single(x => x.Key == "neon-shirt")
                .Reason.Should()
                .Be("The pack no longer has it. Players may be wearing it.");
        }

        (await hotel.PieceAsync("neon-shirt")).Parts.Should().HaveCount(2);
    }

    [Fact]
    public async Task What_a_hotel_packages_another_wears_under_its_own_numbers()
    {
        using var hotel = await Hotel.OpenAsync();
        using var other = await Hotel.OpenAsync();

        await hotel.InstallAsync("1.0.0", Clothing(PIECE), Shirt());
        // The other hotel has given the first numbers of its own away.
        await other.InstallAsync(
            "1.0.0",
            Clothing(
                PIECE
                    .Replace("neon-shirt", "first", StringComparison.Ordinal)
                    .Replace(JACKET, "shirt_u_first", StringComparison.Ordinal)
            ),
            Bundle("shirt_u_first", ("ch", 77), ("ls", 77))
        );

        var files = await hotel.Packs.ExportAsync(
            new ContentSelection(PackBundles.SECTION, null),
            new ContentSelection(ClothingContentSection.NAME, null)
        );

        await other.Packs.InstallAsync(
            PackHarness.Zip("exported", "1.0.0", [.. files.Select(x => (x.Key, x.Value))])
        );

        var here = await hotel.PieceAsync("neon-shirt");
        var there = await other.PieceAsync("neon-shirt");

        there.Id.Should().NotBe(here.Id);
        there.Parts!.Select(x => x.Part!.Library!.ToLowerInvariant()).Should().AllBe(JACKET);

        // The outfit a pack holds is the same piece on each.
        var packed = (await hotel.NumbersAsync()).ToPack().Figure($"ch-{here.Id}-92");

        packed.Should().Be("ch-{neon-shirt}-92");
        (await other.NumbersAsync()).ToHotel().Figure(packed).Should().Be($"ch-{there.Id}-92");
    }

    [Fact]
    public async Task A_piece_and_an_effect_bring_the_bundles_that_draw_them_to_a_new_pack()
    {
        using var hotel = await Hotel.OpenAsync();

        await hotel.InstallAsync(
            "1.0.0",
            Clothing(PIECE),
            Shirt(),
            ("content/bundles/effects/NeonGlow.nitro", EffectBundles.Effect("NeonGlow", 7)),
            Json("effects", """{ "library": "NeonGlow", "name": "Neon glow" }""")
        );

        var piece = await hotel.Packs.DraftAsync(ClothingContentSection.NAME, "neon-shirt");
        var effect = await hotel.Packs.DraftAsync(EffectContentSection.NAME, "NeonGlow");

        piece.Rows.Should().Equal($"bundles clothing/{JACKET}", "clothing neon-shirt");
        piece.Named.Should().BeEmpty();
        effect.Rows.Should().Equal("bundles effects/NeonGlow", "effects NeonGlow");
        effect.Named.Should().BeEmpty();
    }

    [Fact]
    public async Task An_effect_is_numbered_here_and_called_what_its_pack_says()
    {
        using var hotel = await Hotel.OpenAsync();

        var files = new[]
        {
            ("content/bundles/effects/NeonGlow.nitro", EffectBundles.Effect("NeonGlow", 7)),
            Json(
                "effects",
                """{ "library": "NeonGlow", "name": "Neon glow", "description": "It glows.", "duration": 60 }"""
            ),
        };
        var installed = await hotel.InstallAsync("1.0.0", files);

        Outcomes(installed, EffectContentSection.NAME).Should().Equal(("NeonGlow", Given));

        await using (var db = await hotel.Figures.Db.CreateDbContextAsync(Ct))
        {
            var effect = await db
                .AvatarEffects.AsNoTracking()
                .SingleAsync(x => x.HabboId == null, Ct);

            effect.Id.Should().BeInRange(500, 9_999);
            effect.DurationSeconds.Should().Be(60);
            (await db.GamedataTexts.AsNoTracking().ToDictionaryAsync(x => x.Key, x => x.Value, Ct))
                .Should()
                .Contain(GamedataTextKeys.Effect(effect.Id), "Neon glow")
                .And.Contain(GamedataTextKeys.EffectDescription(effect.Id), "It glows.");
            (await hotel.NumbersAsync())
                .ToPack()
                .Token(
                    ContentNumberKind.Effect,
                    effect.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                )
                .Should()
                .Be("{neonglow}");
        }

        Outcomes(await hotel.InstallAsync("1.0.1", files), EffectContentSection.NAME)
            .Should()
            .Equal(("NeonGlow", Unchanged));
    }

    private static (string Name, byte[] Data) Clothing(params string[] pieces) =>
        Json(ClothingContentSection.NAME, pieces);

    private static (string Name, byte[] Data) Json(string section, params string[] items) =>
        ($"content/{section}.json", Encoding.UTF8.GetBytes($"[{string.Join(",", items)}]"));

    private static (string Name, byte[] Data) Shirt() => Bundle(JACKET, ("ch", 77), ("ls", 77));

    private static (string Name, byte[] Data) Bundle(
        string name,
        params (string Type, int Number)[] parts
    ) => ($"content/bundles/clothing/{name}.nitro", FigureHotel.Library(name, parts));

    private static (string Key, PackOutcome Outcome)[] Outcomes(
        PackResult result,
        string section
    ) =>
        [
            .. result
                .Report!.Sections.Single(x => x.Section == section)
                .Items.Select(x => (x.Key, x.Outcome)),
        ];

    /// <summary>A hotel with Habbo's shirts, its bundle service and figure data the real ones, that installs packs of clothing and effects.</summary>
    private sealed class Hotel : IDisposable
    {
        private Hotel()
        {
            var retry = new Retry();
            var config = Options.Create(new GamedataConfig());

            Figures = new FigureHotel(retry);

            var clothing = new GamedataClothingService(
                Figures.Db,
                Figures.Folder.Store,
                Figures.Figures,
                Figures.Fakes.Create<IGamedataFurnitureService>(),
                NullLogger<GamedataClothingService>.Instance
            );
            var texts = new GamedataTextService(
                Figures.Db,
                config,
                Figures.Files,
                Figures.Writes,
                TimeProvider.System,
                new HotelTextProvider(Figures.Db, config, TimeProvider.System),
                NullLogger<GamedataTextService>.Instance
            );

            Packs = new PackHarness(
                Figures.Db,
                new AssetBundleContentSection(Figures.Assets, Figures.Folder.Store),
                new ClothingContentSection(clothing),
                new EffectContentSection(Figures.Folder.EffectLibraries, texts)
            );
            retry.Packs = Packs.Installer;
        }

        public FigureHotel Figures { get; }

        public PackHarness Packs { get; }

        public static async Task<Hotel> OpenAsync()
        {
            var hotel = new Hotel();

            await hotel.Figures.Figures.ImportAsync(
                hotel.Figures.Version(1, string.Empty),
                PackHarness.STAFF,
                Ct
            );

            return hotel;
        }

        public void Dispose()
        {
            Packs.Dispose();
            Figures.Dispose();
        }

        public Task<PackResult> InstallAsync(
            string version,
            params (string Name, byte[] Data)[] files
        ) => Packs.InstallAsync(PackHarness.Zip(PackHarness.KEY, version, files));

        public Task<ContentNumbers> NumbersAsync() =>
            new ContentNumberReader(Figures.Db).ReadAsync(Ct);

        /// <summary>A piece by its name, with its parts in their order.</summary>
        public async Task<FigureSetEntity> PieceAsync(string name)
        {
            await using var db = await Figures.Db.CreateDbContextAsync(Ct);
            var piece = await db
                .FigureSets.AsNoTracking()
                .Include(x => x.Parts!)
                    .ThenInclude(x => x.Part)
                .SingleAsync(x => x.Name == name, Ct);

            piece.Parts = [.. piece.Parts!.OrderBy(x => x.Position).ThenBy(x => x.Id)];

            return piece;
        }

        /// <summary>Staff change a piece in the clothing editor.</summary>
        public async Task ChangeAsync(string name, Action<FigureSetEntity> change)
        {
            await using var db = await Figures.Db.CreateDbContextAsync(Ct);

            change(await db.FigureSets.SingleAsync(x => x.Name == name, Ct));
            await db.SaveChangesAsync(Ct);
        }

        /// <summary>The parts of each library in the figure map the client is sent.</summary>
        public async Task<Dictionary<string, List<string>>> MapAsync()
        {
            var file = await Figures.Files.GetCurrentAsync(GamedataFiles.FIGURE_MAP, Ct);

            return JsonNode.Parse(GamedataBytes.Decompress(file.Gzipped))!["libraries"]!
                .AsArray()
                .ToDictionary(
                    x => x!["id"]!.GetValue<string>(),
                    x =>
                        x!["parts"]!
                            .AsArray()
                            .Select(p =>
                                $"{p!["type"]!.GetValue<string>()} {p["id"]!.GetValue<int>()}"
                            )
                            .ToList()
                );
        }

        /// <summary>The installer, which stands on the services that tell it what arrives.</summary>
        private sealed class Retry : IPackRetry
        {
            public IPackRetry? Packs { get; set; }

            public Task ArrivedAsync(IReadOnlyCollection<string> arrived, CancellationToken ct) =>
                Packs?.ArrivedAsync(arrived, ct) ?? Task.CompletedTask;
        }
    }
}
