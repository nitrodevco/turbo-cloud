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
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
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
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Assets;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Furniture and the bundles it is drawn from in a plugin's content (<c>docs/packs.md</c>), over
/// the real plugin manager, ledger, furni library and bundle service: a pack's definitions are
/// made as one change set and its <c>.nitro</c> files kept as uploads are, an install of the same
/// pack changes nothing, a newer version changes what is still as given, Habbo's furni and
/// libraries are never a plugin's, and a furni goes with its plugin's data, its bundle after it,
/// unless something uses it; a page of the same plugin that sells it goes before it and so does
/// not hold it.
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

        Outcomes(first, AssetBundleContentSection.NAME)
            .Should()
            .Equal(("furniture/pack_throne", Given));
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
        (await hotel.HistoryAsync()).Should().Equal("2 furniture from the plugin furni-pack");

        var second = await hotel.InstallAsync("1.0.1", Furniture(PACK), Bundle("pack_throne"));

        Outcomes(second, AssetBundleContentSection.NAME)
            .Should()
            .Equal(("furniture/pack_throne", Unchanged));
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
    public async Task A_newer_pack_changes_what_is_as_given_and_keeps_what_staff_changed()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Furniture(PACK), Bundle("pack_throne"));
        await hotel.ChangeAsync("pack_poster", x => x.PublicName = "Staff's poster");

        var newer = await hotel.InstallAsync(
            "1.1.0",
            Furniture(
                """
                [
                  { "classname": "pack_throne", "name": "Golden throne", "xdim": 2 },
                  { "type": "wall", "classname": "pack_poster", "name": "Pack's poster" }
                ]
                """
            ),
            Bundle("pack_throne", visualization: "furniture_animated")
        );

        Outcomes(newer, AssetBundleContentSection.NAME)
            .Should()
            .Equal(("furniture/pack_throne", Updated));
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

        // Asked to replace, the pack's poster is the hotel's again.
        var replaced = await hotel.RetryAsync(new PluginContentOptions(STAFF, Overwrite: true));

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

        Outcomes(first, AssetBundleContentSection.NAME).Should().Equal(("furniture/chair", Kept));
        Outcomes(first, FurnitureContentSection.NAME)
            .Should()
            .Equal(("floor:chair", Kept), ("floor:gone_chair", Refused), ("wall:chair", Given));
        Reasons(first, FurnitureContentSection.NAME)
            .Should()
            .Equal(
                "Habbo has a floor furni called gone_chair: a plugin adds furni and never replaces Habbo's."
            );

        // Not even when staff ask the pack's to replace the hotel's.
        var replaced = await hotel.RetryAsync(new PluginContentOptions(STAFF, Overwrite: true));

        Outcomes(replaced, AssetBundleContentSection.NAME)
            .Should()
            .Equal(("furniture/chair", Refused));
        Reasons(replaced, AssetBundleContentSection.NAME)
            .Should()
            .Equal("It is Habbo's library: a plugin adds bundles and never replaces Habbo's.");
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

    [Fact]
    public async Task Deleting_the_plugins_data_takes_a_furni_and_its_bundle_and_leaves_what_is_used()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync(
            "1.0.0",
            Furniture(
                """
                [
                  { "classname": "pack_throne", "name": "Throne" },
                  { "classname": "pack_trophy", "name": "Trophy" },
                  { "classname": "pack_lamp", "name": "Lamp" }
                ]
                """
            ),
            Bundle("pack_throne"),
            Bundle("pack_trophy"),
            Bundle("pack_lamp")
        );
        // A voucher gives the trophy, and staff restyled the lamp.
        await hotel.VoucherGivesAsync("pack_trophy");
        await hotel.ChangeAsync("pack_lamp", x => x.PublicName = "Staff's lamp");

        var plan = (await hotel.Plugins.PlanUninstallAsync(KEY, Ct))!;

        // The throne's bundle is free once the throne goes first; the other two are drawn from.
        plan.Data.Where(x => x.Kind == PluginDataKind.Content)
            .Select(x => (x.Name, x.Count, x.Detail))
            .Should()
            .Equal(
                ("Asset bundles", 1L, "Stay: 2 in use."),
                ("Furniture", 1L, "Stay: 1 changed since, 1 in use.")
            );

        var result = await hotel.Plugins.UninstallAsync(
            KEY,
            PluginUninstallMode.DeleteData,
            STAFF,
            Ct
        );

        result!.Ok.Should().BeTrue(result.Message);
        (await hotel.DefinitionsAsync()).Keys.Should().BeEquivalentTo("pack_trophy", "pack_lamp");
        (await hotel.BundlesAsync())
            .Select(x => x.Name)
            .Should()
            .BeEquivalentTo("pack_trophy", "pack_lamp");
        hotel.HasFile("pack_throne").Should().BeFalse();
        (await hotel.HistoryAsync())
            .Should()
            .Equal(
                "3 furniture from the plugin furni-pack",
                "1 furniture taken back with the data of the plugin furni-pack"
            );
    }

    [Fact]
    public async Task A_pack_of_a_furni_its_bundle_and_the_page_that_sells_it_installs_in_one_go_and_goes_page_first()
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

        // Staff sell the throne on a page of their own too: the furni and its bundle stay for it.
        var staffs = await hotel.Editor.CreateOfferAsync(
            STAFF,
            new CatalogOfferDraft(
                Hotel.FURNITURE_PAGE,
                string.Empty,
                5,
                0,
                null,
                true,
                true,
                0,
                true,
                new CatalogProductDraft(ProductType.Floor, throne, null, 1)
            ),
            Ct
        );

        staffs.Saved.Should().BeTrue(staffs.Error);
        (await hotel.PlanAsync())
            .Should()
            .Equal(("Asset bundles", 0L), ("Furniture", 0L), ("Catalog pages", 1L));

        (await hotel.Editor.DeleteOfferAsync(STAFF, staffs.Id, Ct)).Saved.Should().BeTrue();

        // Sold by the pack's own page alone, which goes first, it is free to go, and its bundle after it.
        (await hotel.PlanAsync())
            .Should()
            .Equal(("Asset bundles", 1L), ("Furniture", 1L), ("Catalog pages", 1L));

        var result = await hotel.Plugins.UninstallAsync(
            KEY,
            PluginUninstallMode.DeleteData,
            STAFF,
            Ct
        );

        result!.Ok.Should().BeTrue(result.Message);
        (await hotel.SoldOnAsync("pack_thrones")).Should().BeEmpty();
        (await hotel.DefinitionsAsync()).Should().BeEmpty();
        (await hotel.BundlesAsync()).Should().BeEmpty();
        hotel.HasFile("pack_throne").Should().BeFalse();
    }

    [Fact]
    public async Task The_hotels_own_furni_and_bundles_make_a_pack_another_hotel_installs_equal()
    {
        using var hotel = new Hotel();

        hotel.HabboHas("chair", "Habbo's chair");
        await hotel.InstallAsync("1.0.0", Furniture(PACK), Bundle("pack_throne"));

        var files = await hotel.Content.ExportAsync(
            [
                new ContentSelection(AssetBundleContentSection.NAME, null),
                new ContentSelection(FurnitureContentSection.NAME, null),
            ],
            Ct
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

        Outcomes(there, AssetBundleContentSection.NAME)
            .Should()
            .Equal(("furniture/pack_throne", Given));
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

        // On the hotel it was made from, another plugin with the same files finds all of it.
        var here = await hotel.InstallAsync("1.0.0", exported, key: "exported");

        Outcomes(here, AssetBundleContentSection.NAME)
            .Should()
            .Equal(("furniture/pack_throne", Adopted));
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
        Outcomes(report, AssetBundleContentSection.NAME)
            .Should()
            .Equal(
                ("furniture/pack_broken", Refused),
                ("furniture/pack_pet", Refused),
                ("furniture/pack_throne", Given)
            );
        Faults(report, AssetBundleContentSection.NAME)
            .Should()
            .Equal("effects/pack_fx.nitro", "furniture/pack_notes.txt", "pack_loose.nitro");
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

    private static PluginContentSectionReport SectionOf(PluginActionResult result, string name) =>
        result.Content!.Sections.Single(x => x.Section == name);

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginActionResult result,
        string section
    ) => [.. SectionOf(result, section).Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>Why each item the section refused was.</summary>
    private static string[] Reasons(PluginActionResult result, string section) =>
        [
            .. SectionOf(result, section)
                .Items.Where(x => x.Outcome == Refused)
                .Select(x => x.Reason)
                .OfType<string>(),
        ];

    private static string[] Faults(PluginActionResult result, string section) =>
        [.. SectionOf(result, section).Faults.Select(x => x.Item)];

    /// <summary>
    /// A hotel whose furni library, bundle service and plugin system are the real ones, over a
    /// database, an asset folder and a plugins folder of its own.
    /// </summary>
    private sealed class Hotel : IDisposable
    {
        /// <summary>The page of the catalog staff made, under its root.</summary>
        public const int FURNITURE_PAGE = 2;

        private readonly Fakes _fakes = new();
        private readonly AssetFolder _assets;
        private readonly GamedataFurnitureService _furniture;
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "turbo-furniture-content-" + Guid.NewGuid().ToString("N")
        );

        // SQLite generates no ids for rows inserted whole.
        private int _lastId = 1000;

        public Hotel()
        {
            Directory.CreateDirectory(_folder);
            _fakes.RegisterLogics(
                floor: ["default_floor", "vending_machine", "gate"],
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
            var ledger = new PluginContentLedger(Db);
            // The sections write through the furni library, which reads the content they are
            // part of: each is made when the content is first asked for, the library by then.
            var host = new ServiceCollection()
                .AddSingleton<IContentSection>(_ => new AssetBundleContentSection(
                    bundles,
                    _assets.Store
                ))
                .AddSingleton<IContentSection>(_ => new FurnitureContentSection(_furniture!))
                .AddSingleton<IContentSection>(_ => new FurnitureBehaviourContentSection(
                    _furniture!
                ))
                .AddSingleton<IContentSection>(_ => new CatalogPageContentSection(
                    Editor,
                    new CatalogPageContentRows(Db, definitions, media),
                    media,
                    _assets.Store,
                    definitions
                ))
                .AddSingleton(sp => new PluginContent(
                    sp,
                    ledger,
                    NullLogger<PluginContent>.Instance
                ))
                .AddSingleton(sp => new PluginManager(
                    sp,
                    new AssemblyProcessor([]),
                    Options.Create(
                        new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                    ),
                    NullLogger<PluginManager>.Instance
                ))
                .BuildServiceProvider();
            var tables = new PluginTables(
                Db,
                TestDatabaseDump.Create(),
                NullLogger<PluginTables>.Instance
            );

            Content = host.GetRequiredService<PluginContent>();
            _furniture = TestFurniLibrary.Create(
                Db,
                _fakes,
                bundles: _assets.Store,
                behaviours: new FurnitureBehaviourLibrary(Content),
                retry: Content
            );
            Plugins = new PluginAdministration(
                host.GetRequiredService<PluginManager>(),
                tables,
                [
                    tables,
                    new PluginContentData(Content, ledger, NullLogger<PluginContentData>.Instance),
                ],
                NullLogger<PluginAdministration>.Instance,
                Content
            );
        }

        public SqliteDb Db { get; } = new();

        public CatalogEditService Editor { get; }

        public PluginContent Content { get; }

        public PluginAdministration Plugins { get; }

        public void Dispose()
        {
            _assets.Dispose();
            Db.Dispose();

            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Staff install the plugin at a version, its content these files.</summary>
        public Task<PluginActionResult> InstallAsync(
            string version,
            params (string Name, byte[] Data)[] files
        ) => InstallAsync(version, files, KEY);

        public async Task<PluginActionResult> InstallAsync(
            string version,
            (string Name, byte[] Data)[] files,
            string key
        )
        {
            await using var package = new MemoryStream(PluginPackages.Zip(key, version, files));
            var result = await Plugins.InstallAsync(
                package,
                _ => null,
                new PluginContentOptions(STAFF),
                Ct
            );

            result.Ok.Should().BeTrue(result.Message);

            return result;
        }

        /// <summary>Staff install the content of the plugin as it lies in its folder again, as asked.</summary>
        public async Task<PluginActionResult> RetryAsync(PluginContentOptions options)
        {
            var result = (
                await Plugins.InstallContentAsync(KEY, _ => null, options, dryRun: false, Ct)
            )!;

            result.Ok.Should().BeTrue(result.Message);

            return result;
        }

        /// <summary>How many rows of each section deleting the plugin's data would take.</summary>
        public async Task<(string Name, long Count)[]> PlanAsync() =>
            [
                .. (await Plugins.PlanUninstallAsync(KEY, Ct))!
                    .Data.Where(x => x.Kind == PluginDataKind.Content)
                    .Select(x => (x.Name, x.Count)),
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

        /// <summary>A voucher that gives the furni.</summary>
        public async Task VoucherGivesAsync(string className)
        {
            await using var db = await Db.CreateDbContextAsync(Ct);

            db.Vouchers.Add(
                new VoucherEntity
                {
                    Code = "TROPHY",
                    Note = "For the winners",
                    FurnitureDefinitionEntityId = (
                        await db.FurnitureDefinitions.SingleAsync(x => x.Name == className, Ct)
                    ).Id,
                    FurnitureQuantity = 1,
                }
            );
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

        public bool HasFile(string name) =>
            File.Exists(_assets.Store.FullPathOf(AssetBundleKind.Furniture, name));

        /// <summary>The furniture bundle of the name as the store keeps it.</summary>
        public byte[] FileOf(string name) =>
            File.ReadAllBytes(_assets.Store.FullPathOf(AssetBundleKind.Furniture, name));
    }
}
