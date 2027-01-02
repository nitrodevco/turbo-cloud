using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Extensions;
using Turbo.Furniture;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.History;
using Turbo.Habbo;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Texts;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Habbo's furniture taken in: new items become definitions under Habbo's ids, Habbo's later
/// changes reach the fields the hotel left alone and not the ones it changed, and an import rolls
/// back as a whole - except what has changed again since.
/// </summary>
public sealed partial class GamedataImportTests : IDisposable
{
    private static readonly PlayerId STAFF = new(7);

    // The logics the server registers (RoomObjectLogic names), the WIRED Links send box among them.
    private static readonly IReadOnlyList<string> LOGICS =
    [
        "default_floor",
        "default_wall",
        "wf_act_send_message",
    ];

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly GamedataFurnitureService _furniture;
    private readonly GamedataHistoryService _history;
    private readonly IGamedataFileService _files;
    private readonly Arrivals _arrived;

    // The hotel has the example pack of furniture behaviours installed.
    private readonly InstalledPackItems _packs = FurnitureBehaviourExamplePack.Installed();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GamedataImportTests()
    {
        var config = Options.Create(new GamedataConfig());
        var definitions = _fakes.Create<IFurnitureDefinitionProvider>();
        var writes = new GamedataWriteLock();

        _files = _fakes.Create<IGamedataFileService>();
        _fakes.RegisterLogics(LOGICS);
        _furniture = TestFurniLibrary.Create(
            _db,
            _fakes,
            writes,
            behaviours: new FurnitureBehaviourLibrary(_packs),
            retry: _arrived = new Arrivals(writes)
        );
        _history = new GamedataHistoryService(
            _db,
            config,
            definitions,
            _files,
            writes,
            _fakes.Create<IHotelTextProvider>(),
            _fakes.Create<Turbo.Primitives.Figures.IFigureDataProvider>(),
            NullLogger<GamedataHistoryService>.Instance
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task habbos_new_furniture_becomes_definitions_under_habbos_ids()
    {
        var release = Release(1, Chair(xdim: 1), Poster());

        var preview = await _furniture.PreviewImportAsync(release, Ct);

        preview!.Added.Should().Be(2);

        var changeSet = await _furniture.ImportAsync(release, [], STAFF, Ct);

        changeSet!.Kind.Should().Be(GamedataChangeKind.Import);

        var definitions = await DefinitionsAsync();

        definitions.Should().HaveCount(2);

        var chair = definitions.Single(x => x.Name == "chair_norja");

        chair.SpriteId.Should().Be(30);
        chair.ProductType.Should().Be(ProductType.Floor);
        chair.CanSit.Should().BeTrue();
        chair.PublicName.Should().Be("Chair");
        chair.PartColors.Should().Equal("#ffffff", "#F7EBBC");

        // Habbo's heights have four decimals, and so does stack_height.
        chair.StackHeight.Should().Be(1.1125);
        definitions.Single(x => x.Name == "poster").ProductType.Should().Be(ProductType.Wall);
        _fakes.Log.Of(nameof(IGamedataFileService.Invalidate)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task a_clothing_furni_gives_habbos_piece_by_the_number_the_hotel_gave_it()
    {
        // The hotel had a piece 900 of its own when Habbo's arrived, so Habbo's 900 is its 1002.
        _db.Insert(
            new HabboFigureVersionEntity
            {
                Id = 1,
                Domain = "com",
                Hash = "figures",
                Content = [],
                CheckedAt = DateTime.UtcNow,
            }
        );
        _db.Insert(
            new HabboFigureEntity
            {
                Kind = FigureRecordKind.Set,
                Key = "900",
                Data = "{}",
                FigureId = 1002,
                HabboFigureVersionEntityId = 1,
            }
        );

        JsonObject Clothing(string pieces, string name = "Shirt")
        {
            var item = Item(Chair(xdim: 1, name), 4100, "clothing_shirt");

            item["specialtype"] = (int)FurnitureCategory.FigurePurchasableSet;
            item["customparams"] = pieces;

            return item;
        }

        // Any other furni's parameters are its own business, whatever numbers they hold.
        JsonObject Other()
        {
            var chair = Chair(xdim: 1);

            chair["customparams"] = "900";

            return chair;
        }

        await _furniture.ImportAsync(Release(1, Clothing("900,901"), Other()), [], STAFF, Ct);

        var definitions = (await DefinitionsAsync()).ToDictionary(x => x.Name);

        definitions["clothing_shirt"].CustomParams.Should().Be("1002,901");
        definitions["chair_norja"].CustomParams.Should().Be("900");

        // Habbo's next release only renames it: the pieces are the same, so nothing else differs.
        var next = Release(2, Clothing("900,901", "Blouse"), Other());
        var preview = await _furniture.PreviewImportAsync(next, Ct);

        preview!.Items.Single().Fields.Select(x => x.Field).Should().Equal("name");

        // And one that adds a piece reaches the furni, still in the hotel's numbers.
        await _furniture.ImportAsync(Release(3, Clothing("900,901,950"), Other()), [], STAFF, Ct);
        (await DefinitionsAsync())
            .Single(x => x.Name == "clothing_shirt")
            .CustomParams.Should()
            .Be("1002,901,950");
    }

    [Fact]
    public async Task an_effect_furni_names_habbos_effect_by_the_number_the_hotel_gave_it()
    {
        // The hotel had an effect 116 of its own when Habbo's arrived, so Habbo's 116 is its 300.
        _db.Insert(new AvatarEffectEntity { Id = 116, Library = "MyGlow" });
        _db.Insert(
            new AvatarEffectEntity
            {
                Id = 300,
                Library = "Spotlight",
                HabboId = 116,
            }
        );

        static JsonObject Furni(int id, string className, string customParams, string name)
        {
            var item = Item(Chair(xdim: 1, name), id, className);

            item["customparams"] = customParams;

            return item;
        }

        // A box that puts the effect on, a saddle that names it last, and ice that names four.
        JsonObject[] Items(string boxName = "Effect box") =>
            [
                Furni(4200, "fxbox_fx116", "116", boxName),
                Furni(4201, "horse_saddle1", "15 4 10 0 116", "Saddle"),
                Furni(4202, "es_skating_ice", "38,116,45,46,1", "Ice"),
                // Any other furni's parameters are its own business, whatever numbers they hold.
                Furni(4203, "chair_norja", "116", "Chair"),
            ];

        await _furniture.ImportAsync(Release(1, Items()), [], STAFF, Ct);

        var definitions = (await DefinitionsAsync()).ToDictionary(x => x.Name);

        definitions["fxbox_fx116"].CustomParams.Should().Be("300");
        definitions["horse_saddle1"].CustomParams.Should().Be("15 4 10 0 300");
        definitions["es_skating_ice"].CustomParams.Should().Be("38,300,45,46,1");
        definitions["chair_norja"].CustomParams.Should().Be("116");

        // Habbo's next release only renames the box: the effects are the same, so nothing else differs.
        var preview = await _furniture.PreviewImportAsync(Release(2, Items("Box of effects")), Ct);

        preview!.Items.Single().Fields.Select(x => x.Field).Should().Equal("name");
    }

    [Fact]
    public async Task habbos_changes_reach_what_the_hotel_left_alone_and_not_what_it_changed()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var chairId = (await DefinitionsAsync()).Single().Id;

        await _furniture.UpdateDefinitionAsync(
            chairId,
            new JsonObject { ["name"] = "Throne" },
            STAFF,
            Ct
        );

        var next = Release(2, Chair(xdim: 2, name: "Dining Chair"));
        var preview = await _furniture.PreviewImportAsync(next, Ct);

        preview!.Updated.Should().Be(1);
        preview.Items.Single().Fields.Should().Contain(x => x.Field == "name" && x.Kept);

        await _furniture.ImportAsync(next, [], STAFF, Ct);

        var chair = (await DefinitionsAsync()).Single();

        chair.Width.Should().Be(2);
        chair.PublicName.Should().Be("Throne");
    }

    [Fact]
    public async Task a_preview_is_worked_out_once_until_what_it_is_made_from_changes()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var next = Release(2, Chair(xdim: 2));
        var first = await _furniture.PreviewImportAsync(null, Ct);

        // Asked again (the panel's tabs, a window focused again) it is the same, not read anew.
        (await _furniture.PreviewImportAsync(null, Ct)).Should().BeSameAs(first);
        first!.Release.Id.Should().Be(next);
        first.Updated.Should().Be(1);

        // A definition changed: the preview is worked out again and says so.
        var chairId = (await DefinitionsAsync()).Single().Id;

        await _furniture.UpdateDefinitionAsync(chairId, new JsonObject { ["xdim"] = 2 }, STAFF, Ct);

        var edited = await _furniture.PreviewImportAsync(null, Ct);

        edited.Should().NotBeSameAs(first);
        edited!.Updated.Should().Be(0);

        // A newer release found: worked out again for it.
        var third = Release(3, Chair(xdim: 3));

        (await _furniture.PreviewImportAsync(null, Ct))!.Release.Id.Should().Be(third);

        // An older release asked for by id is its own preview.
        (await _furniture.PreviewImportAsync(next, Ct))!.Release.Id.Should().Be(next);
    }

    [Fact]
    public async Task the_servers_own_columns_are_edited_kept_through_imports_and_rolled_back()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var chairId = (await DefinitionsAsync()).Single().Id;
        var edit = await _furniture.UpdateDefinitionAsync(
            chairId,
            new JsonObject
            {
                ["logic"] = "furniture_multistate",
                ["usagepolicy"] = 2,
                ["cangroup"] = false,
                ["cansell"] = false,
                ["extradata"] = """{ "crackable": { "hits": 5 } }""",
            },
            STAFF,
            Ct
        );

        var chair = (await DefinitionsAsync()).Single();

        chair.Logic.Should().Be("furniture_multistate");
        chair.UsagePolicy.Should().Be(FurnitureUsageType.Everybody);
        chair.CanGroup.Should().BeFalse();
        chair.CanSell.Should().BeFalse();
        chair.ExtraData.Should().Contain("crackable");

        // The editor is sent them beside the furnidata, which never carries them.
        var server = JsonNode.Parse(edit!.ServerFields)!.AsObject();

        server["logic"]!.GetValue<string>().Should().Be("furniture_multistate");
        server["classname"]!.GetValue<string>().Should().Be("chair_norja");
        server["id"]!.GetValue<int>().Should().Be(30);
        JsonNode.Parse(edit.Item)!.AsObject().Should().NotContainKey("logic");

        // Habbo's next release changes the chair; the server's own columns stay the hotel's.
        await _furniture.ImportAsync(Release(2, Chair(xdim: 2)), [], STAFF, Ct);

        chair = (await DefinitionsAsync()).Single();
        chair.Width.Should().Be(2);
        chair.Logic.Should().Be("furniture_multistate");
        chair.Name.Should().Be("chair_norja");
        chair.SpriteId.Should().Be(30);

        // Rolling the edit back puts them back as they were.
        await _history.RollbackAsync(EditSetOf(chairId), STAFF, Ct);

        chair = (await DefinitionsAsync()).Single();
        chair.Logic.Should().Be("default_floor");
        chair.UsagePolicy.Should().Be(FurnitureUsageType.Controller);
        chair.CanGroup.Should().BeTrue();
        chair.ExtraData.Should().BeNull();
    }

    [Fact]
    public async Task a_server_column_it_cant_hold_or_an_identity_taken_is_refused_and_changes_nothing()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var chairId = (await DefinitionsAsync()).Single().Id;

        _db.Insert(
            new FurnitureDefinitionEntity
            {
                Id = 500,
                SpriteId = 77,
                Name = "my_table",
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                Logic = "default_floor",
                Width = 1,
                Length = 1,
                StackHeight = 1,
                CanStack = true,
                CanWalk = false,
                CanSit = false,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
            }
        );

        async Task RefusedAsync(JsonObject fields, string why)
        {
            var update = () => _furniture.UpdateDefinitionAsync(chairId, fields, STAFF, Ct);

            (await update.Should().ThrowAsync<ArgumentException>())
                .Which.Message.Should()
                .Contain(why);
        }

        await RefusedAsync(new JsonObject { ["logic"] = "", ["name"] = "Changed" }, "logic");
        await RefusedAsync(new JsonObject { ["logic"] = new string('x', 51) }, "at most 50");
        await RefusedAsync(new JsonObject { ["usagepolicy"] = 7 }, "usagepolicy");
        await RefusedAsync(new JsonObject { ["extradata"] = "[1, 2]" }, "JSON object");
        await RefusedAsync(new JsonObject { ["extradata"] = "{ not json" }, "not JSON");
        await RefusedAsync(new JsonObject { ["classname"] = "my_table" }, "my_table");
        await RefusedAsync(new JsonObject { ["id"] = 77 }, "my_table");
        await RefusedAsync(new JsonObject { ["id"] = 0 }, "above 0");

        var chair = (await DefinitionsAsync()).Single(x => x.Id == chairId);

        chair.PublicName.Should().Be("Chair");
        chair.Logic.Should().Be("default_floor");

        // A sprite id the other has under another special type is the chair's to take.
        await _furniture.UpdateDefinitionAsync(
            chairId,
            new JsonObject
            {
                ["id"] = 77,
                ["specialtype"] = 6,
                ["classname"] = "chair_ours",
            },
            STAFF,
            Ct
        );

        chair = (await DefinitionsAsync()).Single(x => x.Id == chairId);
        (chair.SpriteId, chair.Name).Should().Be((77, "chair_ours"));
    }

