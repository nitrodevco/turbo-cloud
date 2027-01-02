using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Furniture;
using Turbo.Furniture;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// What a pack's item says a furni does (<c>content/furniture-behaviours.json</c>): the example
/// pack's items read as the room logics read them, an item and the definition that holds it
/// compare as text however either was spelled, and the furni library gives a definition its
/// behaviour once. What the server knows of Habbo's furni is there without a pack, beneath what a
/// pack says.
/// </summary>
public sealed class FurnitureBehaviourTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static T Read<T>(FurnitureBehaviour behaviour)
        where T : class =>
        FurnitureExtraDataSections.Read<T>(
            new ExtraData(null),
            new JsonObject { [behaviour.Section] = behaviour.Data.DeepClone() }.ToJsonString(),
            behaviour.Section,
            NullLogger.Instance
        )!;

    [Fact]
    public async Task The_example_packs_items_are_what_the_room_logics_read()
    {
        var pack = await FurnitureBehaviourExamplePack.SetAsync(Ct);

        var fridge = pack.Find("fridge")!;

        fridge.Logic.Should().Be(FurnitureBehaviours.VENDING_MACHINE);
        fridge
            .Usage.Should()
            .Be(FurnitureUsageType.Everybody, "a vending furni is everyone's unless it says");
        Read<VendingMachineData>(fridge).HandItems.Should().Equal(3, 4, 5, 6);
        Read<VendingMachineData>(fridge).Animates.Should().BeTrue();

        var dispenser = pack.Find("classic7_drinkdispenser")!;

        dispenser.Usage.Should().Be(FurnitureUsageType.Controller);
        Read<VendingMachineData>(dispenser).Animates.Should().BeFalse();

        var box = pack.Find("bc_gift_14days")!;

        box.Logic.Should().Be(FurnitureBehaviours.CRACKABLE);
        box.States.Should().Be(3);
        box.Usage.Should()
            .Be(FurnitureUsageType.Controller, "a crackable is hit with rights unless it says");
        Read<CrackableData>(box).Target.Should().Be(1);
        Read<CrackableData>(box)
            .Rewards.Should()
            .Equal(
                new CrackableReward
                {
                    Subscription = SubscriptionType.BuildersClub,
                    SubscriptionDays = 14,
                }
            );

        var pinata = Read<CrackableData>(pack.Find("hblooza_pinata1")!);

        pinata.Target.Should().Be(100);
        pinata.HitOn.Should().Be(CrackableHitOn.Walk);
        pinata.AcceptsEffect(158).Should().BeTrue();
        pinata.AcceptsEffect(0).Should().BeFalse();
        pinata.IncrementalHitAchievement.Should().Be("pinatawhacker");
        pinata.Rewards.Select(x => x.Furni).Should().HaveCount(4).And.OnlyHaveUniqueItems();
        pinata.HasReward.Should().BeTrue();

        var bath = pack.Find("spa_c20_bath")!;

        bath.Logic.Should().Be(FurnitureBehaviours.CRAFTING);
        bath.Usage.Should().BeNull("a crafting table's use is its definition's");
        Read<CraftingData>(bath)
            .Recipes[0]
            .Should()
            .BeEquivalentTo(
                new CraftingRecipeData
                {
                    Code = "clothing_maskcharcoal",
                    Product = "clothing_maskcharcoal",
                    Ingredients =
                    [
                        new CraftingIngredientData { Furni = "spa_c20_bbcharcoal", Amount = 2 },
                    ],
                }
            );
    }

    // The ledger compares what a pack says with what the hotel holds as text, so the two are
    // written one way: only what differs from the section's defaults, in the section's order.
    [Theory]
    [InlineData("""{"handItems":[4]}""", """{"handItems":[4]}""")]
    [InlineData("""{"animates":true,"handItems":[4]}""", """{"handItems":[4]}""")]
    [InlineData("""{"HandItems":[4],"Animates":false}""", """{"handItems":[4],"animates":false}""")]
    public void A_section_is_written_with_only_what_differs_from_its_defaults(
        string written,
        string canonical
    ) =>
        FurnitureBehaviourContentSection
            .BehaviourOf(
                $$"""{"furni":"machine","vending":{{written}}}""",
                ContentNumbers.Habbos.ToHotel()
            )
            .Data.ToJsonString()
            .Should()
            .Be(canonical);

    [Fact]
    public async Task A_definition_that_holds_what_the_pack_says_reads_as_the_packs_item()
    {
        var pack = await FurnitureBehaviourExamplePack.SetAsync(Ct);
        var pinata = FurnitureRecords.Blank(
            ProductType.Floor,
            1,
            "hblooza_pinata1",
            FurnitureBehaviours.CRACKABLE
        );

        pinata.TotalStates = 9;
        pinata.UsagePolicy = FurnitureUsageType.Everybody;
        // As an older import stored it: every default written out, in another order.
        pinata.ExtraData = """
            {"staff":{"note":"kept"},"crackable":{"target":100,"rewardSet":"pinata1","hitOn":"Walk",
            "requiredEffectId":158,"requiredEffectIds":[],"finalHitAchievementCount":1,
            "incrementalHitAchievement":"pinatawhacker","finalHitAchievement":"pinatabreaker",
            "rewardTo":"Owner","rewardPlacement":"Room","draws":[],
            "rewards":[{"furni":"hblooza_guitar4","weight":1,"credits":0},{"furni":"hblooza_guitar1"},
            {"furni":"hblooza_guitar3"},{"furni":"hblooza_guitar2"}]}}
            """;

        var held = FurnitureBehaviour.Held(pinata, NullLogger.Instance)!;

        JsonSerializer
            .Serialize(held.ToItem())
            .Should()
            .Be(JsonSerializer.Serialize(pack.Find("hblooza_pinata1")!.ToItem()));
    }

    [Theory]
    [InlineData("default_floor", null)]
    [InlineData("vending_machine", null)]
    [InlineData("vending_machine", """{"staff":{"note":"kept"}}""")]
    [InlineData("gate", """{"vending":{"handItems":[4]}}""")]
    public void A_definition_without_its_logics_section_holds_no_behaviour(
        string logic,
        string? extraData
    )
    {
        var definition = FurnitureRecords.Blank(ProductType.Floor, 1, "machine", logic);

        definition.ExtraData = extraData;

        FurnitureBehaviour.Held(definition, NullLogger.Instance).Should().BeNull();
    }

    [Theory]
    [InlineData("""{"vending":{"handItems":[4]}}""", "names no furni")]
    [InlineData("""{"furni":"chair"}""", "holds one of")]
    [InlineData(
        """{"furni":"both","vending":{"handItems":[4]},"crafting":{"recipes":[]}}""",
        "holds one of"
    )]
    [InlineData("""{"furni":"machine","vending":{"handItems":[]}}""", "at least one hand item")]
    [InlineData("""{"furni":"machine","vending":{"handItems":[0]}}""", "at least one hand item")]
    [InlineData(
        """{"furni":"machine","states":2,"vending":{"handItems":[4]}}""",
        "only a crackable"
    )]
    [InlineData("""{"furni":"egg","crackable":{"rewards":[{"credits":5}]}}""", "how many states")]
    [InlineData("""{"furni":"egg","states":3,"crackable":{"target":0}}""", "at least 1 hit")]
    [InlineData(
        """{"furni":"table","usage":"Everybody","crafting":{"recipes":[]}}""",
        "takes no usage"
    )]
    [InlineData(
        """{"furni":"table","crafting":{"recipes":[{"code":"a","product":"a","ingredients":[]}]}}""",
        "ingredient"
    )]
    [InlineData(
        """{"furni":"table","crafting":{"recipes":[{"code":"a","product":"a","ingredients":[{"furni":"x"}]},{"code":"a","product":"b","ingredients":[{"furni":"x"}]}]}}""",
        "twice"
    )]
    public void An_item_that_cannot_work_says_why(string item, string why)
    {
        var read = () =>
            FurnitureBehaviourContentSection.BehaviourOf(item, ContentNumbers.Habbos.ToHotel());

        read.Should().Throw<ArgumentException>().WithMessage($"*{why}*");
    }

    // A member a section does not have is a typing mistake, and one that would silently do
    // nothing: "handItem" would leave the fridge empty.
    [Theory]
    [InlineData("""{"furni":"machine","vending":{"handItem":[4]}}""")]
    [InlineData("""{"furni":"machine","vending":{"handItems":[4]},"walkable":true}""")]
    public void An_item_with_a_member_nothing_reads_is_refused(string item)
    {
        var read = () =>
            FurnitureBehaviourContentSection.BehaviourOf(item, ContentNumbers.Habbos.ToHotel());

        read.Should()
            .Throw<Exception>()
            .Which.Should()
            .Match(x => x is ArgumentException || x is JsonException);
    }

    [Fact]
    public async Task A_table_given_the_crafting_logic_gets_its_recipes_once()
    {
        var pack = await FurnitureBehaviourExamplePack.SetAsync(Ct);
        var table = FurnitureRecords.Blank(
            ProductType.Floor,
            1,
            "spa_c20_bath",
            FurnitureBehaviours.CRAFTING
        );

        FurnitureBehaviourApplier.Apply(table, pack).Should().BeTrue();
        JsonNode.Parse(table.ExtraData!)![CraftingData.SECTION]!["recipes"]!
            .AsArray()
            .Should()
            .HaveCount(4);

        // The hotel's own recipes are kept.
        table.ExtraData = """{"crafting":{"recipes":[]}}""";
        FurnitureBehaviourApplier.Apply(table, pack).Should().BeFalse();
        table.ExtraData.Should().Be("""{"crafting":{"recipes":[]}}""");

        // And a furni on another logic is left alone: staff chose it.
        var gate = FurnitureRecords.Blank(ProductType.Floor, 1, "spa_c20_bath", "gate");

        FurnitureBehaviourApplier.Apply(gate, pack).Should().BeFalse();
        gate.ExtraData.Should().BeNull();
    }

    [Theory]
    [InlineData("spa_c20_bath", null, "crafting")]
    [InlineData("fridge", "furniture_multistate", "vending_machine")]
    [InlineData("bc_gift_14days", null, "crackable")]
    // A table of the hotel's own no pack knows: by the client logic its asset names.
    [InlineData("a_hotels_own_table", "furniture_crafting_gizmo", "crafting")]
    // A colour no pack lists: the server knows its furni.
    [InlineData("rare_icecream*2", null, "vending_machine")]
    [InlineData("a_hotels_own_chair", null, "default_floor")]
    public async Task A_new_definition_gets_the_logic_of_the_behaviour_it_has(
        string className,
        string? clientLogic,
        string logic
    ) =>
        NewDefinitions
            .LogicOf(
                className,
                clientLogic,
                "other",
                NewDefinitions.FloorLogics,
                await FurnitureBehaviourExamplePack.SetAsync(Ct)
            )
            .Should()
            .Be(logic);

    [Fact]
    public async Task What_the_library_read_is_kept_until_content_changes()
    {
        var installed = FurnitureBehaviourExamplePack.Installed();
        var library = new FurnitureBehaviourLibrary(installed);

        (await library.GetAsync(Ct)).Find("fridge").Should().NotBeNull();
        (await library.GetAsync(Ct)).Should().BeSameAs(await library.GetAsync(Ct));
        installed.Reads.Should().Be(1);

        installed.Install(FurnitureBehaviourContentSection.NAME, OWN, "furni");

        HandItemsOf(await library.GetAsync(Ct), "my_fridge").Should().Equal(7);

        installed.Install(FurnitureBehaviourContentSection.NAME, "[]", "furni");

        (await library.GetAsync(Ct)).Find("my_fridge").Should().BeNull();
    }

    private const string OWN = """
        [{"furni":"my_fridge","vending":{"handItems":[7]}},
         {"furni":"fridge","vending":{"handItems":[99]}},
         {"furni":"rare_icecream*3","vending":{"handItems":[98]}}]
        """;

    private static IEnumerable<int> HandItemsOf(FurnitureBehaviourSet set, string furni) =>
        Read<VendingMachineData>(set.Find(furni)!).HandItems;

    [Fact]
    public async Task What_a_pack_says_comes_before_what_the_server_knows()
    {
        // A hotel without the plugin system has no pack: it has the server's.
        var alone = await new FurnitureBehaviourLibrary().GetAsync(Ct);

        HandItemsOf(alone, "fridge").Should().Equal(3, 4, 5, 6);
        HandItemsOf(alone, "rare_icecream*3").Should().Equal(4);
        alone.Find("my_fridge").Should().BeNull();

        var installed = new InstalledPackItems();

        installed.Install(FurnitureBehaviourContentSection.NAME, OWN, "furni");

        var packs = await new FurnitureBehaviourLibrary(installed).GetAsync(Ct);

        HandItemsOf(packs, "my_fridge").Should().Equal(7);
        HandItemsOf(packs, "fridge").Should().Equal(99);
        HandItemsOf(packs, "rare_icecream*3").Should().Equal(98);
        // What the pack does not name stays the server's: another colour, and every other furni.
        HandItemsOf(packs, "rare_icecream*2").Should().Equal(4);
        packs.LogicOf("bc_gift_14days").Should().Be(FurnitureBehaviours.CRACKABLE);
        packs
            .On(FurnitureBehaviours.VENDING_MACHINE)
            .Should()
            .Contain(["my_fridge", "fridge", "rare_icecream*3", "rare_icecream", "ads_711"])
            .And.OnlyHaveUniqueItems();
    }

    // Each of the server's lists is read as a pack's item is, so a mistake in one is found here
    // and not as the first furni is made.
    [Fact]
    public void Every_furni_of_the_servers_lists_has_its_behaviour()
    {
        var lists = new Dictionary<string, IReadOnlyCollection<string>>
        {
            [FurnitureBehaviours.CRACKABLE] = FurnitureBehaviours.CrackablesByName.Keys,
            [FurnitureBehaviours.VENDING_MACHINE] = FurnitureBehaviours.VendingByName.Keys,
            [FurnitureBehaviours.CRAFTING] = FurnitureBehaviours.CraftingByName.Keys,
        };

        foreach (var (logic, names) in lists)
            FurnitureBehaviourSet.BuiltIn.On(logic).Should().BeEquivalentTo(names);

        var pinata = FurnitureRecords.Blank(
            ProductType.Floor,
            1,
            "hblooza_pinata1",
            FurnitureBehaviours.CRACKABLE
        );

        FurnitureBehaviourApplier.Apply(pinata, FurnitureBehaviourSet.BuiltIn).Should().BeTrue();
        pinata.CanWalk.Should().BeTrue("it is hit by walking under it");
        pinata.UsagePolicy.Should().Be(FurnitureUsageType.Everybody);
    }
}
