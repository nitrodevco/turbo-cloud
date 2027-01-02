using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Content.Sections;
using Turbo.Admin.Media;
using Turbo.Assets.Nitro;
using Turbo.Catalog.Editing;
using Turbo.Catalog.Providers;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Pets;
using Turbo.Database.Extensions;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;
using Turbo.Tests.Assets;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Furniture and the bundles it is drawn from in a pack (<c>docs/packs.md</c>), over the real
/// installer, ledger, furni library and bundle service: a pack's definitions are made as one
/// change set and its <c>.nitro</c> files kept as uploads are, an install of the same pack
/// changes nothing, a newer version changes what the hotel has of it, and Habbo's furni and
/// libraries are never a pack's.
/// </summary>
public sealed class FurnitureContentTests
{
    private const string KEY = "furni-pack";
    private const string FURNITURE = "content/furniture.json";

    private const string PACK = """
        [
          { "classname": "pack_throne", "name": "Throne", "description": "Sit like a king.", "xdim": 1, "ydim": 1, "cansiton": true, "height": 1.1, "extradata": { "staff": { "note": "royal" } } },
          { "type": "wall", "classname": "pack_poster", "name": "Poster" }
        ]
        """;

    private static readonly PlayerId STAFF = new(7);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_packs_furni_and_bundles_are_made_once_and_the_same_pack_again_changes_nothing()
    {
        using var hotel = new Hotel();

        var first = await hotel.InstallAsync("1.0.0", Furniture(PACK), Bundle("pack_throne"));

        Outcomes(first, PackBundles.SECTION).Should().Equal(("furniture/pack_throne", Given));
        Outcomes(first, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_throne", Given), ("wall:pack_poster", Given));

        var definitions = await hotel.DefinitionsAsync();
        var throne = definitions["pack_throne"];

        (throne.ProductType, throne.PublicName, throne.CanSit, throne.StackHeight)
            .Should()
            .Be((ProductType.Floor, "Throne", true, 1.1));
        // The hotel's own numbers, floor and wall counted apart.
        (throne.SpriteId, definitions["pack_poster"].SpriteId).Should().Be((50_000, 50_000));
        throne.Logic.Should().Be("default_floor");
        throne.ExtraData.Should().Be("""{"staff":{"note":"royal"}}""");
        (definitions["pack_poster"].ProductType, definitions["pack_poster"].Logic)
            .Should()
            .Be((ProductType.Wall, "default_wall"));

        var bundle = (await hotel.BundlesAsync()).Should().ContainSingle().Subject;

        (bundle.Kind, bundle.Name, bundle.Source)
            .Should()
            .Be((AssetBundleKind.Furniture, "pack_throne", AssetBundleSource.Upload));
        // Kept as the pack has it, so the hash the hotel keeps of it is the pack file's.
        hotel.FileOf("pack_throne").Should().Equal(Nitro("pack_throne"));
        (await hotel.HistoryAsync()).Should().Equal("2 furniture from the pack furni-pack");

        var second = await hotel.InstallAsync("1.0.1", Furniture(PACK), Bundle("pack_throne"));

        Outcomes(second, PackBundles.SECTION).Should().Equal(("furniture/pack_throne", Unchanged));
        Outcomes(second, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_throne", Unchanged), ("wall:pack_poster", Unchanged));
        (await hotel.HistoryAsync()).Should().ContainSingle();
    }

    /// <summary>
    /// The number the client knows a furni by is given once: a newer pack keeps it, and a furni
    /// it adds gets the next one. A pack that names a number is refused, as two packs could
    /// name the same.
    /// </summary>
    [Fact]
    public async Task A_packs_furni_keep_the_number_the_hotel_gave_them_and_a_pack_names_none()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Furniture("""[{ "classname": "pack_throne" }]"""));
        var newer = await hotel.InstallAsync(
            "1.1.0",
            Furniture(
                """
                [
                  { "classname": "pack_lamp" },
                  { "classname": "pack_throne", "name": "Golden throne" },
                  { "classname": "pack_rug", "id": 41 }
                ]
                """
            )
        );

        Outcomes(newer, FurnitureContentSection.NAME)
            .Should()
            .BeEquivalentTo([("floor:pack_lamp", Given), ("floor:pack_throne", Updated)]);
        SectionOf(newer, FurnitureContentSection.NAME)
            .Faults.Should()
            .ContainSingle()
            .Which.Why.Should()
            .Contain("numbers");

        (await hotel.DefinitionsAsync())
            .Select(x => (x.Key, x.Value.SpriteId))
            .Should()
            .BeEquivalentTo([("pack_throne", 50_000), ("pack_lamp", 50_001)]);
    }

