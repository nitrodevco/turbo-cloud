using FluentAssertions;
using Turbo.Database.Furniture;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The effect furni Sulake's data names, the Banzai teleporter and the Black Hole are known by
/// the stock table (<see cref="StockFurnitureLogics"/>), with no pack installed: their logic
/// reads nothing a pack would have to bring.
/// </summary>
public sealed class EffectFurniStockLogicTests
{
    [Theory]
    [InlineData("room_noob_fxremove", "effect_tile")]
    [InlineData("cpunk15_gunvender", "effect_provider")]
    [InlineData("fxbox_fx116", "effect_box")]
    [InlineData("hotel_c18_pool", "effect_area")]
    [InlineData("bb_rnd_tele", "random_teleport")]
    [InlineData("hole", "floor_hole")]
    public void The_effect_furni_and_the_new_user_rooms_tiles_are_known(
        string name,
        string logic
    ) => StockFurnitureLogics.LogicOf(name).Should().Be(logic);

    // They were known by the tables the server was built with. A pack says what they do now, so
    // without one they are plain furniture.
    [Theory]
    [InlineData("fridge")]
    [InlineData("bc_gift_14days")]
    [InlineData("ranch_c26_workbench")]
    public void A_vending_furni_a_crackable_and_a_crafting_table_are_not(string name) =>
        StockFurnitureLogics.LogicOf(name).Should().BeNull();
}
