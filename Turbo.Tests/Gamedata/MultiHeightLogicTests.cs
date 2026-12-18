using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the furni whose height follows their state get their logic: a new definition through the
/// gamedata import (by the client's logic, or by <see cref="StockFurnitureLogics"/> where the
/// client knows it only as multistate, or by the negative step of a building block that goes
/// down).
/// </summary>
public sealed class MultiHeightLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureMultiHeightLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("eleblock1", "furniture_multiheight", MultiHeightFurniture.LOGIC_NAME)]
    [InlineData("a_later_platform", "furniture_multiheight", MultiHeightFurniture.LOGIC_NAME)]
    [InlineData("hs_stage_blue", "furniture_multistate", MultiHeightFurniture.LOGIC_NAME)]
    [InlineData("hs_stage_green", "furniture_multistate", DefaultFurnitureLogic.FLOOR)]
    [InlineData("bc_block_1_recolorable", "furniture_recolorable", RecolorableData.LOGIC_NAME)]
    public void A_new_definition_gets_its_logic(string className, string clientLogic, string logic)
    {
        NewDefinitions.LogicOf(className, clientLogic, "other", REGISTERED).Should().Be(logic);
    }
}
