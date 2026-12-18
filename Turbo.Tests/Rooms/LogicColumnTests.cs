using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A room runs the logic a definition's logic column names, as it is: what a classname stands
/// for is the furni library's to know, on import and in its fix, not the room's. A logic that
/// reads its definition's custom params says so, for the furni library's tag.
/// </summary>
public sealed class LogicColumnTests
{
    private readonly WiredRoom _room = new(8, 8);

    [Theory]
    [InlineData("bw_boat")]
    [InlineData("horse_saddle1")]
    [InlineData("bc_block_0_recolorable")]
    public void A_furni_on_the_default_logic_runs_it_whatever_its_classname(string className)
    {
        var item = _room.AddFloorItem(20, 2, 2, className: className);

        _room
            .Harness.LogicProvider.CreateLogicInstance(
                DefaultFurnitureLogic.FLOOR,
                new RoomFloorItemContext(_room.Harness.Room, item)
            )
            .Should()
            .BeOfType<FurnitureFloorLogic>();
    }

    [Theory]
    [InlineData("effect_tile", true)]
    [InlineData("pet_saddle", true)]
    [InlineData(MultiHeightFurniture.LOGIC_NAME, true)]
    [InlineData(PurchasableClothing.LOGIC_NAME, true)]
    [InlineData("gate", false)]
    [InlineData(DefaultFurnitureLogic.FLOOR, false)]
    [InlineData("no_such_logic", false)]
    public void A_logic_says_whether_it_reads_custom_params(string logic, bool needs) =>
        _room.Harness.LogicProvider.NeedsCustomParams(logic).Should().Be(needs);
}
