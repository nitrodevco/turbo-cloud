using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Database.Furniture.Defaults;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Furniture behaviours as plugin content (<c>docs/packs.md</c>), over the real plugin system and
/// furni library: a pack's item is given to the floor definition of its classname, waits while
/// the hotel has no such furni and is given when a furniture write makes it, and a furni made
/// after the pack was installed arrives with what the pack says it does.
/// </summary>
public sealed class FurnitureBehaviourContentTests : IDisposable
{
    private const string PACK = "furni-pack";

    private readonly FurnitureBehaviourHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Example => FurnitureBehaviourExamplePack.Behaviours;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task Each_furni_the_hotel_has_is_given_its_behaviour_and_the_rest_wait_for_theirs()
    {
        _hotel.Add(1, "fridge");
        _hotel.Add(2, "bc_gift_14days", "crackable");
        // A logic staff chose stands: the pack does not take a furni over.
        _hotel.Add(3, "spa_c20_bath", "gate");

        var items = (await _hotel.InstallAsync(PACK, Example, Ct))
            .Sections.Single()
            .Items.ToDictionary(x => x.Key);

        items
            .Select(x => (x.Key, x.Value.Outcome))
            .Should()
            .BeEquivalentTo([
                ("fridge", Given),
                ("rare_icecream*3", Waiting),
                ("classic7_drinkdispenser", Waiting),
                ("bc_gift_14days", Given),
                ("hblooza_pinata1", Waiting),
                ("spa_c20_bath", Refused),
            ]);
        // The pinata waits for itself, not for the guitars it holds: those are found as it cracks.
        items["hblooza_pinata1"].Missing.Should().Equal("furni hblooza_pinata1");
        items["spa_c20_bath"].Reason.Should().Contain("runs the logic gate");

        var definitions = await _hotel.DefinitionsAsync(Ct);

        definitions["fridge"].Logic.Should().Be("vending_machine");
        definitions["fridge"].UsagePolicy.Should().Be(FurnitureUsageType.Everybody);
        definitions["fridge"].ExtraData.Should().Be("""{"vending":{"handItems":[3,4,5,6]}}""");
        definitions["bc_gift_14days"].TotalStates.Should().Be(3);
        definitions["bc_gift_14days"].UsagePolicy.Should().Be(FurnitureUsageType.Controller);
        definitions["bc_gift_14days"]
            .ExtraData.Should()
            .Be(
                """{"crackable":{"rewardSet":"bcgift_1","rewards":[{"subscription":"BuildersClub","subscriptionDays":14}]}}"""
            );
        definitions["spa_c20_bath"].Logic.Should().Be("gate");
        definitions["spa_c20_bath"].ExtraData.Should().BeNull();
        // One set of changes in the furniture's history, as an edit staff make is.
        (await _hotel.HistoryAsync(Ct))
            .Should()
            .Equal("Behaviours of 2 furniture from the plugin furni-pack");
    }

    [Fact]
    public async Task A_furni_made_after_its_pack_arrives_with_its_behaviour_and_its_item_stops_waiting()
    {
        await _hotel.InstallAsync(PACK, Example, Ct);

        (await _hotel.LedgerAsync(PACK, Ct)).Should().OnlyContain(x => x.Outcome == Waiting);

        await _hotel.Furniture.CreateDefinitionsAsync(
            ProductType.Floor,
            new JsonObject { ["classname"] = "spa_c20_bath" },
            [],
            FurnitureBehaviourHotel.STAFF,
            Ct
        );

        var bath = (await _hotel.DefinitionsAsync(Ct))["spa_c20_bath"];

        bath.Logic.Should().Be("crafting");
        JsonNode.Parse(bath.ExtraData!)!["crafting"]!["recipes"]!.AsArray().Should().HaveCount(4);
        // It was made holding what the pack says, so the pack's item is tied to it as it is.
        (await _hotel.LedgerAsync(PACK, Ct))
            .Where(x => x.Outcome != Waiting)
            .Should()
            .Equal(("spa_c20_bath", Adopted, ""));
        (await _hotel.HistoryAsync(Ct)).Should().Equal("Made spa_c20_bath");
    }