    [Fact]
    public async Task A_newer_pack_changes_what_it_gave_and_leaves_what_staff_changed_when_they_say_so()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Furniture(PACK), Bundle("pack_throne"));
        await hotel.ChangeAsync("pack_poster", x => x.PublicName = "Staff's poster");

        var newer = await hotel.InstallAsync(
            "1.1.0",
            [
                Furniture(
                    """
                    [
                      { "classname": "pack_throne", "name": "Golden throne", "xdim": 2 },
                      { "type": "wall", "classname": "pack_poster", "name": "Pack's poster" }
                    ]
                    """
                ),
                Bundle("pack_throne", visualization: "furniture_animated"),
            ],
            KEY,
            PackHarness.Choose(FurnitureContentSection.NAME, ("wall:pack_poster", false))
        );

        Outcomes(newer, PackBundles.SECTION).Should().Equal(("furniture/pack_throne", Updated));
        Outcomes(newer, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_throne", Updated), ("wall:pack_poster", Kept));

        var definitions = await hotel.DefinitionsAsync();
        var throne = definitions["pack_throne"];

        // What the newer item leaves out is a plain definition's again.
        (throne.PublicName, throne.Width, throne.CanSit, throne.Description, throne.ExtraData)
            .Should()
            .Be(("Golden throne", 2, false, null, null));
        definitions["pack_poster"].PublicName.Should().Be("Staff's poster");
        hotel.FileOf("pack_throne").Should().Equal(Nitro("pack_throne", "furniture_animated"));

        // The next install, left to itself, makes the hotel's poster the pack's again.
        var replaced = await hotel.RetryAsync(new PackInstallOptions(STAFF));

        Outcomes(replaced, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_throne", Unchanged), ("wall:pack_poster", Updated));
        (await hotel.DefinitionsAsync())["pack_poster"].PublicName.Should().Be("Pack's poster");
    }

    [Fact]
    public async Task Habbos_furni_and_Habbos_libraries_are_never_written_over()
    {
        using var hotel = new Hotel();

        // Habbo's chair, as a release brought it: its record, its definition and its library.
        hotel.HabboHas("chair", "Habbo's chair");
        // A furni Habbo has that the hotel deleted: still Habbo's name.
        hotel.HabboHas("gone_chair", definition: false);

        var pack = new[]
        {
            Furniture(
                """
                [
                  { "classname": "chair", "name": "The pack's chair" },
                  { "classname": "gone_chair", "name": "The pack's too" },
                  { "type": "wall", "classname": "chair", "name": "A wall furni of the same name" }
                ]
                """
            ),
            Bundle("chair", visualization: "furniture_animated"),
        };

        var first = await hotel.InstallAsync("1.0.0", pack);

        Outcomes(first, PackBundles.SECTION).Should().Equal(("furniture/chair", Kept));
        Outcomes(first, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:chair", Kept), ("floor:gone_chair", Refused), ("wall:chair", Given));
        Reasons(first, FurnitureContentSection.NAME)
            .Should()
            .Equal(
                "Habbo has a floor furni called gone_chair: a pack adds furni and never replaces Habbo's."
            );

        // Not even when staff ask the pack's to replace the hotel's.
        var replaced = await hotel.RetryAsync(
            PackHarness.Choose(
                (PackBundles.SECTION, "furniture/chair", true),
                (FurnitureContentSection.NAME, "floor:chair", true)
            )
        );

        Outcomes(replaced, PackBundles.SECTION).Should().Equal(("furniture/chair", Refused));
        Reasons(replaced, PackBundles.SECTION)
            .Should()
            .Equal("It is Habbo's furni: a pack adds furni and never replaces Habbo's.");
        Outcomes(replaced, FurnitureContentSection.NAME).Should().Contain(("floor:chair", Refused));
        (await hotel.DefinitionsAsync(ProductType.Floor))["chair"]
            .PublicName.Should()
            .Be("Habbo's chair");
        hotel.FileOf("chair").Should().Equal(Nitro("chair"));
        (await hotel.BundlesAsync())
            .Should()
            .ContainSingle()
            .Which.Source.Should()
            .Be(AssetBundleSource.Habbo);
    }

    [Fact]
    public async Task A_furni_keeps_what_a_behaviour_pack_gave_it_and_reads_as_its_pack_says()
    {
        using var hotel = new Hotel();

        var pack = new[]
        {
            // The furni says the logic and usage its behaviour gives it, so it reads as given.
            Furniture(
                """[{ "classname": "pack_fridge", "name": "Fridge", "logic": "vending_machine", "usagepolicy": 2, "extradata": { "staff": { "note": "cold" } } }]"""
            ),
            (
                $"content/{FurnitureBehaviourContentSection.NAME}.json",
                Encoding.UTF8.GetBytes(
                    """[{ "furni": "pack_fridge", "vending": { "handItems": [3, 5] } }]"""
                )
            ),
        };

        await hotel.InstallAsync("1.0.0", pack);

        var held = JsonNode.Parse((await hotel.DefinitionsAsync())["pack_fridge"].ExtraData!)!;

        held["staff"]!["note"]!.GetValue<string>().Should().Be("cold");
        held["vending"]!["handItems"]!
            .AsArray()
            .Select(x => x!.GetValue<int>())
            .Should()
            .Equal(3, 5);

        // The vending section is the behaviour's: the furni item neither holds it nor loses it.
        var second = await hotel.InstallAsync("1.0.1", pack);

        Outcomes(second, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_fridge", Unchanged));

        var newer = await hotel.InstallAsync(
            "1.1.0",
            Furniture(
                """[{ "classname": "pack_fridge", "name": "Big fridge", "logic": "vending_machine", "usagepolicy": 2 }]"""
            ),
            pack[1]
        );

        Outcomes(newer, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_fridge", Updated));

        var fridge = (await hotel.DefinitionsAsync())["pack_fridge"];

        fridge.PublicName.Should().Be("Big fridge");
        fridge.ExtraData.Should().Be("""{"vending":{"handItems":[3,5]}}""");
    }

    /// <summary>
    /// What a furni does is its behaviour's to say: a pack whose furni leaves the logic out, or says
    /// it without the rest, is installed again and brought up to date with the behaviour on, and
    /// nothing of it is taken for a change staff made.
    /// </summary>
    [Theory]
    [InlineData(
        """{ "crackable": { "target": 5, "rewards": [{ "credits": 5 }] }, "states": 3 }""",
        ""
    )]
    [InlineData(
        """{ "crackable": { "target": 5, "rewards": [{ "credits": 5 }] }, "states": 3 }""",
        """, "logic": "crackable" """
    )]
    [InlineData("""{ "vending": { "handItems": [3, 5] } }""", "")]
    [InlineData(
        """{ "crafting": { "recipes": [{ "code": "a", "product": "throne", "ingredients": [{ "furni": "chair", "amount": 1 }] }] } }""",
        ""
    )]
    public async Task A_furni_that_leaves_its_logic_to_its_behaviour_keeps_it_on_every_install(
        string behaviour,
        string said
    )
    {
        using var hotel = new Hotel();

        var does = Behaviour("pack_box", behaviour);
        var plain = Furniture($$"""[{ "classname": "pack_box", "name": "Box"{{said}} }]""");

        await hotel.InstallAsync("1.0.0", plain, does);

        var made = (await hotel.DefinitionsAsync())["pack_box"];

        made.Logic.Should().NotBe("default_floor");
        made.ExtraData.Should().NotBeNull();

        var newer = await hotel.InstallAsync(
            "1.1.0",
            Furniture($$"""[{ "classname": "pack_box", "name": "Big box"{{said}} }]"""),
            does
        );

        Changes(newer, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_box", Updated, null));
        Changes(newer, FurnitureBehaviourContentSection.NAME)
            .Should()
            .Equal(("pack_box", Unchanged, null));

        var now = (await hotel.DefinitionsAsync())["pack_box"];

        now.PublicName.Should().Be("Big box");
        (now.Logic, now.UsagePolicy, now.TotalStates, now.ExtraData)
            .Should()
            .Be((made.Logic, made.UsagePolicy, made.TotalStates, made.ExtraData));

        var again = await hotel.RetryAsync(new PackInstallOptions(STAFF));

        Changes(again, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_box", Unchanged, null));
        Changes(again, FurnitureBehaviourContentSection.NAME)
            .Should()
            .Equal(("pack_box", Unchanged, null));
    }

    [Fact]
    public async Task A_furni_keeps_the_behaviour_another_pack_gave_it()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Furniture("""[{ "classname": "pack_box" }]"""));
        await hotel.InstallAsync(
            "1.0.0",
            [Behaviour("pack_box", """{ "vending": { "handItems": [3, 5] } }""")],
            "drinks"
        );

        Changes(
                await hotel.InstallAsync("1.0.1", Furniture("""[{ "classname": "pack_box" }]""")),
                FurnitureContentSection.NAME
            )
            .Should()
            .Equal(("floor:pack_box", Unchanged, null));
        Changes(
                await hotel.InstallAsync(
                    "1.1.0",
                    Furniture("""[{ "classname": "pack_box", "name": "Box" }]""")
                ),
                FurnitureContentSection.NAME
            )
            .Should()
            .Equal(("floor:pack_box", Updated, null));

        var box = (await hotel.DefinitionsAsync())["pack_box"];

        (box.PublicName, box.Logic, box.ExtraData)
            .Should()
            .Be(("Box", "vending_machine", """{"vending":{"handItems":[3,5]}}"""));
    }

    /// <summary>
    /// Only what a pack's behaviour gave is left to it: the pack wins over what staff changed of its
    /// furni as ever, a logic they chose included, and a behaviour they removed stays removed.
    /// </summary>
    [Fact]
    public async Task Staffs_own_changes_to_a_furni_with_a_behaviour_are_still_seen()
    {
        using var hotel = new Hotel();

        var pack = new[]
        {
            Furniture(
                """[{ "classname": "pack_box", "name": "Box" }, { "classname": "pack_lamp", "name": "Lamp" }]"""
            ),
            Behaviour("pack_box", """{ "vending": { "handItems": [3, 5] } }"""),
        };

        await hotel.InstallAsync("1.0.0", pack);
        await hotel.ChangeAsync("pack_box", x => x.PublicName = "Staff's box");
        // No pack says what the lamp does: that it hands out drinks is staff's.
        await hotel.ChangeAsync("pack_lamp", x =>
        {
            x.Logic = "vending_machine";
            x.ExtraData = """{"vending":{"handItems":[1]}}""";
        });

        Changes(await hotel.InstallAsync("1.0.1", pack), FurnitureContentSection.NAME)
            .Should()
            .Equal(
                ("floor:pack_box", Updated, PackConflict.StaffChanged),
                ("floor:pack_lamp", Updated, PackConflict.StaffChanged)
            );

        var definitions = await hotel.DefinitionsAsync();

        (definitions["pack_box"].PublicName, definitions["pack_box"].Logic)
            .Should()
            .Be(("Box", "vending_machine"));
        definitions["pack_lamp"].Logic.Should().Be("default_floor");

        await hotel.ChangeAsync("pack_box", x =>
        {
            x.Logic = "default_floor";
            x.UsagePolicy = definitions["pack_lamp"].UsagePolicy;
            x.ExtraData = null;
        });

        foreach (var version in new[] { "1.0.2", "1.0.3" })
        {
            var report = await hotel.InstallAsync(version, pack);

            Outcomes(report, FurnitureContentSection.NAME)
                .Should()
                .Equal(("floor:pack_box", Unchanged), ("floor:pack_lamp", Unchanged));
            Outcomes(report, FurnitureBehaviourContentSection.NAME)
                .Should()
                .Equal(("pack_box", Removed));
        }

        (await hotel.DefinitionsAsync())["pack_box"].Logic.Should().Be("default_floor");
    }

    [Fact]
    public async Task A_pack_of_a_furni_its_bundle_and_the_page_that_sells_it_installs_in_one_go()
    {
        using var hotel = new Hotel();

        var report = await hotel.InstallAsync(
            "1.0.0",
            Furniture("""[{ "classname": "pack_throne", "name": "Throne" }]"""),
            Bundle("pack_throne"),
            (
                "content/catalog-pages.json",
                """
                [
                  {
                    "name": "pack_thrones",
                    "parent": "furniture",
                    "title": "Thrones",
                    "offers": [{ "credits": 25, "products": [{ "furni": "pack_throne" }] }]
                  }
                ]
                """u8.ToArray()
            )
        );

        // The furni is made before the page that sells it is read, so nothing waits.
        Outcomes(report, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_throne", Given));
        Outcomes(report, CatalogPageContentSection.NAME).Should().Equal(("pack_thrones", Given));

        var throne = (await hotel.DefinitionsAsync())["pack_throne"].Id;

        (await hotel.SoldOnAsync("pack_thrones")).Should().Equal(throne);
    }

    [Fact]
    public async Task The_hotels_own_furni_and_bundles_make_a_pack_another_hotel_installs_equal()
    {
        using var hotel = new Hotel();

        hotel.HabboHas("chair", "Habbo's chair");
        await hotel.InstallAsync("1.0.0", Furniture(PACK), Bundle("pack_throne"));

        var files = await hotel.Packs.ExportAsync(
            new ContentSelection(PackBundles.SECTION, null),
            new ContentSelection(FurnitureContentSection.NAME, null)
        );

        // Habbo's chair and its library come with Habbo's releases, not with a pack.
        files
            .Keys.Should()
            .BeEquivalentTo("content/bundles/furniture/pack_throne.nitro", FURNITURE);
        files["content/bundles/furniture/pack_throne.nitro"].Should().Equal(Nitro("pack_throne"));
        JsonNode
            .Parse(files[FURNITURE])!
            .AsArray()
            .Select(x => x!["classname"]!.GetValue<string>())
            .Should()
            .Equal("pack_poster", "pack_throne");

        using var other = new Hotel();
        (string Name, byte[] Data)[] exported = [.. files.Select(x => (x.Key, x.Value))];

        var there = await other.InstallAsync("1.0.0", exported);

        Outcomes(there, PackBundles.SECTION).Should().Equal(("furniture/pack_throne", Given));
        // The made pack lists the furni by classname.
        Outcomes(there, FurnitureContentSection.NAME)
            .Should()
            .Equal(("wall:pack_poster", Given), ("floor:pack_throne", Given));

        var made = (await other.DefinitionsAsync())["pack_throne"];
        var source = (await hotel.DefinitionsAsync())["pack_throne"];

        (made.PublicName, made.Description, made.CanSit, made.StackHeight, made.ExtraData)
            .Should()
            .Be(
                (
                    source.PublicName,
                    source.Description,
                    source.CanSit,
                    source.StackHeight,
                    source.ExtraData
                )
            );

        // On the hotel it was made from, another pack with the same files finds all of it.
        var here = await hotel.InstallAsync("1.0.0", exported, key: "exported");

        Outcomes(here, PackBundles.SECTION).Should().Equal(("furniture/pack_throne", Adopted));
        Outcomes(here, FurnitureContentSection.NAME)
            .Should()
            .Equal(("wall:pack_poster", Adopted), ("floor:pack_throne", Adopted));
    }

    [Fact]
    public async Task What_a_pack_writes_wrongly_is_a_fault_or_refused_and_the_rest_installs()
    {
        using var hotel = new Hotel();

        var report = await hotel.InstallAsync(
            "1.0.0",
            Furniture(
                """
                [
                  { "classname": "pack_throne", "name": "Throne" },
                  { "name": "Nameless" },
                  { "type": "ceiling", "classname": "pack_lamp" },
                  { "classname": "pack_typo", "nmae": "Typo" },
                  { "classname": "pack_text", "extradata": "plain" },
                  { "type": "wall", "classname": "pack_gate", "logic": "gate" },
                  { "classname": "pack_throne", "name": "Twice" }
                ]
                """
            ),
            Bundle("pack_throne"),
            ("content/bundles/furniture/pack_notes.txt", "notes"u8.ToArray()),
            ("content/bundles/furniture/pack_broken.nitro", "not a bundle"u8.ToArray()),
            ("content/bundles/furniture/pack_pet.nitro", Nitro("pack_pet", logic: "pet")),
            ("content/bundles/effects/pack_fx.nitro", Nitro("pack_fx")),
            ("content/bundles/pack_loose.nitro", Nitro("pack_loose"))
        );

        Outcomes(report, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:pack_throne", Given), ("wall:pack_gate", Refused));
        Faults(report, FurnitureContentSection.NAME)
            .Should()
            .Equal("item 2", "item 3", "item 4", "item 5", "floor:pack_throne");
        Outcomes(report, PackBundles.SECTION)
            .Should()
            .Equal(
                ("effects/pack_fx", Refused),
                ("furniture/pack_broken", Refused),
                ("furniture/pack_pet", Refused),
                ("furniture/pack_throne", Given)
            );
        Faults(report, PackBundles.SECTION)
            .Should()
            .Equal("furniture/pack_notes.txt", "pack_loose.nitro");
        (await hotel.DefinitionsAsync()).Keys.Should().Equal("pack_throne");
        (await hotel.BundlesAsync()).Select(x => x.Name).Should().Equal("pack_throne");
    }

    private static (string Name, byte[] Data) Furniture(string items) =>
        (FURNITURE, Encoding.UTF8.GetBytes(items));

    private static (string Name, byte[] Data) Bundle(
        string name,
        string visualization = "furniture_static"
    ) => ($"content/bundles/furniture/{name}.nitro", Nitro(name, visualization));

    /// <summary>A furni's library as the server keeps one: its asset data, naming what draws it.</summary>
    private static byte[] Nitro(
        string name,
        string visualization = "furniture_static",
        string logic = "furniture_basic"
    ) =>
        NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    [$"{name}.json"] = Encoding.UTF8.GetBytes(
                        $$$"""{"name":"{{{name}}}","logicType":"{{{logic}}}","visualizationType":"{{{visualization}}}","assets":{}}"""
                    ),
                }
            )
            .Write();

    [Fact]
    public async Task A_furni_gives_the_clothes_the_effect_and_the_pet_of_its_pack_under_the_hotels_numbers()
    {
        const string FURNI = """
            [
              { "classname": "clothing_neon", "name": "Neon jacket", "specialtype": 23, "customparams": "3001,{Neon-Jacket}" },
              { "classname": "pack_glow", "name": "Glow", "logic": "effect_box", "customparams": "{neonglow}" },
              { "classname": "pack_saddle", "name": "Saddle", "logic": "pet_saddle", "customparams": "{dragonfly} 4 9 0 {neonglow}" }
            ]
            """;

        using var hotel = new Hotel();
        using var other = new Hotel();

        var waiting = await hotel.InstallAsync("1.0.0", Furniture(FURNI));

        SectionOf(waiting, FurnitureContentSection.NAME)
            .Items.Select(x => (x.Key, x.Outcome, string.Join(", ", x.Missing)))
            .Should()
            .BeEquivalentTo([
                ("floor:clothing_neon", Waiting, ContentNames.ClothingPiece("neon-jacket")),
                ("floor:pack_glow", Waiting, ContentNames.Effect("neonglow")),
                (
                    "floor:pack_saddle",
                    Waiting,
                    $"{ContentNames.Effect("neonglow")}, {ContentNames.Pet("dragonfly")}"
                ),
            ]);

        hotel.HasOfItsOwn(piece: 20_001, effect: 501, pet: 101);
        other.HasOfItsOwn(piece: 20_007, effect: 507, pet: 107);
        await hotel.InstallAsync("1.0.1", Furniture(FURNI));

        (await hotel.ParamsAsync())
            .Should()
            .Equal(
                ("clothing_neon", "3001,20001"),
                ("pack_glow", "501"),
                ("pack_saddle", "101 4 9 0 501")
            );
        Outcomes(await hotel.InstallAsync("1.0.2", Furniture(FURNI)), FurnitureContentSection.NAME)
            .Should()
            .OnlyContain(x => x.Outcome == Unchanged);

        var files = await hotel.Packs.ExportAsync(
            new ContentSelection(FurnitureContentSection.NAME, null)
        );

        await other.InstallAsync("1.0.0", [.. files.Select(x => (x.Key, x.Value))]);
        (await other.ParamsAsync())
            .Should()
            .Equal(
                ("clothing_neon", "3001,20007"),
                ("pack_glow", "507"),
                ("pack_saddle", "107 4 9 0 507")
            );
    }

    /// <summary>
    /// Staff choose a furni, not the files and furni it is no use without: the library it is drawn
    /// from, what it does, and the furni inside. Habbo's are on every hotel, and only named.
    /// </summary>
    [Fact]
    public async Task A_furni_brings_its_bundle_what_it_does_and_the_furni_it_gives_to_a_new_pack()
    {
        const string BEHAVIOUR = """
            [{ "furni": "pack_pinata", "states": 3,
               "crackable": { "target": 5, "rewards": [{ "furni": "pack_prize" }, { "furni": "throne" }] } }]
            """;

        using var hotel = new Hotel();
        using var other = new Hotel();

        hotel.HabboHas("throne");
        other.HabboHas("throne");
        hotel.HasOfItsOwn(piece: 20_001, effect: 501, pet: 101);
        await hotel.InstallAsync(
            "1.0.0",
            Furniture(
                """
                [{ "classname": "pack_pinata", "name": "Pinata" }, { "classname": "pack_prize", "name": "Prize" },
                 { "classname": "pack_other", "name": "Other" }, { "classname": "clothing_neon", "name": "Jacket",
                   "specialtype": 23, "customparams": "{neon-jacket}" }]
                """
            ),
            Bundle("pack_pinata"),
            Bundle("pack_prize"),
            Bundle("pack_other"),
            (
                $"content/{FurnitureBehaviourContentSection.NAME}.json",
                Encoding.UTF8.GetBytes(BEHAVIOUR)
            )
        );

        var (rows, named) = await hotel.Packs.DraftAsync(
            FurnitureContentSection.NAME,
            "floor:pack_pinata"
        );

        rows.Should()
            .BeEquivalentTo(
                "bundles furniture/pack_pinata",
                "bundles furniture/pack_prize",
                "furniture floor:pack_pinata",
                "furniture floor:pack_prize",
                "furniture-behaviours pack_pinata"
            );
        named.Should().Equal(ContentNames.Furni("throne"));

        // The clothing a furni gives is a row of another section, which this hotel has no pack of.
        (await hotel.Packs.DraftAsync(FurnitureContentSection.NAME, "floor:clothing_neon"))
            .Named.Should()
            .BeEquivalentTo(
                ContentNames.ClothingPiece("neon-jacket"),
                ContentNames.Bundle("furniture/clothing_neon")
            );

        // So a pack of the one furni leaves nothing waiting on another hotel.
        var files = await hotel.Packs.ExportAsync(
            new ContentSelection(FurnitureContentSection.NAME, ["floor:pack_pinata"])
        );
        var there = await other.InstallAsync("1.0.0", [.. files.Select(x => (x.Key, x.Value))]);

        there
            .Report!.Sections.SelectMany(x => x.Items)
            .Should()
            .HaveCount(5)
            .And.OnlyContain(x => x.Outcome == Given);
    }

    /// <summary>A crackable takes an effect of a pack's own, which its definition holds the hotel's number of.</summary>
    [Fact]
    public async Task A_crackable_is_hit_under_the_effect_its_pack_names()
    {
        const string BEHAVIOUR = """
            [{ "furni": "pack_pinata", "states": 3,
               "crackable": { "target": 5, "requiredEffectIds": [116, "{neonglow}"], "rewards": [{ "credits": 5 }] } }]
            """;

        using var hotel = new Hotel();

        var pack = new[]
        {
            // The furni says the logic, usage and states its behaviour gives it, so it reads as given.
            Furniture(
                """[{ "classname": "pack_pinata", "name": "Pinata", "logic": "crackable", "usagepolicy": 1, "states": 3 }]"""
            ),
            (
                $"content/{FurnitureBehaviourContentSection.NAME}.json",
                Encoding.UTF8.GetBytes(BEHAVIOUR)
            ),
        };
        var waiting = await hotel.InstallAsync("1.0.0", pack);

        SectionOf(waiting, FurnitureBehaviourContentSection.NAME)
            .Items.Single()
            .Missing.Should()
            .Equal(ContentNames.Effect("neonglow"));

        hotel.HasOfItsOwn(piece: 20_001, effect: 501, pet: 101);
        Outcomes(await hotel.InstallAsync("1.0.1", pack), FurnitureBehaviourContentSection.NAME)
            .Should()
            .Equal(("pack_pinata", Given));

        JsonNode.Parse((await hotel.DefinitionsAsync())["pack_pinata"].ExtraData!)!["crackable"]![
            "requiredEffectIds"
        ]!
            .AsArray()
            .Select(x => x!.GetValue<int>())
            .Should()
            .Equal(116, 501);
        Outcomes(await hotel.InstallAsync("1.0.2", pack), FurnitureBehaviourContentSection.NAME)
            .Should()
            .Equal(("pack_pinata", Unchanged));
    }

    private static PackSectionReport SectionOf(PackResult result, string name) =>
        result.Report!.Sections.Single(x => x.Section == name);

    private static (string Key, PackOutcome Outcome)[] Outcomes(
        PackResult result,
        string section
    ) => [.. SectionOf(result, section).Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>What became of each item, and how the hotel had been changed where it had.</summary>
    private static (string Key, PackOutcome Outcome, PackConflict? Conflict)[] Changes(
        PackResult result,
        string section
    ) => [.. SectionOf(result, section).Items.Select(x => (x.Key, x.Outcome, x.Conflict))];

    /// <summary>A pack's file with one behaviour, <paramref name="says"/> beside the furni it is of.</summary>
    private static (string Name, byte[] Data) Behaviour(string furni, string says)
    {
        var item = JsonNode.Parse(says)!.AsObject();

        item["furni"] = furni;

        return (
            $"content/{FurnitureBehaviourContentSection.NAME}.json",
            Encoding.UTF8.GetBytes(new JsonArray(item).ToJsonString())
        );
    }

    /// <summary>Why each item the section refused was.</summary>
    private static string[] Reasons(PackResult result, string section) =>
        [
            .. SectionOf(result, section)
                .Items.Where(x => x.Outcome == Refused)
                .Select(x => x.Reason)
                .OfType<string>(),
        ];

    private static string[] Faults(PackResult result, string section) =>
        [.. SectionOf(result, section).Faults.Select(x => x.Item)];

    /// <summary>
    /// A hotel whose furni library, bundle service and packs are the real ones, over a
    /// database and an asset folder of its own.
    /// </summary>
    private sealed class Hotel : IDisposable
    {
        /// <summary>The page of the catalog staff made, under its root.</summary>
        public const int FURNITURE_PAGE = 2;

        private readonly Fakes _fakes = new();
        private readonly AssetFolder _assets;
        private readonly GamedataFurnitureService _furniture;

        // SQLite generates no ids for rows inserted whole.
        private int _lastId = 1000;

        public Hotel()
        {
            _fakes.RegisterLogics(
                floor:
                [
                    "default_floor",
                    "vending_machine",
                    "gate",
                    "crackable",
                    "crafting",
                    "effect_box",
                    "pet_saddle",
                    "purchasable_clothing",
                ],
                wall: ["default_wall"]
            );
            _assets = new AssetFolder(Db);
            // The catalog asks the hotel's definitions, which a real hotel reloads after a write.
            _fakes.Handlers["TryGetDefinition"] = call =>
                DefinitionWhere(x => x.Id == (int)call.Args[0]!);
            _fakes.Handlers["TryGetDefinitionByName"] = call =>
                DefinitionWhere(x => x.Name == (string)call.Args[0]!);
            _fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)[];
            Db.Insert(CatalogFixture.Page(1, null, "root"));
            Db.Insert(CatalogFixture.Page(FURNITURE_PAGE, 1, "Furniture"));

            var definitions = _fakes.Create<IFurnitureDefinitionProvider>();
            var media = new MediaLibrary(
                Db,
                _assets.Store,
                TimeProvider.System,
                NullLogger<MediaLibrary>.Instance
            );

            Editor = new CatalogEditService(
                Db,
                definitions,
                new CatalogSnapshotProvider<NormalCatalog>(
                    Db,
                    NullLogger<ICatalogSnapshotProvider<NormalCatalog>>.Instance,
                    definitions,
                    CatalogType.Normal
                ),
                new CatalogSnapshotProvider<BuildersClubCatalog>(
                    Db,
                    NullLogger<ICatalogSnapshotProvider<BuildersClubCatalog>>.Instance,
                    definitions,
                    CatalogType.BuildersClub
                ),
                _fakes.Create<ISessionGateway>(),
                _fakes.Create<IGrainFactory>(),
                NullLogger<ICatalogEditService>.Instance
            );

            var bundles = new AssetBundleService(
                Db,
                Options.Create(_assets.Config),
                _assets.Store,
                new AssetBundleChecks(Db, Options.Create(_assets.Config), _assets.Store),
                _assets.FigureLibraries,
                _assets.EffectLibraries,
                _assets.PetLibraries,
                TimeProvider.System,
                NullLogger<IAssetBundleService>.Instance
            );
            var numbers = new ContentNumberReader(Db);

            // The sections write through the furni library, which reads the packs they are part
            // of: each is made when it is first asked for, the library by then.
            Packs = new PackHarness(Db, services =>
                services
                    .AddSingleton<IContentSection>(_ => new AssetBundleContentSection(
                        bundles,
                        _assets.Store
                    ))
                    .AddSingleton<IContentSection>(_ => new FurnitureContentSection(
                        _furniture!,
                        numbers
                    ))
                    .AddSingleton<IContentSection>(_ => new FurnitureBehaviourContentSection(
                        _furniture!,
                        numbers
                    ))
                    .AddSingleton<IContentSection>(_ => new CatalogPageContentSection(
                        Editor,
                        new CatalogPageContentRows(Db, definitions, media, numbers),
                        media,
                        _assets.Store,
                        definitions,
                        numbers
                    ))
            );
            _furniture = TestFurniLibrary.Create(
                Db,
                _fakes,
                behaviours: new FurnitureBehaviourLibrary(Packs.Installer, numbers),
                retry: Packs.Installer
            );
        }

        public SqliteDb Db { get; } = new();

        public CatalogEditService Editor { get; }

        public PackHarness Packs { get; }

        public void Dispose()
        {
            _assets.Dispose();
            Packs.Dispose();
            Db.Dispose();
        }

        /// <summary>Staff install the pack at a version, holding these files.</summary>
        public Task<PackResult> InstallAsync(
            string version,
            params (string Name, byte[] Data)[] files
        ) => InstallAsync(version, files, KEY);

        public Task<PackResult> InstallAsync(
            string version,
            (string Name, byte[] Data)[] files,
            string key,
            PackInstallOptions? options = null
        ) => Packs.InstallAsync(PackHarness.Zip(key, version, files), options);

        /// <summary>Staff install the pack again, as asked.</summary>
        public Task<PackResult> RetryAsync(PackInstallOptions options) =>
            Packs.InstallAgainAsync(options, KEY);

        /// <summary>A piece of clothing, an effect and a pet the hotel has of its own, under these numbers.</summary>
        public void HasOfItsOwn(int piece, int effect, int pet)
        {
            Db.Insert(
                new FigureSetEntity
                {
                    Id = piece,
                    Name = "neon-jacket",
                    Type = "cc",
                    Gender = "U",
                    HiddenLayers = string.Empty,
                }
            );
            Db.Insert(new AvatarEffectEntity { Id = effect, Library = "NeonGlow" });
            Db.Insert(new PetTypeEntity { Id = pet, Library = "dragonfly" });
        }

        /// <summary>The custom params of each definition that has any, by classname.</summary>
        public async Task<List<(string Name, string Params)>> ParamsAsync() =>
            [
                .. (await DefinitionsAsync())
                    .Values.Where(x => !string.IsNullOrEmpty(x.CustomParams))
                    .OrderBy(x => x.Name, StringComparer.Ordinal)
                    .Select(x => (x.Name, x.CustomParams!)),
            ];

        /// <summary>The definitions the offers on the page of the name give, in their order.</summary>
        public async Task<List<int?>> SoldOnAsync(string page)
        {
            await using var db = await Db.CreateDbContextAsync(Ct);

            return await db
                .CatalogProducts.AsNoTracking()
                .Where(x => x.Offer.Page.Name == page)
                .OrderBy(x => x.Id)
                .Select(x => x.FurnitureDefinitionEntityId)
                .ToListAsync(Ct);
        }

        private FurnitureDefinitionSnapshot? DefinitionWhere(
            System.Linq.Expressions.Expression<Func<FurnitureDefinitionEntity, bool>> match
        )
        {
            using var db = Db.CreateDbContext();

            return db.FurnitureDefinitions.AsNoTracking().FirstOrDefault(match)?.ToSnapshot(0.01);
        }

        /// <summary>
        /// A floor furni of Habbo's, as a release brought it: its record, and with
        /// <paramref name="definition"/> the hotel's definition and its library.
        /// </summary>
        public void HabboHas(string className, string? name = null, bool definition = true)
        {
            Db.Insert(
                new HabboFurnitureEntity
                {
                    Id = ++_lastId,
                    ProductType = ProductType.Floor,
                    ClassName = className,
                    SpriteId = _lastId,
                    Data = "{}",
                    HabboReleaseEntityId = 1,
                }
            );

            if (!definition)
                return;

            var made = FurnitureRecords.Blank(
                ProductType.Floor,
                ++_lastId,
                className,
                "default_floor"
            );

            made.Id = _lastId;
            made.PublicName = name;
            Db.Insert(made);

            var bundle = Nitro(className);

            File.WriteAllBytes(
                Directory
                    .CreateDirectory(
                        Path.GetDirectoryName(
                            _assets.Store.FullPathOf(AssetBundleKind.Furniture, className)
                        )!
                    )
                    .FullName
                    + Path.DirectorySeparatorChar
                    + Path.GetFileName(
                        _assets.Store.FullPathOf(AssetBundleKind.Furniture, className)
                    ),
                bundle
            );
            Db.Insert(
                new AssetBundleEntity
                {
                    Id = ++_lastId,
                    Kind = AssetBundleKind.Furniture,
                    Name = className,
                    Source = AssetBundleSource.Habbo,
                    Hash = GamedataBytes.Hash(bundle),
                }
            );
        }

        /// <summary>Staff change a definition, as an edit on the Furniture page does.</summary>
        public async Task ChangeAsync(string className, Action<FurnitureDefinitionEntity> change)
        {
            await using var db = await Db.CreateDbContextAsync(Ct);

            change(await db.FurnitureDefinitions.SingleAsync(x => x.Name == className, Ct));
            await db.SaveChangesAsync(Ct);
        }

        /// <summary>The hotel's definitions of a kind as they are now, by classname; of every kind when none is named.</summary>
        public async Task<Dictionary<string, FurnitureDefinitionEntity>> DefinitionsAsync(
            ProductType? type = null
        )
        {
            await using var db = await Db.CreateDbContextAsync(Ct);

            return await db
                .FurnitureDefinitions.AsNoTracking()
                .Where(x => type == null || x.ProductType == type)
                .OrderBy(x => x.Name)
                .ToDictionaryAsync(x => x.Name, Ct);
        }

        /// <summary>The bundles the hotel keeps a row of, by name.</summary>
        public async Task<List<AssetBundleEntity>> BundlesAsync()
        {
            await using var db = await Db.CreateDbContextAsync(Ct);

            return await db.AssetBundles.AsNoTracking().OrderBy(x => x.Name).ToListAsync(Ct);
        }

        /// <summary>The summary of each set of changes in the furniture's history, oldest first.</summary>
        public async Task<List<string>> HistoryAsync()
        {
            await using var db = await Db.CreateDbContextAsync(Ct);

            return await db
                .GamedataChangeSets.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => x.Summary)
                .ToListAsync(Ct);
        }

        /// <summary>The furniture bundle of the name as the store keeps it.</summary>
        public byte[] FileOf(string name) =>
            File.ReadAllBytes(_assets.Store.FullPathOf(AssetBundleKind.Furniture, name));
    }
}
