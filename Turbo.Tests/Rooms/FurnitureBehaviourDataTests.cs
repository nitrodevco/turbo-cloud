using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Furniture;
using Turbo.Database.Furniture.Defaults;
using Turbo.Furniture;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What <c>FurnitureBehaviours</c> holds is what the logics read: every crackable and vending
/// section parses, every reward can be given, and no furni is listed twice. The effect furni
/// Sulake's data names are known by the stock table (<see cref="StockFurnitureLogics"/>).
/// </summary>
public sealed class FurnitureBehaviourDataTests
{
    private static (
        string Name,
        int States,
        int Usage,
        bool Walkable,
        string Crackable
    )[] Crackables() => FurnitureBehaviourDefaults.Crackables.ToArray();

    private static (string Name, int Usage, string Vending)[] Vending() =>
        FurnitureVendingDefaults.Entries.ToArray();

    private static T Read<T>(string section, string json)
        where T : class =>
        FurnitureExtraDataSections.Read<T>(
            new ExtraData(null),
            $$"""{"{{section}}":{{json}}}""",
            section,
            NullLogger.Instance
        )!;

    private static CrackableData Crackable(string name) =>
        Read<CrackableData>(
            CrackableData.SECTION,
            Crackables().Single(x => x.Name == name).Crackable
        );

    private static VendingMachineData Vending(string name) =>
        Read<VendingMachineData>(
            VendingMachineData.SECTION,
            Vending().Single(x => x.Name == name).Vending
        );

    [Fact]
    public void Every_furni_is_listed_once_and_known_by_its_logic()
    {
        var registered = typeof(FurnitureEffectAreaLogic)
            .Assembly.GetTypes()
            .Select(x => x.GetCustomAttribute<RoomObjectLogicAttribute>()?.Key)
            .OfType<string>()
            .ToHashSet();

        Crackables()
            .Select(x => x.Name)
            .Concat(Vending().Select(x => x.Name))
            .Should()
            .OnlyHaveUniqueItems();
        registered.Should().Contain(["crackable", "vending_machine"]);
        Crackables().Should().OnlyContain(x => StockFurnitureLogics.LogicOf(x.Name) == "crackable");
        Vending()
            .Should()
            .OnlyContain(x => StockFurnitureLogics.LogicOf(x.Name) == "vending_machine");
    }

    [Fact]
    public void Every_crackable_section_reads_and_every_listed_reward_can_be_given()
    {
        var rows = Crackables();

        // 170 in the XML data and 150 newer; contents for the club boxes and 308 a source lists.
        rows.Should().HaveCount(320);
        rows.Count(x => Read<CrackableData>(CrackableData.SECTION, x.Crackable).HasReward)
            .Should()
            .Be(310);

        foreach (var row in rows)
        {
            var data = Read<CrackableData>(CrackableData.SECTION, row.Crackable);

            data.Target.Should().BeGreaterThan(0, row.Name);
            row.States.Should().BePositive(row.Name);
            row.Usage.Should().BeOneOf([1, 2], row.Name);
            data.Rewards.Where(x => !x.IsValid).Should().BeEmpty(row.Name);
            data.Draws.SelectMany(x => x.Rewards).Where(x => !x.IsValid).Should().BeEmpty(row.Name);
        }
    }

    [Theory]
    [InlineData("bc_gift_14days", SubscriptionType.BuildersClub, 14)]
    [InlineData("bc_gift_31days", SubscriptionType.BuildersClub, 31)]
    [InlineData("hc_gift_14days", SubscriptionType.HabboClub, 14)]
    [InlineData("hc_gift_31days", SubscriptionType.HabboClub, 31)]
    public void The_club_boxes_hold_their_membership(string name, SubscriptionType type, int days)
    {
        var data = Crackable(name);

        data.Target.Should().Be(1);
        data.Rewards.Should()
            .ContainSingle()
            .Which.Should()
            .Match<CrackableReward>(x => x.Subscription == type && x.SubscriptionDays == days);
    }

    [Fact]
    public void Pinatas_are_everyones_walked_under_with_the_stick()
    {
        foreach (var row in Crackables().Where(x => x.Name.StartsWith("hblooza_pinata")))
        {
            var data = Crackable(row.Name);

            row.Usage.Should().Be(2, row.Name);
            row.Walkable.Should().BeTrue(row.Name);
            data.HitOn.Should().Be(CrackableHitOn.Walk, row.Name);
            data.RequiredEffectId.Should().Be(158, row.Name);
            data.Target.Should().Be(100, row.Name);
        }
    }

    [Fact]
    public void A_fallen_angel_gives_three_decorations_at_once_to_the_inventory_wearing_a_torch()
    {
        var data = Crackable("hween_c22_darkangel");

        data.Target.Should().Be(22);
        data.AcceptsEffect(5).Should().BeTrue();
        data.AcceptsEffect(0).Should().BeFalse();
        data.RewardPlacement.Should().Be(CrackablePlacement.Inventory);
        data.Rewards.Should().OnlyContain(x => x.Also.Length == 2);
    }

    [Fact]
    public void The_fossil_rock_takes_either_pickaxe()
    {
        var data = Crackable("dino_c22_fossilrock");

        data.AcceptsEffect(182).Should().BeTrue();
        data.AcceptsEffect(183).Should().BeTrue();
        data.AcceptsEffect(158).Should().BeFalse();
    }