    // The retry writes through the furni library, which the write that told it of the furni has
    // to have let go of: told inside that write, it would wait for it forever.
    [Fact]
    public async Task A_furni_renamed_to_the_name_an_item_waits_for_is_given_what_waited()
    {
        _hotel.Add(1, "fridge_old");
        await _hotel.InstallAsync(PACK, Example, Ct);

        await _hotel.Furniture.UpdateDefinitionAsync(
            1,
            new JsonObject { ["classname"] = "fridge" },
            FurnitureBehaviourHotel.STAFF,
            Ct
        );

        var fridge = (await _hotel.DefinitionsAsync(Ct))["fridge"];

        fridge.Logic.Should().Be("vending_machine");
        fridge.ExtraData.Should().Be("""{"vending":{"handItems":[3,4,5,6]}}""");
        (await _hotel.LedgerAsync(PACK, Ct))
            .Where(x => x.Outcome != Waiting)
            .Should()
            .Equal(("fridge", Given, ""));
    }

    [Fact]
    public async Task What_the_hotel_holds_already_is_adopted_when_equal_and_kept_when_it_differs()
    {
        // Spelled as an older import stored it: the defaults written out, another section beside it.
        _hotel.Add(
            1,
            "rare_icecream*3",
            "vending_machine",
            """{"staff":{"note":"kept"},"vending":{"handItems":[4],"animates":true}}""",
            FurnitureUsageType.Everybody
        );
        _hotel.Add(2, "fridge", "vending_machine", """{"vending":{"handItems":[999]}}""");

        var first = await OutcomesAsync(Example);

        first["rare_icecream*3"].Should().Be(Adopted);
        first["fridge"].Should().Be(Kept);

        var definitions = await _hotel.DefinitionsAsync(Ct);

        definitions["fridge"].ExtraData.Should().Be("""{"vending":{"handItems":[999]}}""");
        (await _hotel.HistoryAsync(Ct)).Should().BeEmpty("nothing was written");

        // Staff ask for the pack's: the hotel's own row is replaced, its other sections kept.
        var again = await OutcomesAsync(Example, version: "1.0.1", overwrite: true);

        again["fridge"].Should().Be(Updated);
        again["rare_icecream*3"].Should().Be(Unchanged);
        (await _hotel.DefinitionsAsync(Ct))["fridge"]
            .ExtraData.Should()
            .Be("""{"vending":{"handItems":[3,4,5,6]}}""");
    }

    [Fact]
    public async Task The_hotels_behaviours_export_as_a_pack_that_installs_equal()
    {
        foreach (var (id, name) in Furni.Index())
            _hotel.Add(id + 1, name);

        (await OutcomesAsync(Example)).Values.Should().OnlyContain(x => x == Given);

        // Installed again, nothing is to do: what the hotel reads back is what the pack says.
        (await OutcomesAsync(Example, version: "1.0.1"))
            .Values.Should()
            .OnlyContain(x => x == Unchanged);

        var exported = await _hotel.ExportAsync(Ct);

        JsonNode
            .Parse(exported)!
            .AsArray()
            .Select(x => x!["furni"]!.GetValue<string>())
            .Should()
            .BeEquivalentTo(Furni);
        // Another plugin with the exported file finds every furni as it says.
        (await _hotel.InstallAsync("exported", exported, Ct))
            .Sections.Single()
            .Items.Should()
            .OnlyContain(x => x.Outcome == Adopted);
    }

    [Fact]
    public async Task Deleting_the_plugins_data_takes_the_behaviour_back_and_leaves_the_logic()
    {
        _hotel.Add(1, "my_fridge", extraData: """{"staff":{"note":"kept"}}""");
        _hotel.Add(2, "my_box");
        await _hotel.InstallAsync(
            PACK,
            """
            [{"furni":"my_fridge","vending":{"handItems":[7]}},
             {"furni":"my_box","states":3,"crackable":{"rewards":[{"subscription":"HabboClub","subscriptionDays":1}]}},
             {"furni":"spa_c20_bath","crafting":{"recipes":[]}}]
            """,
            Ct
        );

        await _hotel.UninstallAsync(PACK, Ct);

        var definitions = await _hotel.DefinitionsAsync(Ct);

        definitions["my_fridge"].Logic.Should().Be("vending_machine");
        definitions["my_fridge"].ExtraData.Should().Be("""{"staff":{"note":"kept"}}""");
        definitions["my_box"].Logic.Should().Be("crackable");
        definitions["my_box"].ExtraData.Should().BeNull();
        (await _hotel.HistoryAsync(Ct))
            .Should()
            .Equal(
                "Behaviours of 2 furniture from the plugin furni-pack",
                "Behaviours of 2 furniture taken back with the data of the plugin furni-pack"
            );

        // The pack is gone, so a furni made now does what the server knows of it.
        await _hotel.Furniture.CreateDefinitionsAsync(
            ProductType.Floor,
            new JsonObject { ["classname"] = "spa_c20_bath" },
            [],
            FurnitureBehaviourHotel.STAFF,
            Ct
        );

        var bath = (await _hotel.DefinitionsAsync(Ct))["spa_c20_bath"];

        bath.Logic.Should().Be("crafting");
        JsonNode.Parse(bath.ExtraData!)!["crafting"]!["recipes"]!
            .AsArray()
            .Should()
            .HaveCount(
                FurnitureCraftingDefaults.Entries.Single(x => x.Name == bath.Name).Recipes.Length
            );
    }

