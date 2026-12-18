using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Guilds;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the group gate and the pressure, ring and arrow plates get their logics: a new definition
/// through the gamedata import (the gate by its classname, ahead of its client logic
/// <c>guild_customized</c>, which nobody could open; the plates by
/// <see cref="StockFurnitureLogics"/>); one of a Morningstar hotel by its interaction type.
/// </summary>
public sealed class GuildGateAndPressurePlateLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureGuildGateLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void A_new_group_gate_gets_its_own_and_is_bought_for_a_group()
    {
        var logic = NewDefinitions.LogicOf(
            "gld_gate",
            "furniture_guild_customized",
            "gate",
            REGISTERED
        );

        logic.Should().Be(GuildFurnitureLogicNames.GATE);
        GuildFurnitureLogicNames.IsGuildFurniture(logic).Should().BeTrue();
    }

    [Theory]
    [InlineData("wf_pressureplate")]
    [InlineData("wf_ringplate")]
    [InlineData("wf_arrowplate")]
    [InlineData("wf_arrowplate_8dir")]
    public void A_new_plate_gets_the_one_plate_logic(string className)
    {
        NewDefinitions
            .LogicOf(className, "furniture_multistate", "other", REGISTERED)
            .Should()
            .Be(FurniturePressurePlateLogic.LOGIC_NAME);
        REGISTERED.Should().Contain(FurniturePressurePlateLogic.LOGIC_NAME);
    }

    [Theory]
    [InlineData("guild_gate", GuildFurnitureLogicNames.GATE)]
    [InlineData("guild_furni", GuildFurnitureLogicNames.CUSTOMIZED)]
    [InlineData("pressureplate", FurniturePressurePlateLogic.LOGIC_NAME)]
    public void A_morningstar_interaction_maps_to_it(string interaction, string logic) =>
        InteractionLogic.For(interaction, ProductType.Floor, REGISTERED).Should().Be(logic);
}