    private int EditSetOf(int definitionId)
    {
        using var dbCtx = _db.CreateDbContext();

        return dbCtx
            .GamedataChangeSets.AsNoTracking()
            .Where(x =>
                x.Kind == GamedataChangeKind.Edit && x.Changes!.Any(c => c.RecordId == definitionId)
            )
            .OrderByDescending(x => x.Id)
            .Select(x => x.Id)
            .First();
    }

    /// <summary>
    /// Habbo's WIRED Links boxes (2026-10) were imported on the default logic, so their windows
    /// never opened until staff set each one's logic by hand.
    /// </summary>
    [Fact]
    public async Task a_new_item_gets_the_logic_registered_under_its_classname()
    {
        var release = Release(
            1,
            Item(Chair(xdim: 1), 40, "wf_act_send_message"),
            Item(Chair(xdim: 1), 41, "wf_act_send_message*2"),
            Item(Chair(xdim: 1), 42, "wf_act_not_made_yet"),
            Chair(xdim: 1),
            Poster()
        );

        var preview = await _furniture.PreviewImportAsync(release, Ct);

        preview!
            .Items.ToDictionary(x => x.ClassName, x => x.Logic)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["wf_act_send_message"] = "wf_act_send_message",
                    ["wf_act_send_message*2"] = "wf_act_send_message",
                    ["wf_act_not_made_yet"] = "default_floor",
                    ["chair_norja"] = "default_floor",
                    ["poster"] = "default_wall",
                }
            );

        var changeSet = await _furniture.ImportAsync(release, [], STAFF, Ct);

        (await DefinitionsAsync())
            .ToDictionary(x => x.Name, x => x.Logic)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["wf_act_send_message"] = "wf_act_send_message",
                    ["wf_act_send_message*2"] = "wf_act_send_message",
                    ["wf_act_not_made_yet"] = "default_floor",
                    ["chair_norja"] = "default_floor",
                    ["poster"] = "default_wall",
                }
            );

        // The history says what it was made as.
        var made = await _history.GetChangesAsync(changeSet!.Id, Ct);

        made!
            .Value.Single(x =>
                x.Label == "wf_act_send_message"
                && x.RecordType == GamedataRecordType.FurnitureDefinition
            )
            .After.Should()
            .Contain("\"logic\":\"wf_act_send_message\"");
    }

    // Installed from nothing 2026-10-29: 206 vending machines, 226 gates, 59 teleports and 14
    // rollers arrived as plain furniture, as did the credit furni, dimmers and wheels. The client
    // knows the first four as furniture_multistate; only the furnidata's category says what they
    // are. The others' client logic is spelt otherwise than the server's key. A walk-in furni the
    // client opens by itself is plain furniture, though Habbo's test one is in the teleports.
    [Fact]
    public async Task a_new_item_takes_the_logic_its_client_category_or_client_logic_names()
    {
        _fakes.RegisterLogics([
            "default_floor",
            "default_wall",
            "gate",
            "vending_machine",
            "teleport",
            "roller",
            "exchange",
            "dice",
            "one_way_door",
        ]);
        _db.Insert(AssetFile(1, "country_gate", 61856, states: 2, logic: "furniture_multistate"));
        _db.Insert(AssetFile(2, "fridge", 61856, states: 2, logic: "furniture_multistate"));
        _db.Insert(AssetFile(3, "doorC", 61856, states: 3, logic: "furniture_multistate"));
        _db.Insert(AssetFile(4, "CF_50_goldbar", 61856, states: 1, logic: "furniture_credit"));
        _db.Insert(AssetFile(5, "edice", 61856, states: 7, logic: "furniture_dice"));
        _db.Insert(AssetFile(6, "one_way_door", 61856, states: 2, logic: "furniture_one_way_door"));
        _db.Insert(
            AssetFile(
                7,
                "change_state_on_step",
                61856,
                states: 2,
                logic: "furniture_change_state_when_step_on"
            )
        );

        var release = Release(
            1,
            Categorised(Item(Chair(xdim: 1), 40, "country_gate"), "gate"),
            Categorised(Item(Chair(xdim: 1), 41, "fridge"), "vending_machine"),
            Categorised(Item(Chair(xdim: 1), 42, "doorC"), "teleport"),
            Categorised(Item(Chair(xdim: 1), 43, "roller"), "roller"),
            Categorised(Item(Chair(xdim: 1), 44, "CF_50_goldbar"), "credit"),
            Categorised(Item(Chair(xdim: 1), 45, "edice"), "fortuna"),
            // The client logic wins over the category: a one-way door is a gate to the furnidata.
            Categorised(Item(Chair(xdim: 1), 46, "one_way_door"), "gate"),
            Categorised(Item(Chair(xdim: 1), 48, "change_state_on_step"), "teleport"),
            // A category with no logic behind it, and one of a wall item, give plain furniture.
            Categorised(Item(Chair(xdim: 1), 47, "chair_norja"), "chair"),
            Categorised(Item(Poster(), 4002, "wall_gate"), "gate")
        );

        var preview = await _furniture.PreviewImportAsync(release, Ct);

        preview!
            .Items.ToDictionary(x => x.ClassName, x => x.Logic)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["country_gate"] = "gate",
                    ["fridge"] = "vending_machine",
                    ["doorC"] = "teleport",
                    ["roller"] = "roller",
                    ["CF_50_goldbar"] = "exchange",
                    ["edice"] = "dice",
                    ["one_way_door"] = "one_way_door",
                    ["change_state_on_step"] = "default_floor",
                    ["chair_norja"] = "default_floor",
                    ["wall_gate"] = "default_wall",
                }
            );

        await _furniture.ImportAsync(release, [], STAFF, Ct);

        (await DefinitionsAsync())
            .ToDictionary(x => x.Name, x => x.Logic)
            .Should()
            .Contain(
                new Dictionary<string, string>
                {
                    ["country_gate"] = "gate",
                    ["fridge"] = "vending_machine",
                    ["CF_50_goldbar"] = "exchange",
                    ["change_state_on_step"] = "default_floor",
                    ["wall_gate"] = "default_wall",
                }
            );
    }

    // Installed from nothing 2026-10-29: a data migration had run on an empty table, so the
    // fridges the import then made handed nothing out, and the crackables held nothing.
    // The import gives a new definition the behaviour an installed pack has for it itself.
    [Fact]
    public async Task a_new_item_gets_the_behaviour_an_installed_pack_has_for_its_classname()
    {
        _fakes.RegisterLogics([.. LOGICS, "vending_machine", "crackable", "floor_hole"]);
        var release = Release(
            1,
            Categorised(Item(Chair(xdim: 1), 40, "fridge"), "vending_machine"),
            Item(Chair(xdim: 1), 41, "rare_icecream*3"),
            Item(Chair(xdim: 1), 42, "bc_gift_14days"),
            Item(Chair(xdim: 1), 43, "hole"),
            Chair(xdim: 1)
        );

        var preview = await _furniture.PreviewImportAsync(release, Ct);

        preview!
            .Items.ToDictionary(x => x.ClassName, x => x.Logic)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["fridge"] = "vending_machine",
                    ["rare_icecream*3"] = "vending_machine",
                    ["bc_gift_14days"] = "crackable",
                    ["hole"] = "floor_hole",
                    ["chair_norja"] = "default_floor",
                }
            );

        await _furniture.ImportAsync(release, [], STAFF, Ct);

        var made = (await DefinitionsAsync()).ToDictionary(x => x.Name);

        made["fridge"].Logic.Should().Be("vending_machine");
        made["fridge"].UsagePolicy.Should().Be(FurnitureUsageType.Everybody);
        made["fridge"].ExtraData.Should().Contain("\"vending\"").And.Contain("[3,4,5,6]");
        made["rare_icecream*3"].ExtraData.Should().Contain("[4]");
        made["bc_gift_14days"].Logic.Should().Be("crackable");
        made["bc_gift_14days"].TotalStates.Should().Be(3);
        made["bc_gift_14days"].ExtraData.Should().Contain("\"rewardSet\":\"bcgift_1\"");
        made["hole"].Logic.Should().Be("floor_hole");
        made["chair_norja"].Logic.Should().Be("default_floor");
        made["chair_norja"].ExtraData.Should().BeNull();
    }

    // The pet products, wired chests and contracts and badge displays were given their logic only
    // by their migrations, to the definitions a hotel had then: a new hotel imports its furniture
    // after them, and every food bowl, chest and badge display it made was plain furniture. The
    // import gives a new definition the logic its name stands for, and the rare seed and the
    // rebreed products the rarities they reach.
    [Fact]
    public async Task a_new_item_gets_the_logic_its_stock_name_stands_for()
    {
        _fakes.RegisterLogics([
            .. LOGICS,
            "pet_food",
            "wired_chest_furni",
            "badge_display",
            "monsterplant_seed",
            "pet_rebreed",
        ]);
        var release = Release(
            1,
            Item(Chair(xdim: 1), 40, "petfood1"),
            Item(Chair(xdim: 1), 41, "nest_with_view"),
            Item(Chair(xdim: 1), 42, "wf_storage_furni1"),
            Item(Chair(xdim: 1), 43, "badge_display_large"),
            Item(Chair(xdim: 1), 44, "mnstr_seed_rare"),
            Item(Chair(xdim: 1), 45, "mnstr_rebreed_2"),
            Chair(xdim: 1)
        );

        var preview = await _furniture.PreviewImportAsync(release, Ct);

        preview!
            .Items.ToDictionary(x => x.ClassName, x => x.Logic)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["petfood1"] = "pet_food",
                    ["nest_with_view"] = "default_floor",
                    ["wf_storage_furni1"] = "wired_chest_furni",
                    ["badge_display_large"] = "badge_display",
                    ["mnstr_seed_rare"] = "monsterplant_seed",
                    ["mnstr_rebreed_2"] = "pet_rebreed",
                    ["chair_norja"] = "default_floor",
                }
            );

        await _furniture.ImportAsync(release, [], STAFF, Ct);

        var made = (await DefinitionsAsync()).ToDictionary(x => x.Name);

        made["petfood1"].Logic.Should().Be("pet_food");
        made["nest_with_view"].Logic.Should().Be("default_floor");
        made["wf_storage_furni1"].Logic.Should().Be("wired_chest_furni");
        made["badge_display_large"].Logic.Should().Be("badge_display");
        made["mnstr_seed_rare"]
            .ExtraData.Should()
            .Be("""{"monsterplant_seed":{"MinRarityLevel":1}}""");
        made["mnstr_rebreed_2"].Logic.Should().Be("pet_rebreed");
        made["mnstr_rebreed_2"]
            .ExtraData.Should()
            .Be("""{"pet_rebreed":{"MinRarityLevel":6,"MaxRarityLevel":8}}""");
        made["chair_norja"].Logic.Should().Be("default_floor");
    }

    [Theory]
    [InlineData("fridge", new[] { 3, 4, 5, 6 }, true, FurnitureUsageType.Everybody)]
    [InlineData("rare_icecream*3", new[] { 4 }, true, FurnitureUsageType.Everybody)]
    [InlineData("classic7_drinkdispenser", new[] { 29, 30 }, false, FurnitureUsageType.Controller)]
    public async Task a_new_vending_definition_uses_its_known_hand_items_and_usage_policy(
        string className,
        int[] handItems,
        bool animates,
        FurnitureUsageType usage
    )
    {
        _fakes.RegisterLogics(["default_floor", "default_wall", "vending_machine"]);
        _db.Insert(AssetFile(1, HabboFurnitureFiles.AssetName(className), 61856, 2));
        var release = Release(1, Categorised(Item(Chair(1), 40, className), "vending_machine"));
        var changeSet = await _furniture.ImportAsync(release, [], STAFF, Ct);
        var definition = (await DefinitionsAsync()).Single();
        definition.Logic.Should().Be("vending_machine");
        definition.UsagePolicy.Should().Be(usage);
        var data = FurnitureExtraDataSections.Read<VendingMachineData>(
            new ExtraData(null),
            definition.ExtraData,
            VendingMachineData.SECTION,
            NullLogger.Instance
        );
        data.Should().NotBeNull();
        data!.HandItems.Should().Equal(handItems);
        data.Animates.Should().Be(animates);
        var changes = await _history.GetChangesAsync(changeSet!.Id, Ct);
        var recorded = JsonNode.Parse(
            changes!
                .Value.Single(x => x.RecordType == GamedataRecordType.FurnitureDefinition)
                .After!
        )!;
        recorded["extradata"]!.GetValue<string>().Should().Be(definition.ExtraData);
        recorded["usagepolicy"]!.GetValue<int>().Should().Be((int)usage);

        // Serve a guest through the room's use path using the persisted definition, not test defaults.
        var room = new WiredRoom(8, 8);
        var guest = room.Enter(1, 4, 3);
        var item = new RoomFloorItem
        {
            ObjectId = 60,
            OwnerId = 999,
            OwnerName = "owner",
            Definition = definition.ToSnapshot(0.01),
        };
        item.SetExtraData(null);
        item.SetPosition(3, 3);
        item.SetRotation(Rotation.East);
        item.SetLogic(
            new FurnitureVendingMachineLogic(
                room.StuffData,
                new RoomFloorItemContext(room.Harness.Room, item)
            )
        );
        room.Harness.State.ItemsById.Add(item);
        room.Map.AddItem(item);
        await room.Harness.Room.UseItemByIdAsync(
            ActionContext.CreateForPlayer(101, 1),
            60,
            param: -1,
            Ct
        );
        if (usage == FurnitureUsageType.Everybody)
            handItems.Should().Contain(guest.HandItemId);
        else
            guest.HandItemId.Should().Be(0);
        item.Logic.GetState()
            .Should()
            .Be(animates && usage == FurnitureUsageType.Everybody ? 1 : 0);
        (await _furniture.ImportAsync(release, [], STAFF, Ct)).Should().BeNull();
        (await DefinitionsAsync()).Single().ExtraData.Should().Be(definition.ExtraData);
    }

    [Fact]
    public async Task vending_defaults_require_a_known_floor_item_using_the_vending_logic()
    {
        _fakes.RegisterLogics(
            floor: ["default_floor", "vending_machine", "bling_fridge"],
            wall: ["default_wall"]
        );
        var release = Release(
            1,
            Categorised(Item(Chair(1), 40, "unknown_dispenser"), "vending_machine"),
            Categorised(Item(Chair(1), 41, "bling_fridge"), "vending_machine"),
            Categorised(Item(Poster(), 4002, "fridge"), "vending_machine")
        );
        var preview = await _furniture.PreviewImportAsync(release, Ct);
        preview!.Items.Single(x => x.ClassName == "bling_fridge").Logic.Should().Be("bling_fridge");
        preview.Items.Single(x => x.ClassName == "fridge").Logic.Should().Be("default_wall");
        await _furniture.ImportAsync(release, [], STAFF, Ct);
        var definitions = await DefinitionsAsync();
        definitions.Should().HaveCount(3);
        definitions
            .Should()
            .OnlyContain(x =>
                x.ExtraData == null && x.UsagePolicy == FurnitureUsageType.Controller
            );
        definitions.Single(x => x.Name == "unknown_dispenser").Logic.Should().Be("vending_machine");
        definitions.Single(x => x.Name == "bling_fridge").Logic.Should().Be("bling_fridge");
        definitions.Single(x => x.Name == "fridge").Logic.Should().Be("default_wall");
    }

    [Fact]
    public async Task later_imports_preserve_staff_vending_data_and_usage_policy()
    {
        _fakes.RegisterLogics(["default_floor", "default_wall", "vending_machine"]);
        await _furniture.ImportAsync(
            Release(1, Categorised(Item(Chair(1), 40, "fridge"), "vending_machine")),
            [],
            STAFF,
            Ct
        );
        var definition = (await DefinitionsAsync()).Single();
        const string custom =
            """{"vending":{"handItems":[999],"animates":false},"staff":{"label":"custom"}}""";
        await _furniture.UpdateDefinitionAsync(
            definition.Id,
            new JsonObject
            {
                ["usagepolicy"] = (int)FurnitureUsageType.Nobody,
                ["extradata"] = custom,
            },
            STAFF,
            Ct
        );
        await _furniture.ImportAsync(
            Release(2, Categorised(Item(Chair(2), 40, "fridge"), "vending_machine")),
            [],
            STAFF,
            Ct
        );
        definition = (await DefinitionsAsync()).Single();
        definition.Width.Should().Be(2);
        definition.UsagePolicy.Should().Be(FurnitureUsageType.Nobody);
        definition.ExtraData.Should().Be(custom);
    }

    /// <summary>
    /// A definition the hotel has keeps its logic, whether staff chose it or it is still the
    /// default an earlier import gave it: the logic column is the hotel's.
    /// </summary>
    [Fact]
    public async Task a_definition_the_hotel_has_keeps_its_logic_through_an_import()
    {
        _db.Insert(Definition(41, "wf_act_send_message*2"));

        await _furniture.ImportAsync(
            Release(1, Item(Chair(xdim: 1), 40, "wf_act_send_message")),
            [],
            STAFF,
            Ct
        );

        var sendId = (await DefinitionsAsync()).Single(x => x.Name == "wf_act_send_message").Id;

        await _furniture.UpdateDefinitionAsync(
            sendId,
            new JsonObject { ["logic"] = "my_own_logic" },
            STAFF,
            Ct
        );

        var next = Release(
            2,
            Item(Chair(xdim: 2), 40, "wf_act_send_message"),
            Item(Chair(xdim: 2), 41, "wf_act_send_message*2")
        );
        var preview = await _furniture.PreviewImportAsync(next, Ct);

        preview!.Items.Should().OnlyContain(x => x.Action != FurnitureImportAction.Add);
        preview.Items.Should().OnlyContain(x => x.Logic == null);

        await _furniture.ImportAsync(next, [], STAFF, Ct);

        var definitions = await DefinitionsAsync();

        definitions.Single(x => x.Id == sendId).Width.Should().Be(2);
        definitions
            .ToDictionary(x => x.Name, x => x.Logic)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["wf_act_send_message"] = "my_own_logic",
                    ["wf_act_send_message*2"] = "default_floor",
                }
            );
    }

    /// <summary>
    /// Habbo's number for an item is the hotel's too, unless a furni of the hotel's own has it:
    /// then the item gets one of the hotel's own, far above any Habbo will use.
    /// </summary>
    [Fact]
    public async Task a_habbo_id_the_hotel_uses_for_its_own_furniture_gives_the_new_item_one_of_the_hotels()
    {
        _db.Insert(Definition(30, "my_own_chair"));

        await _furniture.ImportAsync(
            Release(1, Chair(xdim: 1), Item(Chair(xdim: 1), 31, "lamp"), Poster()),
            [],
            STAFF,
            Ct
        );

        (await DefinitionsAsync())
            .Select(x => (x.Name, x.SpriteId))
            .Should()
            .BeEquivalentTo([
                ("my_own_chair", 30),
                ("chair_norja", 50_000),
                ("lamp", 31),
                ("poster", 4001),
            ]);
    }

    /// <summary>
    /// A furni the hotel made, of a classname Habbo adds in a later release, is not Habbo's item:
    /// the import leaves it out and says so, where it used to write Habbo's values over it.
    /// </summary>
    [Fact]
    public async Task a_hotel_classname_habbo_adds_later_is_reported_and_not_merged()
    {
        await _furniture.ImportAsync(Release(1, Poster()), [], STAFF, Ct);
        _db.Insert(Definition(50_000, "chair_norja", id: 500));

        var next = Release(2, Poster(), Chair(xdim: 2));
        var preview = await _furniture.PreviewImportAsync(next, Ct);

        (preview!.Clashes, preview.Added, preview.Updated).Should().Be((1, 0, 0));

        var clash = preview.Items.Should().ContainSingle().Subject;

        (clash.Action, clash.ClassName, clash.DefinitionId)
            .Should()
            .Be((FurnitureImportAction.Clash, "chair_norja", 500));
        clash.Fields.Should().Contain(x => x.Field == "xdim" && x.Incoming == "2");

        await _furniture.ImportAsync(next, [], STAFF, Ct);

        var mine = (await DefinitionsAsync()).Single(x => x.Id == 500);

        (mine.Width, mine.CanSit, mine.PublicName).Should().Be((1, false, null));
        (await HabboRecordsAsync()).Should().Equal("poster");

        // It is still a clash in the release after: nothing took it as Habbo's.
        (
            await _furniture.PreviewImportAsync(
                Release(3, Poster(), Chair(xdim: 2, name: "Dining Chair")),
                Ct
            )
        )!
            .Clashes.Should()
            .Be(1);
    }

    /// <summary>
    /// Taking a clash as Habbo's is the first import of a definition the hotel already had: what
    /// only the furnidata holds becomes Habbo's, the server's columns stay the hotel's, and later
    /// releases reach it as they reach any of Habbo's furni.
    /// </summary>
    [Fact]
    public async Task a_clash_staff_take_as_habbos_is_merged_and_is_habbos_from_then_on()
    {
        await _furniture.ImportAsync(Release(1, Poster()), [], STAFF, Ct);
        _db.Insert(Definition(50_000, "chair_norja", id: 500));

        await _furniture.ImportAsync(Release(2, Poster(), Chair(xdim: 2)), [500], STAFF, Ct);

        var chair = (await DefinitionsAsync()).Single(x => x.Id == 500);

        (chair.Width, chair.CanSit, chair.PublicName).Should().Be((1, false, "Chair"));
        (await HabboRecordsAsync()).Should().Equal("chair_norja", "poster");

        var later = await _furniture.PreviewImportAsync(
            Release(3, Poster(), Chair(xdim: 2, name: "Dining Chair")),
            Ct
        );

        (later!.Clashes, later.Updated).Should().Be((0, 1));
    }

    /// <summary>
    /// A hotel that has taken no release yet (one copied from another emulator, say) has only
    /// definitions of its own, and the first release's items are those furni.
    /// </summary>
    [Fact]
    public async Task a_hotel_with_no_habbo_release_yet_takes_its_definitions_as_habbos()
    {
        _db.Insert(Definition(50_000, "chair_norja", id: 500));

        var first = Release(1, Chair(xdim: 2));

        (await _furniture.PreviewImportAsync(first, Ct))!.Clashes.Should().Be(0);

        await _furniture.ImportAsync(first, [], STAFF, Ct);

        (await DefinitionsAsync()).Single().PublicName.Should().Be("Chair");
        (await HabboRecordsAsync()).Should().Equal("chair_norja");
    }

    /// <summary>A definition that is Habbo's item in every field Habbo gives is no clash to ask about.</summary>
    [Fact]
    public async Task a_hotel_definition_that_equals_habbos_item_is_taken_as_habbos_without_asking()
    {
        await _furniture.ImportAsync(Release(1, Poster(), Chair(xdim: 1)), [], STAFF, Ct);

        // The chair as a hotel would have made it itself: the same furni, with no record of Habbo's.
        await using (var dbCtx = await _db.CreateDbContextAsync(Ct))
            await dbCtx
                .HabboFurniture.Where(x => x.ClassName == "chair_norja")
                .ExecuteDeleteAsync(Ct);

        var next = Release(2, Poster(), Chair(xdim: 1), Item(Chair(xdim: 1), 31, "lamp"));

        (await _furniture.PreviewImportAsync(next, Ct))!.Clashes.Should().Be(0);

        await _furniture.ImportAsync(next, [], STAFF, Ct);

        (await HabboRecordsAsync()).Should().Equal("chair_norja", "lamp", "poster");
    }

    [Fact]
    public async Task rolling_an_import_back_removes_what_it_made_and_restores_what_it_changed()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var second = await _furniture.ImportAsync(
            Release(2, Chair(xdim: 2), Poster()),
            [],
            STAFF,
            Ct
        );

        var result = await _history.RollbackAsync(second!.Id, STAFF, Ct);

        result!.Skipped.Should().BeEmpty();

        var definitions = await DefinitionsAsync();

        definitions.Should().ContainSingle().Which.Width.Should().Be(1);

        // Habbo's item is as the first import left it, so the next import sees Habbo's change again.
        var again = await _furniture.PreviewImportAsync(null, Ct);

        again!.Updated.Should().Be(1);
        again.Added.Should().Be(1);
    }

    [Fact]
    public async Task a_rollback_keeps_what_was_changed_again_since_and_cant_be_repeated()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var second = await _furniture.ImportAsync(Release(2, Chair(xdim: 2)), [], STAFF, Ct);
        var chairId = (await DefinitionsAsync()).Single().Id;

        await _furniture.UpdateDefinitionAsync(chairId, new JsonObject { ["xdim"] = 4 }, STAFF, Ct);

        var result = await _history.RollbackAsync(second!.Id, STAFF, Ct);

        result!.Skipped.Should().Contain(x => x.Contains("xdim"));
        (await DefinitionsAsync()).Single().Width.Should().Be(4);

        var again = () => _history.RollbackAsync(second.Id, STAFF, Ct);

        await again.Should().ThrowAsync<InvalidOperationException>();
    }

    // One field of all 18,000 items once changed in a release, and the history kept both whole
    // versions of each: 20 MB of it for that import alone.
    [Fact]
    public async Task an_import_records_only_the_fields_of_habbos_items_that_changed()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var next = Chair(xdim: 2);

        next.Remove("adurl");
        next["canrelink"] = true;

        var second = await _furniture.ImportAsync(Release(2, next), [], STAFF, Ct);
        var change = (await _history.GetChangesAsync(second!.Id, Ct))!.Value.Single(x =>
            x.RecordType == GamedataRecordType.HabboFurniture
        );

        // A field Habbo dropped is only before, and one it added only after.
        Same(change.Before, new JsonObject { ["xdim"] = 1, ["adurl"] = "" });
        Same(change.After, new JsonObject { ["xdim"] = 2, ["canrelink"] = true });

        (await _history.RollbackAsync(second.Id, STAFF, Ct))!.Skipped.Should().BeEmpty();
        Same(await HabboRecordAsync(), Chair(xdim: 1));
    }

    [Fact]
    public async Task a_rollback_leaves_the_fields_of_habbos_items_a_later_import_took_in()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1, name: "One")), [], STAFF, Ct);

        var second = await _furniture.ImportAsync(
            Release(2, Chair(xdim: 2, name: "Two")),
            [],
            STAFF,
            Ct
        );

        await _furniture.ImportAsync(Release(3, Chair(xdim: 2, name: "Three")), [], STAFF, Ct);

        var result = await _history.RollbackAsync(second!.Id, STAFF, Ct);

        result!.Skipped.Should().Contain("chair_norja: Habbo's name was taken in again since.");

        // The hotel's and Habbo's agree on each, so the next import offers Habbo's width again.
        Same(await HabboRecordAsync(), Chair(xdim: 1, name: "Three"));
        (await _furniture.PreviewImportAsync(null, Ct))!
            .Items.Single()
            .Fields.Should()
            .ContainSingle()
            .Which.Should()
            .Match<Turbo.Primitives.Gamedata.Snapshots.FurnitureFieldChange>(x =>
                x.Field == "xdim" && !x.Kept
            );
    }

    [Fact]
    public async Task a_set_recorded_with_habbos_items_whole_still_rolls_back()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var second = await _furniture.ImportAsync(Release(2, Chair(xdim: 2)), [], STAFF, Ct);

        await using (var dbCtx = await _db.CreateDbContextAsync(Ct))
            await dbCtx
                .GamedataChanges.Where(x =>
                    x.ChangeSetEntityId == second!.Id
                    && x.RecordType == GamedataRecordType.HabboFurniture
                )
                .ExecuteUpdateAsync(
                    x =>
                        x.SetProperty(c => c.Before, Chair(1).ToJsonString())
                            .SetProperty(c => c.After, Chair(2).ToJsonString()),
                    Ct
                );

        (await _history.RollbackAsync(second!.Id, STAFF, Ct))!.Skipped.Should().BeEmpty();
        Same(await HabboRecordAsync(), Chair(xdim: 1));
    }

    private static void Same(string? json, JsonObject expected) =>
        JsonNode
            .DeepEquals(JsonNode.Parse(json!), expected)
            .Should()
            .BeTrue("{0} is {1}", json, expected.ToJsonString());

    /// <summary>Habbo's only item as the hotel last took it in.</summary>
    private async Task<string> HabboRecordAsync()
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        return (await dbCtx.HabboFurniture.AsNoTracking().SingleAsync(Ct)).Data;
    }

    [Fact]
    public async Task habbos_values_can_be_put_back_over_the_hotels_and_rolled_back()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1), Poster()), [], STAFF, Ct);

        var chairId = (await DefinitionsAsync()).Single(x => x.Name == "chair_norja").Id;

        await _furniture.UpdateDefinitionAsync(
            chairId,
            new JsonObject
            {
                ["canputstuffon"] = true,
                ["recyclable"] = false,
                ["name"] = "Throne",
            },
            STAFF,
            Ct
        );

        var preview = await _furniture.PreviewHabboValuesAsync(
            ["canputstuffon", "recyclable"],
            null,
            Ct
        );

        preview.Definitions.Should().Be(1);
        preview.ByField.Should().Contain("canputstuffon", 1).And.Contain("recyclable", 1);

        var changeSet = await _furniture.TakeHabboValuesAsync(
            ["canputstuffon", "recyclable"],
            null,
            STAFF,
            Ct
        );

        changeSet!.Kind.Should().Be(GamedataChangeKind.HabboValues);

        var chair = (await DefinitionsAsync()).Single(x => x.Id == chairId);

        chair.CanStack.Should().BeFalse();
        chair.CanRecycle.Should().BeTrue();
        // A field not chosen keeps the hotel's value.
        chair.PublicName.Should().Be("Throne");

        await _history.RollbackAsync(changeSet.Id, STAFF, Ct);

        chair = (await DefinitionsAsync()).Single(x => x.Id == chairId);
        chair.CanStack.Should().BeTrue();
        chair.CanRecycle.Should().BeFalse();
    }

    [Fact]
    public async Task habbos_values_are_put_back_on_the_furniture_picked_alone()
    {
        await _furniture.ImportAsync(Release(1, Chair(xdim: 1), Poster()), [], STAFF, Ct);

        var ids = (await DefinitionsAsync()).ToDictionary(x => x.Name, x => x.Id);

        foreach (var id in ids.Values)
            await _furniture.UpdateDefinitionAsync(
                id,
                new JsonObject { ["name"] = "Ours" },
                STAFF,
                Ct
            );

        var picked = new[] { ids["chair_norja"] };

        (await _furniture.PreviewHabboValuesAsync(["name"], null, Ct)).Definitions.Should().Be(2);
        (await _furniture.PreviewHabboValuesAsync(["name"], picked, Ct)).Definitions.Should().Be(1);
        (await _furniture.PreviewHabboValuesAsync(["name"], [], Ct)).Definitions.Should().Be(0);

        var changeSet = await _furniture.TakeHabboValuesAsync(["name"], picked, STAFF, Ct);

        changeSet!.ChangeCount.Should().Be(1);

        var names = (await DefinitionsAsync()).ToDictionary(x => x.Id, x => x.PublicName);

        names[ids["chair_norja"]].Should().NotBe("Ours");
        names.Where(x => x.Key != ids["chair_norja"]).Should().OnlyContain(x => x.Value == "Ours");
    }

    [Fact]
    public async Task the_states_its_file_gives_reach_the_definition_and_the_hotels_own_are_kept()
    {
        // The chair's file, read before: two states.
        _db.Insert(AssetFile(1, "chair_norja", 61856, states: 2));

        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        var chair = (await DefinitionsAsync()).Single();

        chair.TotalStates.Should().Be(2);

        // The hotel gives it four; Habbo's next revision of the file says three.
        await _furniture.UpdateDefinitionAsync(
            chair.Id,
            new JsonObject { ["states"] = 4 },
            STAFF,
            Ct
        );
        _db.Insert(AssetFile(2, "chair_norja", 70000, states: 3));

        var next = Chair(xdim: 1);

        next["revision"] = 70000;

        var preview = await _furniture.PreviewImportAsync(Release(2, next), Ct);

        preview!.Items.Single().Fields.Should().Contain(x => x.Field == "states" && x.Kept);

        await _furniture.ImportAsync(2, [], STAFF, Ct);

        (await DefinitionsAsync()).Single().TotalStates.Should().Be(4);
    }

    [Fact]
    public async Task the_directions_its_file_gives_reach_a_definition_the_hotel_already_had()
    {
        // The hotel's chair, from before definitions held directions; its file faces it 0, 2, 4
        // and 6.
        _db.Insert(Definition(30, "chair_norja"));
        _db.Insert(AssetFile(1, "chair_norja", 61856, states: 2, directions: [0, 2, 4, 6]));

        await _furniture.ImportAsync(Release(1, Chair(xdim: 1)), [], STAFF, Ct);

        (await DefinitionsAsync()).Single().Directions.Should().Equal(0, 2, 4, 6);
    }

    [Fact]
    public async Task the_letter_e_faces_the_ways_habbos_server_lets_it_not_its_files_third()
    {
        // The letter E's file draws 0, 2 and 3; Habbo's server lets it face 0 and 2, as every
        // other letter (official client capture 2026-12-21).
        _db.Insert(AssetFile(1, "bc_alpha1_e", 61856, states: 1, directions: [0, 2, 3]));

        await _furniture.ImportAsync(
            Release(1, Item(Chair(xdim: 1), 3001, "bc_alpha1_e")),
            [],
            STAFF,
            Ct
        );

        (await DefinitionsAsync()).Single().Directions.Should().Equal(0, 2);
    }

    [Fact]
    public async Task habbos_values_fill_the_directions_of_a_definition_from_its_file_before_an_import()
    {
        // The hotel's chair, from before definitions held directions, and its file, read before
        // and holding them; Habbo's release is checked, not taken in.
        _db.Insert(Definition(30, "chair_norja"));
        _db.Insert(AssetFile(1, "chair_norja", 61856, states: 2, directions: [0, 2, 4, 6]));
        Release(1, Chair(xdim: 1));

        var preview = await _furniture.PreviewHabboValuesAsync(["directions"], null, Ct);

        preview.ByField.Should().Contain("directions", 1);

        var changeSet = await _furniture.TakeHabboValuesAsync(["directions"], null, STAFF, Ct);

        (await DefinitionsAsync()).Single().Directions.Should().Equal(0, 2, 4, 6);

        await _history.RollbackAsync(changeSet!.Id, STAFF, Ct);

        (await DefinitionsAsync()).Single().Directions.Should().BeNull();
    }

    [Fact]
    public async Task a_file_not_read_yet_leaves_states_alone_and_is_counted_to_read()
    {
        _db.Insert(Definition(30, "chair_norja"));

        var preview = await _furniture.PreviewImportAsync(Release(1, Chair(xdim: 1)), Ct);

        preview!.FilesToRead.Should().Be(1);
        preview.Items.SelectMany(x => x.Fields).Should().NotContain(x => x.Field == "states");
    }

    [Theory]
    [InlineData(false, 0)] // Habbo has no file, or it doesn't read: settled until its revision changes
    [InlineData(true, 1)] // its download failed: tried again
    public async Task a_file_that_failed_is_read_again_only_when_that_may_pass(
        bool retry,
        int toRead
    )
    {
        _db.Insert(
            new HabboFurnitureAssetEntity
            {
                AssetName = "chair_norja",
                Revision = 61856,
                Error = "Habbo has no file at its address.",
                Retry = retry,
            }
        );

        var preview = await _furniture.PreviewImportAsync(Release(1, Chair(xdim: 1)), Ct);

        preview!.FilesToRead.Should().Be(toRead);
    }

    [Fact]
    public async Task habbos_values_refuse_a_field_no_definition_holds()
    {
        var take = () => _furniture.TakeHabboValuesAsync(["offerid"], null, STAFF, Ct);

        await take.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task an_edit_refuses_a_field_a_definition_does_not_hold()
    {
        await _furniture.ImportAsync(Release(1, Poster()), [], STAFF, Ct);

        var posterId = (await DefinitionsAsync()).Single().Id;
        var edit = () =>
            _furniture.UpdateDefinitionAsync(posterId, new JsonObject { ["xdim"] = 2 }, STAFF, Ct);

        await edit.Should().ThrowAsync<ArgumentException>();
    }

    private async Task<List<string>> HabboRecordsAsync()
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        return await dbCtx
            .HabboFurniture.AsNoTracking()
            .Select(x => x.ClassName)
            .OrderBy(x => x)
            .ToListAsync(Ct);
    }

    private async Task<List<FurnitureDefinitionEntity>> DefinitionsAsync()
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        return await dbCtx.FurnitureDefinitions.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct);
    }

    private int Release(int id, params JsonObject[] items)
    {
        var floor = new JsonArray();
        var wall = new JsonArray();

        foreach (var item in items)
            (item.ContainsKey("xdim") ? floor : wall).Add(item);

        var data = Encoding.UTF8.GetBytes(
            new JsonObject
            {
                ["roomitemtypes"] = new JsonObject { ["furnitype"] = floor },
                ["wallitemtypes"] = new JsonObject { ["furnitype"] = wall },
            }.ToJsonString()
        );

        _db.Insert(
            new HabboReleaseEntity
            {
                Id = id,
                Domain = "com",
                Revision = $"PRODUCTION-{id}",
                FurnitureDataHash = GamedataBytes.Hash(data),
                FurnitureData = GamedataBytes.Compress(data),
                FurnitureCount = items.Length,
                CheckedAt = DateTime.UtcNow,
            }
        );

        return id;
    }

    private static JsonObject Chair(int xdim, string name = "Chair") =>
        new()
        {
            ["id"] = 30,
            ["classname"] = "chair_norja",
            ["revision"] = 61856,
            ["category"] = "chair",
            ["defaultdir"] = 0,
            ["xdim"] = xdim,
            ["ydim"] = 1,
            ["partcolors"] = new JsonObject { ["color"] = new JsonArray("#ffffff", "#F7EBBC") },
            ["name"] = name,
            ["description"] = "Sleek and chic",
            ["adurl"] = "",
            ["offerid"] = 18,
            ["buyout"] = true,
            ["rentofferid"] = -1,
            ["rentbuyout"] = false,
            ["bc"] = true,
            ["excludeddynamic"] = false,
            ["bcofferid"] = 18,
            ["customparams"] = "",
            ["specialtype"] = 1,
            ["canstandon"] = false,
            ["cansiton"] = true,
            ["canlayon"] = false,
            ["canputstuffon"] = false,
            ["height"] = 1.1125,
            ["furniline"] = "iced",
            ["environment"] = "",
            ["rare"] = false,
            ["tradeable"] = true,
            ["recyclable"] = true,
        };

    private static JsonObject Item(JsonObject item, int id, string className)
    {
        item["id"] = id;
        item["classname"] = className;

        return item;
    }

    private static JsonObject Poster() =>
        new()
        {
            ["id"] = 4001,
            ["classname"] = "poster",
            ["revision"] = 45508,
            ["category"] = "wall_decoration",
            ["name"] = "Poster",
            ["description"] = "",
            ["adurl"] = null,
            ["specialtype"] = 6,
            ["furniline"] = "",
            ["environment"] = "",
            ["rare"] = false,
            ["tradeable"] = true,
            ["recyclable"] = true,
            ["offerid"] = -1,
            ["buyout"] = false,
            ["rentofferid"] = -1,
            ["rentbuyout"] = false,
            ["bc"] = false,
            ["excludeddynamic"] = false,
            ["bcofferid"] = -1,
        };

    private static JsonObject Categorised(JsonObject item, string category)
    {
        item["category"] = category;

        return item;
    }

    private static HabboFurnitureAssetEntity AssetFile(
        int id,
        string asset,
        int revision,
        int states,
        string? logic = null,
        List<int>? directions = null
    ) =>
        new()
        {
            Id = id,
            AssetName = asset,
            Revision = revision,
            States = states,
            LogicType = logic,
            Directions = directions,
        };

    private static FurnitureDefinitionEntity Definition(int spriteId, string name, int id = 1) =>
        new()
        {
            Id = id,
            SpriteId = spriteId,
            Name = name,
            ProductType = ProductType.Floor,
            FurniCategory = FurnitureCategory.Default,
            Logic = "default_floor",
            Width = 1,
            Length = 1,
            StackHeight = 1,
            CanStack = true,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = true,
            CanTrade = true,
            CanGroup = true,
            CanSell = true,
        };
}