    // Habbo's furni arrive with what the server knows of them, which nobody at the hotel chose.
    [Fact]
    public async Task A_pack_replaces_what_the_server_gave_and_keeps_what_staff_changed()
    {
        foreach (
            var (name, colours) in new (string, int[])[] { ("fridge", []), ("rare_icecream", [3]) }
        )
            await _hotel.Furniture.CreateDefinitionsAsync(
                ProductType.Floor,
                new JsonObject { ["classname"] = name },
                colours,
                FurnitureBehaviourHotel.STAFF,
                Ct
            );

        // The same drinks for those with rights alone: staff's choice.
        _hotel.Add(
            90,
            "ads_711",
            "vending_machine",
            """{"vending":{"handItems":[33]}}""",
            FurnitureUsageType.Controller
        );

        (await _hotel.DefinitionsAsync(Ct))["fridge"]
            .ExtraData.Should()
            .Be("""{"vending":{"handItems":[3,4,5,6]}}""");

        const string PACKS = """
            [{"furni":"fridge","vending":{"handItems":[99]}},
             {"furni":"rare_icecream*3","vending":{"handItems":[98]}},
             {"furni":"ads_711","vending":{"handItems":[97]}}]
            """;

        (await OutcomesAsync(PACKS))
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, PluginContentOutcome>
                {
                    ["fridge"] = Given,
                    ["rare_icecream*3"] = Given,
                    ["ads_711"] = Kept,
                }
            );

        var definitions = await _hotel.DefinitionsAsync(Ct);

        definitions["fridge"].ExtraData.Should().Be("""{"vending":{"handItems":[99]}}""");
        definitions["rare_icecream*3"].ExtraData.Should().Be("""{"vending":{"handItems":[98]}}""");
        definitions["ads_711"].ExtraData.Should().Be("""{"vending":{"handItems":[33]}}""");

        // The plugin's data deleted, they hand out what the server knows again.
        await _hotel.UninstallAsync(PACK, Ct);

        definitions = await _hotel.DefinitionsAsync(Ct);

        definitions["fridge"].ExtraData.Should().Be("""{"vending":{"handItems":[3,4,5,6]}}""");
        definitions["rare_icecream*3"].ExtraData.Should().Be("""{"vending":{"handItems":[4]}}""");
        definitions["ads_711"].ExtraData.Should().Be("""{"vending":{"handItems":[33]}}""");
    }

    [Fact]
    public async Task An_item_that_says_nothing_the_furni_can_do_is_a_fault_and_the_rest_install()
    {
        _hotel.Add(1, "fridge");

        var section = (
            await _hotel.InstallAsync(
                PACK,
                """
                [
                  { "furni": "fridge", "vending": { "handItems": [3] } },
                  { "furni": "plain_chair" },
                  { "furni": "two_things", "vending": { "handItems": [3] }, "crafting": { "recipes": [] } },
                  { "furni": "empty_fridge", "vending": { "handItems": [] } },
                  { "furni": "typo_fridge", "vending": { "handItem": [3] } },
                  { "furni": "stateless_egg", "crackable": { "rewards": [{ "credits": 5 }] } }
                ]
                """,
                Ct
            )
        ).Sections.Single();

        section.Items.Select(x => (x.Key, x.Outcome)).Should().Equal(("fridge", Given));
        section
            .Faults.Select(x => x.Item)
            .Should()
            .Equal("item 2", "item 3", "item 4", "item 5", "item 6");
    }

    private static readonly string[] Furni =
    [
        "fridge",
        "rare_icecream*3",
        "classic7_drinkdispenser",
        "bc_gift_14days",
        "hblooza_pinata1",
        "spa_c20_bath",
    ];

    private async Task<Dictionary<string, PluginContentOutcome>> OutcomesAsync(
        string behaviours,
        string version = "1.0.0",
        bool overwrite = false
    ) =>
        (await _hotel.InstallAsync(PACK, behaviours, Ct, version, overwrite))
            .Sections.Single()
            .Items.ToDictionary(x => x.Key, x => x.Outcome);
}
