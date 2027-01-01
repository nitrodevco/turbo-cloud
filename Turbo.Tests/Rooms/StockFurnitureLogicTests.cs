using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Pets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Habbo's pet products and badge displays have logics of other names, given only by their
/// migrations to the definitions a hotel had when they ran. A new hotel imports its furniture
/// after them, so its food bowls, nests, seeds and badge displays were plain furniture: a pet
/// never ate, a badge display showed no badge. The furni library gives a definition the logic its
/// classname stands for, and a room runs the logic its definition names: a logic staff chose too.
/// </summary>
public sealed class StockFurnitureLogicTests
{
    [Theory]
    [InlineData("petfood1", typeof(FurniturePetFoodLogic))]
    [InlineData("nest", typeof(FurniturePetNestLogic))]
    [InlineData("pet_basket_blue", typeof(FurniturePetNestLogic))]
    [InlineData("toy2*1", typeof(FurniturePetToyLogic))]
    [InlineData("mnstr_seed_rare", typeof(FurnitureMonsterplantSeedLogic))]
    [InlineData("mnstr_rebreed_2", typeof(FurniturePetRebreedLogic))]
    [InlineData("badge_display_large", typeof(FurnitureBadgeDisplayLogic))]
    public void A_stock_furni_gets_the_logic_its_classname_stands_for(
        string classname,
        Type expected
    )
    {
        var logic = NewDefinitions.LogicOf(classname);

        logic.Should().Be(NewDefinitions.KeyOf(expected));
        LogicOf(classname, logic).Should().BeOfType(expected);
    }

    /// <summary>
    /// What the stock table leaves out stays plain: a nest with something in it
    /// (<c>NOT LIKE 'nest_with_%'</c>), a name the rebreed products' escaped underscore does not
    /// match (<c>mnstr\_rebreed%</c>), and a chair.
    /// </summary>
    [Theory]
    [InlineData("nest_with_sofa")]
    [InlineData("mnstrXrebreed")]
    [InlineData("chair_norja")]
    public void A_name_the_table_does_not_match_stays_plain_furniture(string classname) =>
        NewDefinitions.LogicOf(classname).Should().Be(DefaultFurnitureLogic.FLOOR);

    [Fact]
    public void A_logic_staff_gave_a_stock_furni_is_kept() =>
        LogicOf("petfood1", "pet_toy").Should().BeOfType<FurniturePetToyLogic>();

    /// <summary>Furni whose data says nothing of what stepping on them does.</summary>
    [Theory]
    [InlineData("olympics_c16_crosstrainer", "effect_area_directional")]
    [InlineData("olympics_c16_treadmill", "effect_area_directional")]
    [InlineData("olympics_c16_trampoline", "effect_area")]
    [InlineData("pirate_sandtrap", "effect_trap")]
    [InlineData("attic15_mousetrap", "effect_trap")]
    [InlineData("circus_c24_clowncar", "effect_trap")]
    [InlineData("xmas_c24_brokenbaubles", "effect_trap")]
    [InlineData("xmas_c24_baubletrap", "effect_tile")]
    [InlineData("sunsetcafe_c20_shallow", "furniture_water_area")]
    public void A_stock_furni_that_acts_on_who_steps_on_it_gets_that_logic(
        string classname,
        string expected
    ) => NewDefinitions.LogicOf(classname).Should().Be(expected);

    private static object LogicOf(string classname, string definitionLogic)
    {
        var room = new WiredRoom();
        var item = room.AddFloorItem(40, 1, 1, classname);

        item.GetType()
            .GetProperty(nameof(item.Definition))!
            .SetValue(item, item.Definition with { LogicName = definitionLogic });

        return room.Harness.LogicProvider.CreateLogicInstance(
            definitionLogic,
            new RoomFloorItemContext(room.Harness.Room, item)
        );
    }
}
