using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the furni that float get their logic: a new definition through the gamedata import, by
/// <see cref="StockFurnitureLogics"/> (the client knows them only as multistate) or a Morningstar
/// hotel's <c>water_item</c>.
/// </summary>
public sealed class FloatingLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureFloatingLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("bw_boat", FloatingFurniture.LOGIC_NAME)]
    [InlineData("habbo25_c25_paddleboat2", FloatingFurniture.LOGIC_NAME)]
    [InlineData("val13_gond_mid2", FloatingFurniture.LOGIC_NAME)]
    [InlineData("jungle_c16_bridgemid", DefaultFurnitureLogic.FLOOR)]
    [InlineData("seaside_c26_octopus", DefaultFurnitureLogic.FLOOR)]
    public void A_new_definition_gets_its_logic(string className, string logic)
    {
        NewDefinitions
            .LogicOf(className, "furniture_multistate", "other", REGISTERED)
            .Should()
            .Be(logic);
    }

    [Fact]
    public void A_morningstar_water_item_maps_to_it() =>
        InteractionLogic
            .For("water_item", ProductType.Floor, REGISTERED)
            .Should()
            .Be(FloatingFurniture.LOGIC_NAME);
}
