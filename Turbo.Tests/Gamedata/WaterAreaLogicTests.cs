using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the water furni get the water's logic: a new definition through the gamedata import, by
/// <see cref="StockFurnitureLogics"/> (the client knows them only as multistate) or a Morningstar
/// hotel's <c>water</c>. They were a list of classnames in the room settings, which held four of
/// the fifteen.
/// </summary>
public sealed class WaterAreaLogicTests
{
    private const string WATER = "furniture_water_area";

    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureWaterAreaLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    // Every furni whose visualization is furniture_water_area.
    [Theory]
    [InlineData("bw_water_1")]
    [InlineData("bw_water_2")]
    [InlineData("bw_nt_water_2")]
    [InlineData("dream_c24_waterfloor")]
    [InlineData("hween10_pond")]
    [InlineData("hween_c15_sdwater")]
    [InlineData("jp_c22_water")]
    [InlineData("jungle_c16_watertile")]
    [InlineData("seaside_c26_rainbowwater")]
    [InlineData("stackable_water")]
    [InlineData("stellar_c23_galaxywater")]
    [InlineData("sunsetcafe_c20_shallow")]
    [InlineData("thai_c21_crystalwater")]
    [InlineData("val13_water")]
    [InlineData("val15_water")]
    public void A_new_water_definition_gets_its_logic(string className)
    {
        NewDefinitions
            .LogicOf(className, "furniture_multistate", "other", REGISTERED)
            .Should()
            .Be(WATER);
    }

    [Fact]
    public void A_morningstar_water_maps_to_it() =>
        InteractionLogic.For("water", ProductType.Floor, REGISTERED).Should().Be(WATER);
}