    [Fact]
    public void A_coral_kingdom_chest_gives_three_commons_and_one_more_at_60_30_10()
    {
        var data = Crackable("coralking_c18_treasurechest");

        data.RewardPlacement.Should().Be(CrackablePlacement.Inventory);
        data.Draws.Should().HaveCount(2);
        data.Draws[0].Count.Should().Be(3);
        data.Draws[0].Rewards.Should().HaveCount(15);

        var extra = data.Draws[1].Rewards;
        var total = (double)extra.Sum(x => x.Weight);
        var common = data.Draws[0].Rewards.Select(x => x.Furni).ToHashSet();
        var rare = new[] { "clothing_r18_seawreath", "clothing_r18_goldfish" };

        (extra.Where(x => common.Contains(x.Furni)).Sum(x => x.Weight) / total).Should().Be(0.6);
        (extra.Where(x => rare.Contains(x.Furni)).Sum(x => x.Weight) / total).Should().Be(0.1);
    }

    [Fact]
    public void A_winter_palace_box_is_the_next_box_half_the_time_and_the_last_a_crown_of_frost()
    {
        var box = Crackable("xmas_c19_box1");
        var total = (double)box.Rewards.Sum(x => x.Weight);

        (box.Rewards.Single(x => x.Furni == "xmas_c19_box2").Weight / total).Should().Be(0.5);
        Crackable("xmas_c19_box6")
            .Rewards.Should()
            .ContainSingle()
            .Which.Furni.Should()
            .Be("clothing_icecrown");
    }

    [Theory]
    [InlineData("hblooza_pinata1", 4)]
    [InlineData("hblooza_pinata2", 6)]
    [InlineData("booster_c19_box1", 7)]
    [InlineData("habbo15_pumpkin1", 20)]
    [InlineData("mini_c24_magnifyingglass1", 6)]
    [InlineData("seaside_c26_chest", 8)]
    [InlineData("val_c22_brokenvan1", 4)]
    public void A_listed_crackable_holds_what_it_is_listed_with(string name, int rewards)
    {
        var data = Crackable(name);

        data.HasReward.Should().BeTrue();
        data.Rewards.Should().HaveCount(rewards);
    }

    [Fact]
    public void A_reissued_crackable_opens_like_the_one_it_reissues()
    {
        var first = Crackable("easter_c19_babyent");
        var second = Crackable("easter_c19_babyent2");

        second.Target.Should().Be(first.Target);
        second.RequiredEffectId.Should().Be(first.RequiredEffectId);
        second.FinalHitAchievement.Should().Be(first.FinalHitAchievement);
        second.Rewards.Should().BeEquivalentTo(first.Rewards);
    }

    [Fact]
    public void An_infected_plant_gives_its_next_stage_with_every_set_of_scrap()
    {
        var data = Crackable("hween_c25_infected1");

        data.Draws.Should().HaveCount(2);
        data.Draws[0]
            .Rewards.Should()
            .ContainSingle()
            .Which.Furni.Should()
            .Be("hween_c25_infected2");
        data.Draws[1].Rewards.Should().HaveCount(4).And.OnlyContain(x => x.Also.Length == 2);
    }

    [Fact]
    public void A_growing_plant_keeps_its_watering_can_and_achievement_with_its_contents()
    {
        var rose = Crackable("easter_c18_rose1");

        rose.Target.Should().Be(12);
        rose.RequiredEffectId.Should().Be(192);
        rose.FinalHitAchievement.Should().Be("AdvancedHorticulturist");
        rose.Rewards.Select(x => x.Furni)
            .Should()
            .BeEquivalentTo([
                "easter_c18_rose1",
                "easter_c18_rose2",
                "easter_c18_rose3",
                "easter_c18_rose4",
                "easter_c18_badflower",
            ]);
    }

    [Fact]
    public void Every_vending_section_reads_with_hand_items_to_give()
    {
        var rows = Vending();

        // 280 in the XML data and 91 newer.
        rows.Should().HaveCount(371);

        foreach (var row in rows)
        {
            Read<VendingMachineData>(VendingMachineData.SECTION, row.Vending)
                .HandItems.Should()
                .NotBeEmpty(row.Name)
                .And.OnlyContain(x => x > 0);
            row.Usage.Should().BeOneOf([1, 2], row.Name);
        }
    }

    [Theory]
    [InlineData("fridge", new[] { 3, 4, 5, 6 }, true)]
    [InlineData("rare_icecream", new[] { 4 }, true)]
    [InlineData("brbirthday_c25_coxinha", new[] { 169 }, false)]
    [InlineData("nft_samovar", new[] { 1 }, true)]
    [InlineData("nft_h25_xmasicm", new[] { 4 }, true)]
    public void A_vending_furni_hands_out_its_items(string name, int[] handItems, bool animates)
    {
        var data = Vending(name);

        data.HandItems.Should().Equal(handItems);
        data.Animates.Should().Be(animates);
    }

    [Theory]
    [InlineData("room_noob_fxremove", "effect_tile")]
    [InlineData("cpunk15_gunvender", "effect_provider")]
    [InlineData("fxbox_fx116", "effect_box")]
    [InlineData("hotel_c18_pool", "effect_area")]
    [InlineData("olympics_c16_crosstrainer", "effect_area_directional")]
    [InlineData("olympics_c16_treadmill", "effect_area_directional")]
    [InlineData("olympics_c16_trampoline", "effect_area")]
    [InlineData("pirate_sandtrap", "effect_trap")]
    [InlineData("attic15_mousetrap", "effect_trap")]
    [InlineData("circus_c24_clowncar", "effect_trap")]
    [InlineData("xmas_c24_brokenbaubles", "effect_trap")]
    [InlineData("xmas_c24_baubletrap", "effect_tile")]
    [InlineData("sunsetcafe_c20_shallow", "furniture_water_area")]
    [InlineData("bb_rnd_tele", "random_teleport")]
    [InlineData("hole", "floor_hole")]
    public void The_effect_furni_and_the_new_user_rooms_tiles_are_known(
        string name,
        string logic
    ) => StockFurnitureLogics.LogicOf(name).Should().Be(logic);
}
