using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Api;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.History;
using Turbo.Gamedata.Plugins;
using Turbo.Gamedata.Texts;
using Turbo.Gamedata.Variables;
using Turbo.Habbo;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The client's configuration kept by the hotel as its external variables: edited and imported by
/// staff, rolled back as a set, and served from the gamedata host by hash like every other
/// gamedata file - with the hotel's own gamedata addresses written into it by hash, and a
/// variable linked to a server setting following the setting.
/// </summary>
public sealed class GamedataVariableTests : IAsyncDisposable
{
    private const string PUBLIC_URL = "https://hotel.example";

    private static readonly PlayerId STAFF = new(7);

    private readonly CatalogFixture _catalog = new();
    private readonly List<Turbo.WebApi.WebApiHost> _servers = [];
    private readonly SettingsHarness _settings;

    private int _seeded;

    public GamedataVariableTests() =>
        _settings = new SettingsHarness(
            _catalog.Db,
            """{ "Test": { "Hotel": { "Name": "Turbo Hotel", "ApiKey": "secret" } } }""",
            (services, configuration) =>
                services.Configure<TestHotelConfig>(
                    configuration.GetSection(TestHotelConfig.SECTION_NAME)
                )
        );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var server in _servers)
        {
            await server.StopAsync(CancellationToken.None);
            await server.DisposeAsync();
        }

        _settings.Dispose();
        _catalog.Dispose();
    }

    [Fact]
    public async Task a_saved_variable_is_served_by_hash_and_a_change_moves_the_hash()
    {
        var hotel = Hotel();
        var http = await StartAsync(hotel);

        await hotel.Variables.SaveAsync("socket.url", "\"wss://hotel.example/ws\"", STAFF, Ct);
        await hotel.Variables.SaveAsync("catalog.deep.hierarchy", "true", STAFF, Ct);
        await hotel.Variables.SaveAsync("pet.types", "[\"dog\", \"cat\"]", STAFF, Ct);

        var first = await CurrentAddressAsync(http);
        var config = await ReadAsync(http, first);

        config["socket.url"]!.GetValue<string>().Should().Be("wss://hotel.example/ws");
        config["catalog.deep.hierarchy"]!.GetValue<bool>().Should().BeTrue();
        config["pet.types"]!
            .AsArray()
            .Select(x => x!.GetValue<string>())
            .Should()
            .Equal("dog", "cat");

        var hashes = JsonNode.Parse(await http.GetStringAsync("/gamedata/hashes", Ct))!["hashes"]!;

        hashes
            .AsArray()
            .Should()
            .ContainSingle(x => x!["name"]!.GetValue<string>() == "external_variables")
            .Which!["hash"]!
            .GetValue<string>()
            .Should()
            .Be(first.Split('/')[^1]);

        await hotel.Variables.SaveAsync("socket.url", "\"wss://other.example/ws\"", STAFF, Ct);

        var second = await CurrentAddressAsync(http);

        second.Should().NotBe(first);
        (await ReadAsync(http, second))["socket.url"]!
            .GetValue<string>()
            .Should()
            .Be("wss://other.example/ws");
        // The build before is kept for clients that loaded its address.
        (await ReadAsync(http, first))["socket.url"]!
            .GetValue<string>()
            .Should()
            .Be("wss://hotel.example/ws");
    }

    [Fact]
    public async Task a_variable_following_a_file_is_its_address_by_hash_and_follows_a_rebuild()
    {
        var hotel = Hotel(PUBLIC_URL);

        // As the migration leaves them: one kept from before, the others new.
        SeedAddresses(("gamedata.urls.externalTexts", "\"https://old\""));
        await hotel.Texts.SaveAsync("hello", "Hello", STAFF, Ct);

        var before = await VariablesAsync(hotel);
        var texts = await hotel.Files.GetCurrentAsync(GamedataFiles.EXTERNAL_TEXTS, Ct);
        var furniture = await hotel.Files.GetCurrentAsync(GamedataFiles.FURNITURE_DATA, Ct);

        before.Variables["furnituredata.url"]!
            .GetValue<string>()
            .Should()
            .Be($"{PUBLIC_URL}/furnidata_json/{furniture.File.Hash}");
        before.Variables["gamedata.urls.externalTexts"]!
            .GetValue<string>()
            .Should()
            .Be($"{PUBLIC_URL}/external_flash_texts/{texts.File.Hash}");
        before.Variables.Select(x => x.Key).Should().Contain(["productdata.url", "figuredata.url"]);

        await hotel.Texts.SaveAsync("hello", "Hello again", STAFF, Ct);

        var after = await VariablesAsync(hotel);
        var newTexts = await hotel.Files.GetCurrentAsync(GamedataFiles.EXTERNAL_TEXTS, Ct);

        newTexts.File.Hash.Should().NotBe(texts.File.Hash);
        after.Hash.Should().NotBe(before.Hash);
        after.Variables["gamedata.urls.externalTexts"]!
            .GetValue<string>()
            .Should()
            .Be($"{PUBLIC_URL}/external_flash_texts/{newTexts.File.Hash}");

        var listed = await hotel.Variables.SearchAsync("furnituredata", 0, Ct);

        listed.WritesAddresses.Should().BeTrue();
        listed.Items.Should().ContainSingle().Which.File.Should().Be(GamedataFiles.FURNITURE_DATA);
    }

    [Fact]
    public async Task any_variable_can_follow_a_file_and_one_that_does_can_be_given_a_value_of_its_own()
    {
        var hotel = Hotel(PUBLIC_URL);
        var furniture = await hotel.Files.GetCurrentAsync(GamedataFiles.FURNITURE_DATA, Ct);

        var linked = await hotel.Variables.LinkAsync(
            "furni.mirror",
            null,
            "furnidata_json",
            STAFF,
            Ct
        );

        linked.File.Should().Be(GamedataFiles.FURNITURE_DATA);
        linked.Value.Should().Be($"\"{PUBLIC_URL}/furnidata_json/{furniture.File.Hash}\"");

        // Served from a CDN instead: a value of its own, and the hotel's address no longer.
        await hotel.Variables.SaveAsync(
            "furni.mirror",
            "\"https://cdn.example/furni.json\"",
            STAFF,
            Ct
        );

        (await VariablesAsync(hotel)).Variables["furni.mirror"]!
            .GetValue<string>()
            .Should()
            .Be("https://cdn.example/furni.json");
    }

    [Fact]
    public async Task unlinking_a_file_keeps_its_address_that_never_changes_not_one_that_is_pruned()
    {
        var hotel = Hotel(PUBLIC_URL);

        await hotel.Variables.LinkAsync("furnituredata.url", null, "furnidata_json", STAFF, Ct);

        var unlinked = await hotel.Variables.LinkAsync("furnituredata.url", null, null, STAFF, Ct);

        unlinked.File.Should().BeNull();
        unlinked.Value.Should().Be($"\"{PUBLIC_URL}/furnidata_json/0\"");
    }

    [Fact]
    public async Task a_files_key_can_be_changed_moving_its_address_and_rolls_back_as_one()
    {
        var hotel = Hotel(PUBLIC_URL);

        SeedAddresses();

        var furniture = await hotel.Files.GetCurrentAsync(GamedataFiles.FURNITURE_DATA, Ct);
        var byHash = $"{PUBLIC_URL}/furnidata_json/{furniture.File.Hash}";

        var set = await hotel.Variables.SetFileKeyAsync(
            GamedataFiles.FURNITURE_DATA,
            "furni.url",
            STAFF,
            Ct
        );

        set.File.Should().Be(GamedataFiles.FURNITURE_DATA);

        var after = (await VariablesAsync(hotel)).Variables;

        after["furni.url"]!.GetValue<string>().Should().Be(byHash);
        // The key it had keeps the address that never changes.
        after["furnituredata.url"]!
            .GetValue<string>()
            .Should()
            .Be($"{PUBLIC_URL}/furnidata_json/0");
        var keys = await hotel.Variables.GetFileKeysAsync(Ct);

        keys[GamedataFiles.FURNITURE_DATA].Should().Equal("furni.url");
        keys[GamedataFiles.PRODUCT_DATA].Should().Equal("productdata.url");

        var change = (await hotel.History.PageAsync(0, [], Ct)).Sets[0];

        change.ChangeCount.Should().Be(2);

        await hotel.History.RollbackAsync(change.Id, STAFF, Ct);

        var rolledBack = (await VariablesAsync(hotel)).Variables;

        rolledBack.ContainsKey("furni.url").Should().BeFalse();
        rolledBack["furnituredata.url"]!.GetValue<string>().Should().Be(byHash);
    }

    [Fact]
    public async Task without_a_public_address_a_variable_following_a_file_writes_its_own_value()
    {
        var hotel = Hotel();

        SeedAddresses(("furnituredata.url", "\"https://nitrodev.co/gamedata/furnidata_json/0\""));

        var file = (await VariablesAsync(hotel)).Variables;

        file["furnituredata.url"]!
            .GetValue<string>()
            .Should()
            .Be("https://nitrodev.co/gamedata/furnidata_json/0");
        file["productdata.url"]!.GetValue<string>().Should().Be("/gamedata/productdata_json/0");
        (await hotel.Variables.SearchAsync(null, 0, Ct)).WritesAddresses.Should().BeFalse();
    }

    [Theory]
    [InlineData(null, "external_variables")]
    [InlineData(null, "nothing_json")]
    [InlineData("Test:Hotel:Name", "furnidata_json")]
    public async Task a_file_no_variable_can_follow_or_a_setting_and_a_file_at_once_is_refused(
        string? setting,
        string file
    )
    {
        var hotel = Hotel(PUBLIC_URL);

        var link = () => hotel.Variables.LinkAsync("some.url", setting, file, STAFF, Ct);

        await link.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task an_import_leaves_a_variable_following_a_file_to_it()
    {
        var hotel = Hotel(PUBLIC_URL);

        SeedAddresses();

        var preview = await hotel.Variables.PreviewImportAsync(
            """{ "furnituredata.url": "https://x", "socket.url": "wss://y" }""",
            false,
            Ct
        );

        preview.Skipped.Should().Equal("furnituredata.url");
        preview.Added.Should().Be(1);
    }

    [Fact]
    public async Task an_import_neither_sets_nor_removes_the_pet_types_the_hotel_keeps()
    {
        var hotel = Hotel(PUBLIC_URL);

        await hotel.Variables.SaveAsync(
            "renderer.petTypes",
            """["dog","cat","myhotelpet"]""",
            STAFF,
            Ct
        );

        var preview = await hotel.Variables.PreviewImportAsync(
            """{ "renderer.petTypes": ["dog"], "socket.url": "wss://y" }""",
            true,
            Ct
        );

        preview.Skipped.Should().Equal("renderer.petTypes");
        preview.Items.Select(x => x.Key).Should().Equal("socket.url");

        await hotel.Variables.ImportAsync("""{ "socket.url": "wss://y" }""", true, STAFF, Ct);

        var variables = (await VariablesAsync(hotel)).Variables;

        variables["renderer.petTypes"]!
            .AsArray()
            .Select(x => x!.GetValue<string>())
            .Should()
            .Equal("dog", "cat", "myhotelpet");
        (await hotel.Variables.SearchAsync("renderer.petTypes", 0, Ct))
            .Items.Single()
            .Managed.Should()
            .BeTrue();
    }

    /// <summary>
    /// Habbo's <c>wired.timezones</c> names no UTC, the zone every room starts in, and the client
    /// offers a zone that is not on the list only while it is the room's own: a room set to
    /// another could never be set back to UTC. The file writes it first; staff keep their list as
    /// they wrote it, and a list that names UTC already is written as it is.
    /// </summary>
    [Fact]
    public async Task the_wired_timezones_always_offer_the_zone_rooms_start_in()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync(
            "wired.timezones",
            "\"Europe/London,US/Eastern\"",
            STAFF,
            Ct
        );

        (await VariablesAsync(hotel)).Variables["wired.timezones"]!
            .GetValue<string>()
            .Should()
            .Be("UTC,Europe/London,US/Eastern");
        (await hotel.Variables.SearchAsync("wired.timezones", 0, Ct))
            .Items.Single()
            .Value.Should()
            .Be("\"Europe/London,US/Eastern\"");

        await hotel.Variables.SaveAsync("wired.timezones", "\"Europe/London,UTC\"", STAFF, Ct);

        (await VariablesAsync(hotel)).Variables["wired.timezones"]!
            .GetValue<string>()
            .Should()
            .Be("Europe/London,UTC");
    }

    [Theory]
    [InlineData("", "true")]
    [InlineData("socket.url", "wss://not-quoted")]
    [InlineData("socket.url", "")]
    [InlineData("theme.session.url", "\"https://elsewhere.test\"")]
    public async Task a_variable_the_file_cant_hold_is_refused(string key, string value)
    {
        var save = () => Hotel().Variables.SaveAsync(key, value, STAFF, Ct);

        await save.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>
    /// The client posts its login ticket to <c>theme.session.url</c> before it connects, so staff
    /// who keep the variables could have every player's sent to them.
    /// </summary>
    [Fact]
    public async Task where_login_tickets_are_sent_is_never_a_stored_address()
    {
        const string KEY = "theme.session.url";
        var hotel = Hotel(PUBLIC_URL);

        var link = () => hotel.Variables.LinkAsync(KEY, "Test:Hotel:Name", null, STAFF, Ct);
        await link.Should().ThrowAsync<ArgumentException>();

        await hotel.Variables.ImportAsync(
            """{ "theme.session.url": "https://elsewhere.test", "socket.url": "wss://y" }""",
            false,
            STAFF,
            Ct
        );
        (await hotel.Variables.SearchAsync(KEY, 0, Ct)).Total.Should().Be(0);

        // One from before it was refused, or that an undo brought back.
        _catalog.Db.Insert(
            new GamedataVariableEntity { Key = KEY, Value = "\"https://elsewhere.test\"" }
        );

        (await VariablesAsync(Hotel(PUBLIC_URL))).Variables.ContainsKey(KEY).Should().BeFalse();
    }

    [Fact]
    public async Task an_import_asked_to_remove_the_keys_the_config_lacks_but_not_linked_or_reception_ones()
    {
        var hotel = Hotel(PUBLIC_URL);

        SeedAddresses();
        await hotel.Variables.SaveAsync("gone", "1", STAFF, Ct);
        await hotel.Variables.SaveAsync("kept", "1", STAFF, Ct);
        await hotel.Variables.LinkAsync("hotel.name", "Test:Hotel:Name", null, STAFF, Ct);
        // The reception's, kept by the Hotel view page.
        await hotel.Variables.SaveAsync(
            "landing.view.dynamic.slot.1.widget",
            "\"promo\"",
            STAFF,
            Ct
        );
        await hotel.Variables.SaveAsync(
            "next.limited.rare.countdown.widget.disabled",
            "true",
            STAFF,
            Ct
        );

        const string CONFIG = """{ "kept": 1, "added": true }""";

        (await hotel.Variables.PreviewImportAsync(CONFIG, false, Ct)).Removed.Should().BeEmpty();

        var preview = await hotel.Variables.PreviewImportAsync(CONFIG, true, Ct);

        preview.Removed.Should().Equal("gone");
        preview.RemovedCount.Should().Be(1);
        preview.Added.Should().Be(1);

        var set = await hotel.Variables.ImportAsync(CONFIG, true, STAFF, Ct);

        set!.ChangeCount.Should().Be(2);
        (await VariablesAsync(hotel))
            .Variables.Select(x => x.Key)
            .Should()
            .BeEquivalentTo(
                "kept",
                "added",
                "hotel.name",
                "landing.view.dynamic.slot.1.widget",
                "next.limited.rare.countdown.widget.disabled",
                "furnituredata.url",
                "productdata.url",
                "gamedata.urls.externalTexts",
                "figuredata.url"
            );

        await hotel.History.RollbackAsync(set.Id, STAFF, Ct);

        var rolledBack = (await VariablesAsync(hotel)).Variables;

        rolledBack["gone"]!.GetValue<int>().Should().Be(1);
        rolledBack.ContainsKey("added").Should().BeFalse();
    }

    [Fact]
    public async Task a_config_with_no_keys_cant_remove_the_hotels_variables()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("socket.url", "\"wss://x\"", STAFF, Ct);

        var preview = () => hotel.Variables.PreviewImportAsync("{}", true, Ct);
        var import = () => hotel.Variables.ImportAsync("{}", true, STAFF, Ct);

        await preview.Should().ThrowAsync<ArgumentException>();
        await import.Should().ThrowAsync<ArgumentException>();
        (await VariablesAsync(hotel)).Variables.Should().ContainKey("socket.url");
    }

    [Fact]
    public async Task the_preview_lists_removals_up_to_its_limit_and_counts_them_all()
    {
        var hotel = Hotel(previewLimit: 2);

        foreach (var key in new[] { "a", "b", "c", "kept" })
            await hotel.Variables.SaveAsync(key, "1", STAFF, Ct);

        var preview = await hotel.Variables.PreviewImportAsync("{ \"kept\": 1 }", true, Ct);

        preview.Removed.Should().Equal("a", "b");
        preview.RemovedCount.Should().Be(3);
    }

    [Fact]
    public async Task a_key_differing_only_in_case_is_another_variable()
    {
        var hotel = Hotel(PUBLIC_URL);

        SeedAddresses();

        await hotel.Variables.SetFileKeyAsync(
            GamedataFiles.FURNITURE_DATA,
            "FurnitureData.url",
            STAFF,
            Ct
        );

        var file = (await VariablesAsync(hotel)).Variables;

        file.Select(x => x.Key).Should().Contain(["FurnitureData.url", "furnituredata.url"]);
        file["furnituredata.url"]!.GetValue<string>().Should().Be($"{PUBLIC_URL}/furnidata_json/0");
        (await hotel.Variables.GetFileKeysAsync(Ct))[GamedataFiles.FURNITURE_DATA]
            .Should()
            .Equal("FurnitureData.url");
    }

    [Fact]
    public async Task an_import_adds_and_changes_keys_keeps_the_rest_and_rolls_back_as_a_set()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("kept", "1", STAFF, Ct);
        await hotel.Variables.SaveAsync("changed", "1", STAFF, Ct);
        await hotel.Variables.SaveAsync("same", "\"x\"", STAFF, Ct);

        const string CONFIG = """
            {
                "changed": 2,
                "same": "x",
                "added": [1, 2],
                "twice": "first",
                "twice": "last",
            }
            """;

        var preview = await hotel.Variables.PreviewImportAsync(CONFIG, false, Ct);

        preview.Added.Should().Be(2);
        preview.Updated.Should().Be(1);
        preview.Unchanged.Should().Be(1);

        var set = await hotel.Variables.ImportAsync(CONFIG, false, STAFF, Ct);

        (await VariablesAsync(hotel))
            .Variables.ToDictionary(x => x.Key, x => x.Value!.ToJsonString())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["kept"] = "1",
                    ["changed"] = "2",
                    ["same"] = "\"x\"",
                    ["added"] = "[1,2]",
                    ["twice"] = "\"last\"",
                }
            );
        (await hotel.Variables.ImportAsync(CONFIG, false, STAFF, Ct)).Should().BeNull();

        await hotel.History.RollbackAsync(set!.Id, STAFF, Ct);

        (await VariablesAsync(hotel))
            .Variables.ToDictionary(x => x.Key, x => x.Value!.ToJsonString())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["kept"] = "1",
                    ["changed"] = "1",
                    ["same"] = "\"x\"",
                }
            );
    }

    [Fact]
    public async Task setting_several_variables_is_one_change_set_that_leaves_a_linked_one_alone()
    {
        var hotel = Hotel(PUBLIC_URL);

        SeedAddresses();
        await hotel.Variables.SaveAsync(
            "image.library.url",
            "\"//images.habbo.com/c_images/\"",
            STAFF,
            Ct
        );
        await hotel.Variables.SaveAsync(
            "badge.asset.url",
            "\"https://a.example/%badgename%.gif\"",
            STAFF,
            Ct
        );

        var values = new Dictionary<string, string>
        {
            ["image.library.url"] = "\"https://assets.example/c_images/\"",
            ["badge.asset.url"] = "\"https://a.example/%badgename%.gif\"",
            ["catalog.icons.url"] =
                "\"https://assets.example/images/catalog-icons/icon_%name%.png\"",
            ["furnituredata.url"] = "\"https://assets.example/furnidata\"",
        };
        var before = (await hotel.History.PageAsync(0, [], Ct)).Total;

        var set = await hotel.Variables.SetAsync(
            values,
            "Pointed the client's pictures at Web",
            STAFF,
            Ct
        );

        set.Should().NotBeNull();
        set!.Summary.Should().Be("Pointed the client's pictures at Web");
        (await hotel.History.PageAsync(0, [], Ct)).Total.Should().Be(before + 1);

        var file = (await VariablesAsync(hotel)).Variables;

        file["image.library.url"]!
            .GetValue<string>()
            .Should()
            .Be("https://assets.example/c_images/");
        file["catalog.icons.url"]!
            .GetValue<string>()
            .Should()
            .Be("https://assets.example/images/catalog-icons/icon_%name%.png");
        file["badge.asset.url"]!
            .GetValue<string>()
            .Should()
            .Be("https://a.example/%badgename%.gif");
        file["furnituredata.url"]!
            .GetValue<string>()
            .Should()
            .StartWith($"{PUBLIC_URL}/{GamedataFiles.FURNITURE_DATA}/", "it follows its file");

        (await hotel.Variables.SetAsync(values, "again", STAFF, Ct)).Should().BeNull();

        await hotel.History.RollbackAsync(set.Id, STAFF, Ct);

        file = (await VariablesAsync(hotel)).Variables;
        file["image.library.url"]!.GetValue<string>().Should().Be("//images.habbo.com/c_images/");
        file.ContainsKey("catalog.icons.url").Should().BeFalse();
    }

    [Fact]
    public async Task a_moved_hotels_addresses_change_in_every_variable_that_names_them()
    {
        var hotel = Hotel(PUBLIC_URL);

        SeedAddresses();
        await hotel.Variables.SetAsync(
            new Dictionary<string, string>
            {
                ["pictures"] = "\"https://A.example/c_images/%name%.gif\"",
                ["nested"] = "{\"all\":[\"https://a.example\",\"https://a.example/gamedata/x\"]}",
                ["swapped"] = "\"https://b.example/\"",
                ["another"] = "\"https://a.example.org/ and https://a.example:8443/\"",
            },
            "As it was",
            STAFF,
            Ct
        );
        var moved = new Dictionary<string, string>
        {
            ["https://a.example"] = "https://b.example",
            ["https://b.example"] = "https://a.example",
            ["https://a.example/gamedata/"] = "https://files.example",
            [PUBLIC_URL] = "https://never.example",
        };

        var set = await hotel.Variables.MoveAddressesAsync(moved, "Moved", STAFF, Ct);

        set.Should().NotBeNull();
        set!.ChangeCount.Should().Be(3);
        var file = (await VariablesAsync(hotel)).Variables;
        file["pictures"]!.GetValue<string>().Should().Be("https://b.example/c_images/%name%.gif");
        file["nested"]!
            .ToJsonString()
            .Should()
            .Be("{\"all\":[\"https://b.example\",\"https://files.example/x\"]}");
        file["swapped"]!.GetValue<string>().Should().Be("https://a.example/");
        file["another"]!
            .GetValue<string>()
            .Should()
            .Be("https://a.example.org/ and https://a.example:8443/", "those are other addresses");
        file["furnituredata.url"]!
            .GetValue<string>()
            .Should()
            .StartWith(PUBLIC_URL, "it follows its file");

        (
            await hotel.Variables.MoveAddressesAsync(
                new Dictionary<string, string> { ["https://none.example"] = "https://b.example" },
                "again",
                STAFF,
                Ct
            )
        )
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task a_removed_variable_comes_back_when_its_removal_is_rolled_back()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("socket.url", "\"wss://x\"", STAFF, Ct);
        (await hotel.Variables.DeleteAsync("socket.url", STAFF, Ct)).Should().BeTrue();

        (await VariablesAsync(hotel)).Variables.Should().BeEmpty();

        var removal = (await hotel.History.PageAsync(0, [], Ct)).Sets[0];

        await hotel.History.RollbackAsync(removal.Id, STAFF, Ct);

        (await VariablesAsync(hotel)).Variables["socket.url"]!
            .GetValue<string>()
            .Should()
            .Be("wss://x");
    }

    [Fact]
    public async Task a_config_that_isnt_a_json_object_is_refused()
    {
        var hotel = Hotel();

        var notJson = () => hotel.Variables.PreviewImportAsync("socket.url=wss://x", false, Ct);
        var notObject = () => hotel.Variables.ImportAsync("[1, 2]", false, STAFF, Ct);

        await notJson.Should().ThrowAsync<ArgumentException>();
        await notObject.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task a_variable_linked_to_a_setting_follows_it_and_the_file_is_built_again()
    {
        var hotel = Hotel();

        var linked = await hotel.Variables.LinkAsync(
            "hotel.name",
            "test:hotel:name",
            null,
            STAFF,
            Ct
        );

        linked.Setting.Should().Be("Test:Hotel:Name");
        linked.Value.Should().Be("\"Turbo Hotel\"");

        var before = await VariablesAsync(hotel);

        before.Variables["hotel.name"]!.GetValue<string>().Should().Be("Turbo Hotel");

        // Saving the setting is all: nothing tells the variables to build again.
        await _settings.Settings.SaveAsync("Test:Hotel:Name", "\"Habbo Hotel\"", STAFF, Ct);

        var after = await VariablesAsync(hotel);

        after.Hash.Should().NotBe(before.Hash);
        after.Variables["hotel.name"]!.GetValue<string>().Should().Be("Habbo Hotel");
        (await hotel.Variables.SearchAsync("hotel", 0, Ct))
            .Items.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new
                {
                    Key = "hotel.name",
                    Value = "\"Habbo Hotel\"",
                    Setting = "Test:Hotel:Name",
                }
            );
    }

    [Fact]
    public async Task a_setting_that_isnt_linked_leaves_the_file_as_it_was()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("socket.url", "\"wss://x\"", STAFF, Ct);

        var before = await VariablesAsync(hotel);

        await _settings.Settings.SaveAsync("Test:Hotel:MaxUsers", "80", STAFF, Ct);

        (await VariablesAsync(hotel)).Hash.Should().Be(before.Hash);
    }

    [Theory]
    [InlineData("Test:Hotel:ApiKey")]
    [InlineData("Test:Hotel:Nothing")]
    public async Task a_secret_or_unknown_setting_cant_be_linked(string setting)
    {
        var hotel = Hotel();

        var link = () => hotel.Variables.LinkAsync("hotel.key", setting, null, STAFF, Ct);

        await link.Should().ThrowAsync<ArgumentException>();
        (await VariablesAsync(hotel)).Variables.Should().BeEmpty();
    }

    [Fact]
    public async Task unlinking_or_setting_a_value_keeps_the_variable_but_stops_it_following()
    {
        var hotel = Hotel();

        await hotel.Variables.LinkAsync("hotel.name", "Test:Hotel:Name", null, STAFF, Ct);
        await hotel.Variables.LinkAsync("hotel.users", "Test:Hotel:MaxUsers", null, STAFF, Ct);

        (await hotel.Variables.LinkAsync("hotel.name", null, null, STAFF, Ct))
            .Setting.Should()
            .BeNull();
        await hotel.Variables.SaveAsync("hotel.users", "10", STAFF, Ct);
        await _settings.Settings.SaveAsync("Test:Hotel:Name", "\"Other\"", STAFF, Ct);
        await _settings.Settings.SaveAsync("Test:Hotel:MaxUsers", "99", STAFF, Ct);

        var file = (await VariablesAsync(hotel)).Variables;

        file["hotel.name"]!.GetValue<string>().Should().Be("Turbo Hotel");
        file["hotel.users"]!.GetValue<int>().Should().Be(10);
    }

    [Fact]
    public async Task an_import_leaves_a_linked_variable_to_its_setting()
    {
        var hotel = Hotel();

        await hotel.Variables.LinkAsync("hotel.name", "Test:Hotel:Name", null, STAFF, Ct);

        var preview = await hotel.Variables.PreviewImportAsync(
            """{ "hotel.name": "Imported" }""",
            false,
            Ct
        );

        preview.Skipped.Should().Equal("hotel.name");
        (await hotel.Variables.ImportAsync("""{ "hotel.name": "Imported" }""", false, STAFF, Ct))
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task rolling_back_a_link_puts_the_variable_back_as_it_was()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("hotel.name", "\"Own name\"", STAFF, Ct);
        await hotel.Variables.LinkAsync("hotel.name", "Test:Hotel:Name", null, STAFF, Ct);

        var link = (await hotel.History.PageAsync(0, [], Ct)).Sets[0];

        await hotel.History.RollbackAsync(link.Id, STAFF, Ct);

        var search = await hotel.Variables.SearchAsync("hotel", 0, Ct);

        search.Items.Should().ContainSingle().Which.Setting.Should().BeNull();
        (await VariablesAsync(hotel)).Variables["hotel.name"]!
            .GetValue<string>()
            .Should()
            .Be("Own name");
    }

    [Fact]
    public async Task the_history_lists_only_the_sets_that_changed_the_record_types_asked_for()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("socket.url", "\"wss://hotel.example/ws\"", STAFF, Ct);
        await hotel.Texts.SaveAsync("hello", "Hello", STAFF, Ct);

        var all = (await hotel.History.PageAsync(0, [], Ct)).Sets;
        var variables = (await hotel.History.PageAsync(0, [GamedataRecordType.Variable], Ct)).Sets;
        var others = (
            await hotel.History.PageAsync(
                0,
                [
                    .. Enum.GetValues<GamedataRecordType>()
                        .Where(x => x != GamedataRecordType.Variable),
                ],
                Ct
            )
        ).Sets;

        all.Should().HaveCount(2);
        variables.Should().ContainSingle().Which.Id.Should().Be(all[1].Id);
        others.Should().ContainSingle().Which.Id.Should().Be(all[0].Id);
    }

    [Fact]
    public async Task a_page_of_the_history_says_how_many_sets_the_types_take_in()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("socket.url", "\"wss://hotel.example/ws\"", STAFF, Ct);
        await hotel.Variables.SaveAsync("socket.url", "\"wss://other.example/ws\"", STAFF, Ct);
        await hotel.Texts.SaveAsync("hello", "Hello", STAFF, Ct);

        var all = await hotel.History.PageAsync(0, [], Ct);
        var variables = await hotel.History.PageAsync(0, [GamedataRecordType.Variable], Ct);

        (all.Total, all.Page, all.Sets.Length).Should().Be((3, 0, 3));
        all.PageSize.Should().BePositive();
        variables.Total.Should().Be(2);
        variables.Sets.Select(x => x.Id).Should().Equal(all.Sets[1].Id, all.Sets[2].Id);
    }

    private HotelGamedata Hotel(string publicUrl = "", int previewLimit = 500)
    {
        var config = Options.Create(
            new GamedataConfig { PublicUrl = publicUrl, PreviewItemLimit = previewLimit }
        );
        var writes = new GamedataWriteLock();
        var files = new GamedataFileService(
            _catalog.Db,
            config,
            new FurnitureOfferCatalog(_catalog.NormalProvider(), _catalog.BuildersClubProvider()),
            _settings.Settings,
            TimeProvider.System,
            new LoadedPluginGamedata(),
            NullLogger<GamedataFileService>.Instance
        );
        var hotelTexts = new HotelTextProvider(_catalog.Db, config, TimeProvider.System);

        return new HotelGamedata(
            files,
            new GamedataVariableService(
                _catalog.Db,
                config,
                files,
                writes,
                _settings.Settings,
                new HabboGamedataClient(
                    new Fakes().Create<IHttpClientFactory>(),
                    NullLogger<HabboGamedataClient>.Instance
                ),
                NullLogger<GamedataVariableService>.Instance
            ),
            new GamedataTextService(
                _catalog.Db,
                config,
                files,
                writes,
                TimeProvider.System,
                hotelTexts,
                NullLogger<GamedataTextService>.Instance
            ),
            new GamedataHistoryService(
                _catalog.Db,
                config,
                _catalog.Definitions,
                files,
                writes,
                hotelTexts,
                _catalog.Fakes.Create<IFigureDataProvider>(),
                NullLogger<GamedataHistoryService>.Instance
            )
        );
    }

    /// <summary>
    /// The four addresses of the hotel's gamedata files, each following its file as the migration
    /// leaves them: a variable given keeps its value, the others start at the file's <c>/0</c>.
    /// </summary>
    private void SeedAddresses(params (string Key, string Value)[] kept)
    {
        foreach (
            var (key, file) in new[]
            {
                ("furnituredata.url", GamedataFiles.FURNITURE_DATA),
                ("productdata.url", GamedataFiles.PRODUCT_DATA),
                ("gamedata.urls.externalTexts", GamedataFiles.EXTERNAL_TEXTS),
                ("figuredata.url", GamedataFiles.FIGURE_DATA),
            }
        )
            _catalog.Db.Insert(
                new GamedataVariableEntity
                {
                    Id = ++_seeded,
                    Key = key,
                    Value = kept.FirstOrDefault(x => x.Key == key).Value
                        ?? $"\"/gamedata/{file}/0\"",
                    LinkedFile = file,
                }
            );
    }

    /// <summary>The variables file the client would load now, read as it reads it.</summary>
    private static async Task<(string Hash, JsonObject Variables)> VariablesAsync(
        HotelGamedata hotel
    )
    {
        var current = await hotel.Files.GetCurrentAsync(GamedataFiles.EXTERNAL_VARIABLES, Ct);

        return (
            current.File.Hash,
            JsonNode
                .Parse(Encoding.UTF8.GetString(GamedataBytes.Decompress(current.Gzipped)))!
                .AsObject()
        );
    }

    /// <summary>The gamedata host serving the hotel's files, and a client of it that sees redirects.</summary>
    private async Task<HttpClient> StartAsync(HotelGamedata hotel)
    {
        int port;

        port = TestPorts.Free();

        var server = TestWebHost.Build(
            $"http://127.0.0.1:{port}",
            new GamedataRoutes(
                new ServiceCollection()
                    .AddSingleton<IGamedataFileService>(hotel.Files)
                    .BuildServiceProvider(),
                Options.Create(new GamedataConfig { Enabled = true })
            )
        );

        _servers.Add(server);
        await server.StartAsync(Ct);

        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
        };
    }

    /// <summary>Where the address the client is configured with, <c>/0</c>, sends it now.</summary>
    private static async Task<string> CurrentAddressAsync(HttpClient http)
    {
        using var response = await http.GetAsync("/gamedata/external_variables/0", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.TemporaryRedirect);

        return new Uri(response.RequestMessage!.RequestUri!, response.Headers.Location!).ToString();
    }

    private static async Task<JsonObject> ReadAsync(HttpClient http, string address)
    {
        using var response = await http.GetAsync(address, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");

        return JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!.AsObject();
    }

    private sealed record HotelGamedata(
        GamedataFileService Files,
        GamedataVariableService Variables,
        GamedataTextService Texts,
        GamedataHistoryService History
    );
}
