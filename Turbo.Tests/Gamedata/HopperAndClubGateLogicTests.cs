using FluentAssertions;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the HC Gate, the HC Room Hopper and the Costume Hopper get their logics, each registered
/// under its classname: a new definition through the gamedata import, which gives a classname's
/// own logic before its client category (the gate is a <c>gate</c>) or its client logic (the
/// hoppers are <c>furniture_random_teleport</c>, the Banzai teleporter's); one of a Morningstar
/// hotel by its interaction type.
/// </summary>
public sealed class HopperAndClubGateLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureClubGateLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Each_is_a_logic_the_server_registers_under_its_classname()
    {
        REGISTERED
            .Should()
            .Contain([
                FurnitureClubGateLogic.LOGIC_NAME,
                FurnitureClubHopperLogic.LOGIC_NAME,
                FurnitureCostumeHopperLogic.LOGIC_NAME,
            ]);
        FurnitureClubGateLogic.LOGIC_NAME.Should().Be("vip_gate");
        FurnitureClubHopperLogic.LOGIC_NAME.Should().Be("vip_hopper");
        FurnitureCostumeHopperLogic.LOGIC_NAME.Should().Be("hween12_costume_hopper");
    }

    [Theory]
    [InlineData("vip_gate", "furniture_multistate", "gate")]
    [InlineData("vip_hopper", "furniture_random_teleport", "other")]
    [InlineData("hween12_costume_hopper", "furniture_random_teleport", "other")]
    public void A_new_definition_from_the_gamedata_import_gets_its_own(
        string className,
        string clientLogic,
        string clientCategory
    ) =>
        NewDefinitions
            .LogicOf(className, clientLogic, clientCategory, REGISTERED)
            .Should()
            .Be(className);

    [Theory]
    [InlineData("club_gate", "vip_gate")]
    [InlineData("club_hopper", "vip_hopper")]
    [InlineData("costume_hopper", "hween12_costume_hopper")]
    public void A_morningstar_interaction_maps_to_it(string interaction, string logic) =>
        InteractionLogic.For(interaction, ProductType.Floor, REGISTERED).Should().Be(logic);
}
