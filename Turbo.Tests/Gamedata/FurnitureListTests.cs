using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Admin.Api.Contracts;
using Turbo.Catalog.Providers;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Habbo;
using Turbo.Habbo;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Sound;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The furniture list the panel shows every definition in, each with its tags: the hotel's own,
/// Habbo's update waiting, edited here, without a bundle (or with one that failed or is behind
/// Habbo's), and sold nowhere players can reach. The tags follow what changes them.
/// </summary>
public sealed class FurnitureListTests : IDisposable
{
    private static readonly PlayerId STAFF = new(7);

    private const int PAGE = 2;
    private const int SOFA = 900;

    private readonly SentCommands _sent = new();
    private readonly SqliteDb _db;
    private readonly Fakes _fakes = new();
    private readonly GamedataFurnitureService _furniture;
    private int _bundles;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FurnitureListTests()
    {
        _db = new SqliteDb(_sent);

        var config = Options.Create(new GamedataConfig());
        var definitions = _fakes.Create<IFurnitureDefinitionProvider>();
        var offers = new FurnitureOfferCatalog(
            new CatalogSnapshotProvider<NormalCatalog>(
                _db,
                NullLogger<ICatalogSnapshotProvider<NormalCatalog>>.Instance,
                definitions,
                CatalogType.Normal
            ),
            new CatalogSnapshotProvider<BuildersClubCatalog>(
                _db,
                NullLogger<ICatalogSnapshotProvider<BuildersClubCatalog>>.Instance,
                definitions,
                CatalogType.BuildersClub
            )
        );
        var habboItems = new HabboReleaseItems(_db, config);
        var furnitureFiles = new HabboFurnitureFiles(
            _db,
            config,
            new HabboGamedataClient(
                _fakes.Create<System.Net.Http.IHttpClientFactory>(),
                NullLogger<HabboGamedataClient>.Instance
            ),
            NullLogger<HabboFurnitureFiles>.Instance
        );

        _fakes.RegisterLogics([]);
        _furniture = new GamedataFurnitureService(
            _db,
            config,
            definitions,
            _fakes.Create<IGamedataFileService>(),
            offers,
            habboItems,
            furnitureFiles,
            new FurnitureStatusIndex(
                _db,
                habboItems,
                furnitureFiles,
                offers,
                _fakes.Create<IRoomObjectLogicProvider>()
            ),
            new GamedataWriteLock(),
            _fakes.Create<IRoomObjectLogicProvider>(),
            _fakes.Create<IAssetBundleStore>(),
            TimeProvider.System,
            NullLogger<GamedataFurnitureService>.Instance
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task each_definition_is_tagged_with_what_it_lacks_and_what_waits_for_it()
    {
        await _furniture.ImportAsync(
            Release(1, Floor(30, "chair_norja", "Chair"), Floor(31, "lamp", "Lamp"), Poster()),
            STAFF,
            Ct
        );

        var ids = await IdsAsync();

        // The hotel's own sofa, its bundle failed; and a catalog that sells the chair alone and
        // the lamp only in a pack with it. The sofa's offer is hidden, so it is sold nowhere.
        _db.Insert(OwnSofa());
        _db.Insert(CatalogFixture.Page(1, null, "root"));
        _db.Insert(CatalogFixture.Page(PAGE, 1, "Furniture"));
        Offer(100, visible: true, ids["chair_norja"]);
        Offer(101, visible: true, ids["lamp"], ids["chair_norja"]);
        Offer(102, visible: false, SOFA);
        Bundle("chair_norja", revision: "61856");
        Bundle("lamp", revision: "99");
        Bundle("poster5", revision: "45508");
        Bundle("my_sofa", revision: null, error: "It would not convert.");

        (await TagsAsync())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, FurnitureTag[]>
                {
                    ["chair_norja"] = [],
                    ["lamp"] = [FurnitureTag.BundleOutdated],
                    // One poster item, drawn from each poster's own bundle.
                    ["poster"] = [FurnitureTag.NotSold],
                    ["my_sofa"] =
                    [
                        FurnitureTag.HotelOwn,
                        FurnitureTag.NoBundle,
                        FurnitureTag.BundleFailed,
                        FurnitureTag.NotSold,
                    ],
                },
                o => o.WithStrictOrdering()
            );

        // The hotel changes the chair's name; Habbo's next release changes the lamp's.
        await _furniture.UpdateDefinitionAsync(
            ids["chair_norja"],
            new JsonObject { ["name"] = "Our chair" },
            STAFF,
            Ct
        );
        Release(2, Floor(30, "chair_norja", "Chair"), Floor(31, "lamp", "Bright lamp"), Poster());

        var tags = await TagsAsync();

        tags["chair_norja"].Should().Equal(FurnitureTag.Edited);
        tags["lamp"].Should().Equal(FurnitureTag.HabboUpdate, FurnitureTag.BundleOutdated);

        // Each definition says what its bundle is, so the list shows bundles beside furniture.
        var listed = (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.ToDictionary(x =>
            x.ClassName
        );

        listed["chair_norja"]
            .Should()
            .Match<Turbo.Primitives.Gamedata.Snapshots.FurnitureListItem>(x =>
                x.BundleRevision == "61856"
                && x.BundleSize == 10
                && x.BundleSource == AssetBundleSource.Habbo
            );
        listed["my_sofa"]
            .Should()
            .Match<Turbo.Primitives.Gamedata.Snapshots.FurnitureListItem>(x =>
                x.BundleRevision == null && x.BundleSize == null && x.BundleSource == null
            );

        var detail = await _furniture.GetDefinitionAsync(ids["chair_norja"], Ct);

        detail!.Tags.Should().Equal(FurnitureTag.Edited);
        detail.AssetName.Should().Be("chair_norja");
    }

    [Fact]
    public async Task the_poster_item_says_how_many_poster_bundles_it_is_drawn_from()
    {
        // The client loads no poster.swf: each placed poster loads poster<id>.
        await _furniture.ImportAsync(
            Release(1, Floor(30, "chair_norja", "Chair"), Poster()),
            STAFF,
            Ct
        );
        Bundle("chair_norja", revision: "61856");
        Bundle("poster5", revision: "45508");
        Bundle("poster12", revision: "45508");
        Bundle("poster83", revision: "45508", error: "Habbo has no file at its address.");

        var ids = await IdsAsync();
        var listed = (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.ToDictionary(x =>
            x.ClassName
        );

        listed["poster"]
            .Should()
            .Match<Turbo.Primitives.Gamedata.Snapshots.FurnitureListItem>(x =>
                x.Posters == 2 && x.BundleSize == null && !x.Tags.Contains(FurnitureTag.NoBundle)
            );
        listed["chair_norja"].Posters.Should().BeNull();
        (await _furniture.GetDefinitionAsync(ids["poster"], Ct))!.Posters.Should().Be(2);
        (await _furniture.GetDefinitionAsync(ids["chair_norja"], Ct))!.Posters.Should().BeNull();
    }

    [Fact]
    public async Task the_old_sticky_pad_is_drawn_from_the_bundle_the_client_loads_it_by()
    {
        _db.Insert(OnTheWall(Own(3, "post.it", "default_wall")));
        Bundle("post_it", revision: "75025");

        var listed = (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.Single();
        var detail = await _furniture.GetDefinitionAsync(3, Ct);

        listed.AssetName.Should().Be("post_it");
        listed.BundleSize.Should().Be(10);
        detail!.AssetName.Should().Be("post_it");
    }

    [Fact]
    public async Task the_definition_the_editor_opens_carries_its_directions_and_every_other_field()
    {
        // The response left the directions out, so the editor showed every furni's as empty and
        // flagged them all as differing from Habbo's.
        var chair = Own(3, "chair_norja", "default_floor");
        chair.Directions = [0, 2, 4, 6];
        _db.Insert(chair);

        var detail = await _furniture.GetDefinitionAsync(3, Ct);
        var json = JsonSerializer
            .SerializeToNode(FurnitureDefinitionResponse.From(detail!), JsonSerializerOptions.Web)!
            .AsObject();

        json["directions"]!.AsArray().Select(x => x!.GetValue<int>()).Should().Equal(0, 2, 4, 6);
        typeof(Turbo.Primitives.Gamedata.Snapshots.FurnitureDefinitionDetail)
            .GetProperties()
            .Select(x => JsonNamingPolicy.CamelCase.ConvertName(x.Name))
            .Should()
            .BeSubsetOf(json.Select(x => x.Key));
    }

    [Fact]
    public async Task the_list_is_found_by_words_kind_id_and_tag_with_each_tag_counted()
    {
        await _furniture.ImportAsync(
            Release(1, Floor(30, "chair_norja", "Chair"), Floor(31, "lamp", "Lamp"), Poster()),
            STAFF,
            Ct
        );
        _db.Insert(OwnSofa());

        var all = await _furniture.ListAsync(null, null, null, 0, Ct);

        all.Items.Select(x => x.ClassName)
            .Should()
            .Equal("chair_norja", "lamp", "my_sofa", "poster");
        all.Total.Should().Be(4);
        all.Searched.Should().Be(4);
        all.TagCounts[FurnitureTag.NotSold].Should().Be(4);
        all.TagCounts[FurnitureTag.HotelOwn].Should().Be(1);
        all.TagCounts.Should().NotContainKey(FurnitureTag.HabboUpdate);

        (await _furniture.ListAsync("SOFA", null, null, 0, Ct))
            .Items.Select(x => x.ClassName)
            .Should()
            .Equal("my_sofa");
        (await _furniture.ListAsync("bright", null, null, 0, Ct)).Items.Should().BeEmpty();
        (await _furniture.ListAsync("31", null, null, 0, Ct))
            .Items.Should()
            .ContainSingle()
            .Which.ClassName.Should()
            .Be("lamp");
        (await _furniture.ListAsync(null, ProductType.Wall, null, 0, Ct))
            .Items.Select(x => x.ClassName)
            .Should()
            .Equal("poster");

        // A tag narrows the list; the counts stay those of everything the words found.
        var own = await _furniture.ListAsync(null, null, FurnitureTag.HotelOwn, 0, Ct);

        own.Items.Select(x => x.ClassName).Should().Equal("my_sofa");
        own.Total.Should().Be(1);
        own.Searched.Should().Be(4);
        own.TagCounts[FurnitureTag.NotSold].Should().Be(4);
    }

    // Opening the library after a restart parsed every one of Habbo's last values (10 MB) and read
    // everything its asset files said, and none of it changed the list of a hotel that has Habbo's.
    [Fact]
    public async Task habbos_last_values_are_read_only_for_furniture_that_differs()
    {
        await _furniture.ImportAsync(
            Release(1, Floor(30, "chair_norja", "Chair"), Floor(31, "lamp", "Lamp")),
            STAFF,
            Ct
        );

        var ids = await IdsAsync();

        // Another list than the one kept since: a row more.
        _db.Insert(OwnSofa());
        _sent.Clear();

        (await TagsAsync()).Values.Should().NotContain(x => x.Contains(FurnitureTag.Edited));
        _sent.Reading("habbo_furniture").Should().BeEmpty();
        _sent
            .Reading("habbo_furniture_assets")
            .Should()
            .NotContain(x => x.Contains("\"info\"", StringComparison.Ordinal));

        await _furniture.UpdateDefinitionAsync(
            ids["lamp"],
            new JsonObject { ["name"] = "Our lamp" },
            STAFF,
            Ct
        );

        (await TagsAsync())["lamp"].Should().Contain(FurnitureTag.Edited);
        _sent.Reading("habbo_furniture").Should().NotBeEmpty();
    }

    [Fact]
    public async Task every_page_of_a_search_is_picked_by_its_ids_in_the_lists_order()
    {
        await _furniture.ImportAsync(
            Release(
                1,
                [
                    .. Enumerable
                        .Range(0, 70)
                        .Select(x => Floor(100 + x, $"chair_{x:D2}", "Chair")),
                    Floor(31, "lamp", "Lamp"),
                    Poster(),
                ]
            ),
            STAFF,
            Ct
        );
        _db.Insert(OwnSofa());

        var chairs = await _furniture.ListAsync("chair", null, null, 0, Ct);
        var ids = await _furniture.ListIdsAsync("chair", null, null, Ct);

        chairs.Items.Length.Should().BeLessThan(chairs.Total);
        ids.Should().HaveCount(chairs.Total).And.OnlyHaveUniqueItems();
        ids.Take(chairs.Items.Length).Should().Equal(chairs.Items.Select(x => x.Id));
        (await _furniture.ListIdsAsync(null, null, FurnitureTag.HotelOwn, Ct)).Should().Equal(SOFA);
        (await _furniture.ListIdsAsync(null, ProductType.Wall, null, Ct)).Should().ContainSingle();
    }

    // Live 2026-10-26: guild_forum and the gld_* furniture kept default_floor (made before
    // definitions took the logic registered under their classname), so the forum terminal was
    // sold as plain furniture and opened no forum. The list flags each, and one call fixes them.
    [Fact]
    public async Task a_definition_running_the_default_where_the_server_has_its_logic_is_flagged_and_fixed()
    {
        _fakes.RegisterLogics(["gate", "guild_customized", "guild_forum"]);
        _db.Insert(Own(1, "guild_forum", "default_floor"));
        _db.Insert(Own(2, "gld_carpet", "default_floor"));
        _db.Insert(Own(3, "gld_gate", "gate"));
        _db.Insert(Own(4, "chair", "default_floor"));
        _db.Insert(Own(5, "guild_forum*2", "no_such_logic"));
        // Only an asset file tells the gld_* furniture's logic: its client logic.
        _db.Insert(AssetFile(1, "gld_carpet", 10, "furniture_guild_customized"));
        _db.Insert(AssetFile(2, "gld_gate", 10, "furniture_guild_customized"));

        var listed = (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.ToDictionary(x =>
            x.ClassName
        );

        listed
            .Where(x => x.Value.Tags.Contains(FurnitureTag.LogicMismatch))
            .Select(x => (x.Key, x.Value.Logic, x.Value.MatchingLogic))
            .Should()
            .BeEquivalentTo([
                ("guild_forum", "default_floor", "guild_forum"),
                ("gld_carpet", "default_floor", "guild_customized"),
                ("guild_forum*2", "no_such_logic", "guild_forum"),
            ]);
        // A logic of the server's staff chose over the matching one is theirs to keep.
        listed["gld_gate"].MatchingLogic.Should().Be("guild_customized");
        listed["chair"].MatchingLogic.Should().BeNull();

        var fixedAll = await _furniture.SetLogicAsync(null, null, STAFF, Ct);

        fixedAll!.ChangeCount.Should().Be(3);
        (await TagsAsync())
            .Values.Should()
            .NotContain(tags => tags.Contains(FurnitureTag.LogicMismatch));
        (await LogicsAsync())
            .Should()
            .Contain(
                new Dictionary<string, string>
                {
                    ["guild_forum"] = "guild_forum",
                    ["gld_carpet"] = "guild_customized",
                    ["guild_forum*2"] = "guild_forum",
                    ["gld_gate"] = "gate",
                    ["chair"] = "default_floor",
                }
            );

        // Chosen definitions take a chosen logic; a logic the server lacks, or one for every
        // definition, is refused.
        (await _furniture.SetLogicAsync([4], "gate", STAFF, Ct))!.ChangeCount.Should().Be(1);
        (await LogicsAsync())["chair"].Should().Be("gate");
        await _furniture
            .Invoking(x => x.SetLogicAsync([4], "no_such_logic", STAFF, Ct))
            .Should()
            .ThrowAsync<ArgumentException>();
        await _furniture
            .Invoking(x => x.SetLogicAsync(null, "gate", STAFF, Ct))
            .Should()
            .ThrowAsync<ArgumentException>();
    }

    // A wall item given a floor furni's logic stopped the room it hung in from loading.
    [Fact]
    public async Task a_logic_of_the_other_kind_of_furniture_is_refused_and_nothing_changes()
    {
        _fakes.RegisterLogics(floor: ["gate"], wall: ["dimmer"]);
        _db.Insert(Own(1, "chair", "default_floor"));
        _db.Insert(OnTheWall(Own(2, "poster", "default_wall")));
        // Only its classname names a logic the server has, and that one is floor furni's.
        _db.Insert(OnTheWall(Own(3, "gate", "default_wall")));

        (await _furniture.ListAsync(null, null, null, 0, Ct))
            .Items.Single(x => x.ClassName == "gate")
            .MatchingLogic.Should()
            .BeNull();

        foreach (
            var refused in new Func<Task>[]
            {
                () => _furniture.SetLogicAsync([1, 2], "gate", STAFF, Ct),
                () => EditLogicAsync(2, "gate"),
                () => EditLogicAsync(1, "dimmer"),
                () =>
                    _furniture.CreateDefinitionsAsync(
                        ProductType.Wall,
                        new JsonObject { ["classname"] = "poster_two", ["logic"] = "gate" },
                        [],
                        STAFF,
                        Ct
                    ),
            }
        )
            (await refused.Should().ThrowAsync<ArgumentException>())
                .Which.Message.Should()
                .Contain("item can run");

        (await LogicsAsync())
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["chair"] = "default_floor",
                    ["poster"] = "default_wall",
                    ["gate"] = "default_wall",
                }
            );

        // Its own kind's is taken, and so is one no one has yet: a plugin's that is not loaded.
        await EditLogicAsync(2, "dimmer");
        await EditLogicAsync(1, "a_plugins_logic");

        (await LogicsAsync())["poster"].Should().Be("dimmer");
        (await LogicsAsync())["chair"].Should().Be("a_plugins_logic");
    }

    private Task EditLogicAsync(int id, string logic) =>
        _furniture.UpdateDefinitionAsync(id, new JsonObject { ["logic"] = logic }, STAFF, Ct);

    private static FurnitureDefinitionEntity OnTheWall(FurnitureDefinitionEntity definition)
    {
        definition.ProductType = ProductType.Wall;

        return definition;
    }

    // The fridges, gates and teleports of a hotel installed before the import read the client
    // category (2026-10-29) run the default: the list flags them, and one call fixes them.
    [Fact]
    public async Task a_definition_whose_client_category_or_client_logic_the_server_has_a_logic_for_is_flagged()
    {
        _fakes.RegisterLogics([
            "gate",
            "vending_machine",
            "exchange",
            "one_way_door",
            "guild_customized",
        ]);
        _db.Insert(Categorised(Own(1, "country_gate", "default_floor"), "gate"));
        _db.Insert(Categorised(Own(2, "fridge*2", "default_floor"), "vending_machine"));
        _db.Insert(Categorised(Own(3, "CF_50_goldbar", "default_floor"), "credit"));
        // The client logic wins over the category, and a chosen logic stands.
        _db.Insert(Categorised(Own(4, "one_way_door", "default_floor"), "gate"));
        _db.Insert(Categorised(Own(5, "gld_gate", "guild_customized"), "gate"));
        _db.Insert(Categorised(Own(6, "chair", "default_floor"), "chair"));
        _db.Insert(AssetFile(1, "CF_50_goldbar", 10, "furniture_credit"));
        _db.Insert(AssetFile(2, "one_way_door", 10, "furniture_one_way_door"));

        var listed = (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.ToDictionary(x =>
            x.ClassName
        );

        listed
            .Where(x => x.Value.Tags.Contains(FurnitureTag.LogicMismatch))
            .Select(x => (x.Key, x.Value.MatchingLogic))
            .Should()
            .BeEquivalentTo([
                ("country_gate", "gate"),
                ("fridge*2", "vending_machine"),
                ("CF_50_goldbar", "exchange"),
                ("one_way_door", "one_way_door"),
            ]);
        listed["gld_gate"].Tags.Should().NotContain(FurnitureTag.LogicMismatch);
        listed["chair"].MatchingLogic.Should().BeNull();

        (await _furniture.SetLogicAsync(null, null, STAFF, Ct))!.ChangeCount.Should().Be(4);
        (await LogicsAsync())["fridge*2"].Should().Be("vending_machine");
    }

    // A hotel's definitions left on the default logic where the furni library knows better: by
    // its classname (ahead of the client category's gate), by a block's step down, by the
    // clothing and song disc categories. Rooms run the logic column as it is, so the fix is what
    // makes them work; it gives each what its logic reads, and the history says what it changed.
    [Fact]
    public async Task a_definition_the_furni_library_knows_by_its_classname_or_category_is_flagged_and_fixed()
    {
        _fakes.RegisterLogics([
            "gate",
            "one_way_door",
            "effect_provider",
            "crackable",
            MultiHeightFurniture.LOGIC_NAME,
            PurchasableClothing.LOGIC_NAME,
            SongDisks.LOGIC,
        ]);
        _db.Insert(Categorised(Own(1, "onewaydoor_c22_rosegold", "default_floor"), "gate"));
        _db.Insert(Own(2, "cpunk15_gunvender", "default_floor"));
        _db.Insert(Own(3, "bc_gift_14days", "default_floor"));
        var block = Own(4, "my_block", "default_floor");
        block.TotalStates = 5;
        block.CustomParams = "-0.25";
        _db.Insert(block);
        var clothing = Own(5, "clothing_wavy", "default_floor");
        clothing.FurniCategory = FurnitureCategory.FigurePurchasableSet;
        _db.Insert(clothing);
        var song = Own(6, "song_disk", "default_floor");
        song.FurniCategory = FurnitureCategory.TraxSong;
        _db.Insert(song);
        _db.Insert(Own(7, "my_chair", "default_floor"));

        var listed = (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.ToDictionary(x =>
            x.ClassName
        );

        listed
            .Where(x => x.Value.Tags.Contains(FurnitureTag.LogicMismatch))
            .Select(x => (x.Key, x.Value.MatchingLogic))
            .Should()
            .BeEquivalentTo([
                ("onewaydoor_c22_rosegold", "one_way_door"),
                ("cpunk15_gunvender", "effect_provider"),
                ("bc_gift_14days", "crackable"),
                ("my_block", MultiHeightFurniture.LOGIC_NAME),
                ("clothing_wavy", PurchasableClothing.LOGIC_NAME),
                ("song_disk", SongDisks.LOGIC),
            ]);
        listed["my_chair"].MatchingLogic.Should().BeNull();

        (await _furniture.SetLogicAsync(null, null, STAFF, Ct))!.ChangeCount.Should().Be(6);

        await using var db = await _db.CreateDbContextAsync(Ct);
        var gift = await db.FurnitureDefinitions.SingleAsync(x => x.Id == 3, Ct);
        var provider = await db.FurnitureDefinitions.SingleAsync(x => x.Id == 2, Ct);
        var history = await db.GamedataChanges.SingleAsync(
            x => x.RecordId == 3 && x.RecordType == GamedataRecordType.FurnitureDefinition,
            Ct
        );

        gift.Logic.Should().Be("crackable");
        gift.TotalStates.Should().Be(3);
        gift.UsagePolicy.Should().Be(FurnitureUsageType.Controller);
        JsonNode.Parse(gift.ExtraData!)!["crackable"]!["rewardSet"]!
            .GetValue<string>()
            .Should()
            .Be("bcgift_1");
        provider.UsagePolicy.Should().Be(FurnitureUsageType.Everybody);
        // The gift was not walked on, before or after: only what changed is in the history.
        JsonNode
            .Parse(history.After!)!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo(["logic", "states", "usagepolicy", "extradata"]);
        (await LogicsAsync())["my_chair"].Should().Be("default_floor");
    }

    // A logic that reads its custom params does nothing without them. The list says so, and the
    // tag goes once staff fill them in; nothing refuses a save.
    [Fact]
    public async Task a_definition_whose_logic_needs_custom_params_and_has_none_is_tagged()
    {
        _fakes.RegisterLogics(["effect_tile", "gate"]);
        _fakes.RegisterNeedsCustomParams(["effect_tile"]);
        _db.Insert(Own(1, "tile_empty", "effect_tile"));
        var filled = Own(2, "tile_filled", "effect_tile");
        filled.CustomParams = "30";
        _db.Insert(filled);
        var blank = Own(3, "tile_blank", "effect_tile");
        blank.CustomParams = " ";
        _db.Insert(blank);
        _db.Insert(Own(4, "door", "gate"));

        var page = await _furniture.ListAsync(null, null, FurnitureTag.CustomParamsMissing, 0, Ct);

        page.Items.Select(x => x.ClassName).Should().Equal("tile_blank", "tile_empty");
        page.TagCounts[FurnitureTag.CustomParamsMissing].Should().Be(2);

        var saved = await _furniture.UpdateDefinitionAsync(
            1,
            new JsonObject { ["customparams"] = "30" },
            STAFF,
            Ct
        );

        saved!.Tags.Should().NotContain(FurnitureTag.CustomParamsMissing);
        (await _furniture.ListAsync(null, null, FurnitureTag.CustomParamsMissing, 0, Ct))
            .Items.Select(x => x.ClassName)
            .Should()
            .Equal("tile_blank");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("{}", true)]
    [InlineData("{", true)]
    [InlineData("[]", true)]
    [InlineData("{\"vending\":null}", true)]
    [InlineData("{\"vending\":{\"handItems\":[]}}", true)]
    [InlineData("{\"vending\":{\"handItems\":[0,1128]}}", true)]
    [InlineData("{\"vending\":{\"handItems\":[-1]}}", true)]
    [InlineData("{\"vending\":{\"handItems\":[1128],\"animates\":\"yes\"}}", true)]
    [InlineData("{\"vending\":{\"HandItems\":[1128],\"Animates\":false}}", false)]
    [InlineData("{\"vending\":{\"handItems\":[1128]},\"staff\":{\"note\":\"kept\"}}", false)]
    public async Task the_vending_queue_reports_missing_or_invalid_configuration(
        string? extraData,
        bool missing
    )
    {
        var definition = Own(1, "new_dispenser", "vending_machine");
        definition.ExtraData = extraData;
        _db.Insert(definition);
        var page = await _furniture.ListAsync(null, null, FurnitureTag.VendingConfigMissing, 0, Ct);
        page.Total.Should().Be(missing ? 1 : 0);
        page.TagCounts.GetValueOrDefault(FurnitureTag.VendingConfigMissing)
            .Should()
            .Be(missing ? 1 : 0);
        var detail = await _furniture.GetDefinitionAsync(1, Ct);
        detail!.Tags.Contains(FurnitureTag.VendingConfigMissing).Should().Be(missing);
    }

    [Fact]
    public async Task saving_vending_configuration_removes_it_from_the_queue_and_keeps_other_sections()
    {
        var definition = Own(1, "new_dispenser", "vending_machine");
        definition.ExtraData = """{"staff":{"note":"kept"}}""";
        _db.Insert(definition);
        _db.Insert(Own(2, "plain_chair", "default_floor"));
        var wall = Own(3, "wall", "vending_machine");
        wall.ProductType = ProductType.Wall;
        _db.Insert(wall);
        var page = await _furniture.ListAsync(null, null, FurnitureTag.VendingConfigMissing, 0, Ct);
        page.Items.Should().ContainSingle().Which.Id.Should().Be(1);
        var saved = await _furniture.UpdateDefinitionAsync(
            1,
            new JsonObject
            {
                ["extradata"] =
                    """{"staff":{"note":"kept"},"vending":{"handItems":[1128],"animates":false}}""",
                ["usagepolicy"] = 0,
            },
            STAFF,
            Ct
        );
        saved!.Tags.Should().NotContain(FurnitureTag.VendingConfigMissing);
        page = await _furniture.ListAsync(null, null, FurnitureTag.VendingConfigMissing, 0, Ct);
        page.Total.Should().Be(0);
        await using var db = await _db.CreateDbContextAsync(Ct);
        var row = await db.FurnitureDefinitions.SingleAsync(x => x.Id == 1, Ct);
        JsonNode.Parse(row.ExtraData!)!["staff"]!["note"]!.GetValue<string>().Should().Be("kept");
        var history = await db.GamedataChanges.SingleAsync(
            x => x.RecordId == 1 && x.RecordType == GamedataRecordType.FurnitureDefinition,
            Ct
        );
        history.Before.Should().Contain("kept");
        history.After.Should().Contain("1128");
    }

    private static FurnitureDefinitionEntity Categorised(
        FurnitureDefinitionEntity definition,
        string category
    )
    {
        definition.ClientCategory = category;

        return definition;
    }

    private async Task<Dictionary<string, string>> LogicsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db.FurnitureDefinitions.ToDictionaryAsync(x => x.Name, x => x.Logic, Ct);
    }

    private static FurnitureDefinitionEntity Own(int id, string className, string logic)
    {
        var definition = OwnSofa();

        definition.Id = id;
        definition.SpriteId = id;
        definition.Name = className;
        definition.Logic = logic;

        return definition;
    }

    private static HabboFurnitureAssetEntity AssetFile(
        int id,
        string asset,
        int revision,
        string logic
    ) =>
        new()
        {
            Id = id,
            AssetName = asset,
            Revision = revision,
            LogicType = logic,
        };

    private async Task<Dictionary<string, FurnitureTag[]>> TagsAsync() =>
        (await _furniture.ListAsync(null, null, null, 0, Ct)).Items.ToDictionary(
            x => x.ClassName,
            x => x.Tags.ToArray()
        );

    private async Task<Dictionary<string, int>> IdsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db.FurnitureDefinitions.ToDictionaryAsync(x => x.Name, x => x.Id, Ct);
    }

    private void Offer(int id, bool visible, params int[] definitionIds)
    {
        _db.Insert(
            new CatalogOfferEntity
            {
                Id = id,
                CatalogPageEntityId = PAGE,
                LocalizationId = "offer",
                CostCredits = 1,
                CostCurrency = 0,
                CanGift = true,
                CanBundle = true,
                ClubLevel = 0,
                Visible = visible,
                Page = null!,
            }
        );

        foreach (var (definitionId, index) in definitionIds.Select((x, i) => (x, i)))
            _db.Insert(
                new CatalogProductEntity
                {
                    Id = (id * 10) + index,
                    CatalogOfferEntityId = id,
                    ProductType = ProductType.Floor,
                    FurnitureDefinitionEntityId = definitionId,
                    Quantity = 1,
                    Offer = null!,
                }
            );
    }

    private void Bundle(string name, string? revision, string? error = null) =>
        _db.Insert(
            new AssetBundleEntity
            {
                Id = ++_bundles,
                Kind = AssetBundleKind.Furniture,
                Name = name,
                Revision = revision,
                Source = AssetBundleSource.Habbo,
                Hash = error is null ? "hash" : null,
                Size = error is null ? 10 : 0,
                Error = error,
                UpdatedAt = DateTime.UtcNow,
            }
        );

    private static FurnitureDefinitionEntity OwnSofa() =>
        new()
        {
            Id = SOFA,
            SpriteId = SOFA,
            Name = "my_sofa",
            ProductType = ProductType.Floor,
            FurniCategory = FurnitureCategory.Default,
            Logic = "default_floor",
            Width = 2,
            Length = 1,
            StackHeight = 1,
            CanStack = false,
            CanWalk = false,
            CanSit = true,
            CanLay = false,
            CanRecycle = true,
            CanTrade = true,
            CanGroup = true,
            CanSell = true,
            PublicName = "My sofa",
        };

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

    private static JsonObject Floor(int id, string className, string name) =>
        new()
        {
            ["id"] = id,
            ["classname"] = className,
            ["revision"] = className == "lamp" ? 100 : 61856,
            ["category"] = "chair",
            ["defaultdir"] = 0,
            ["xdim"] = 1,
            ["ydim"] = 1,
            ["partcolors"] = new JsonObject { ["color"] = new JsonArray() },
            ["name"] = name,
            ["description"] = "",
            ["adurl"] = "",
            ["offerid"] = -1,
            ["buyout"] = false,
            ["rentofferid"] = -1,
            ["rentbuyout"] = false,
            ["bc"] = false,
            ["excludeddynamic"] = false,
            ["bcofferid"] = -1,
            ["customparams"] = "",
            ["specialtype"] = 1,
            ["canstandon"] = false,
            ["cansiton"] = true,
            ["canlayon"] = false,
            ["canputstuffon"] = false,
            ["height"] = 1.0,
            ["furniline"] = "iced",
            ["environment"] = "",
            ["rare"] = false,
            ["tradeable"] = true,
            ["recyclable"] = true,
        };

    private static JsonObject Poster() =>
        new()
        {
            ["id"] = 4001,
            ["classname"] = "poster",
            ["revision"] = 45508,
            ["category"] = "wall_decoration",
            ["name"] = "Poster",
            ["description"] = "",
            ["adurl"] = "",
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
}
