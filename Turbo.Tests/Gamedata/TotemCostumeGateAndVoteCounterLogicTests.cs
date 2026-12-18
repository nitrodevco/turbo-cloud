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
/// How the totems' pieces, the Costume Gate and the Vote Counter get their logics: a new
/// definition through the gamedata import (by its classname, by the client's name for its logic,
/// or by <see cref="StockFurnitureLogics"/>); one of a Morningstar hotel by its interaction type.
/// </summary>
public sealed class TotemCostumeGateAndVoteCounterLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureTotemLegLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("totem_leg", "furniture_multistate", FurnitureTotemLegLogic.LOGIC_NAME)]
    [InlineData("totem_head", "furniture_multistate", FurnitureTotemHeadLogic.LOGIC_NAME)]
    [InlineData("totem_planet", "furniture_multistate", FurnitureTotemPlanetLogic.LOGIC_NAME)]
    [InlineData("lt_r26_totem1", "furniture_multistate", FurnitureTotemLegLogic.LOGIC_NAME)]
    [InlineData("lt_r26_totem2", "furniture_multistate", FurnitureTotemHeadLogic.LOGIC_NAME)]
    [InlineData("lt_r26_totem3", "furniture_multistate", FurnitureTotemPlanetLogic.LOGIC_NAME)]
    [InlineData("costume_gate", "furniture_multistate", FurnitureCostumeGateLogic.LOGIC_NAME)]
    [InlineData("vote_count_add", "furniture_vote_counter", FurnitureVoteCounterLogic.LOGIC_NAME)]
    public void A_new_definition_gets_its_logic(string className, string clientLogic, string logic)
    {
        NewDefinitions.LogicOf(className, clientLogic, "other", REGISTERED).Should().Be(logic);
        REGISTERED.Should().Contain(logic);
    }

    [Theory]
    [InlineData("totem_leg", FurnitureTotemLegLogic.LOGIC_NAME)]
    [InlineData("totem_head", FurnitureTotemHeadLogic.LOGIC_NAME)]
    [InlineData("totem_planet", FurnitureTotemPlanetLogic.LOGIC_NAME)]
    [InlineData("vote_counter", FurnitureVoteCounterLogic.LOGIC_NAME)]
    public void A_morningstar_interaction_maps_to_it(string interaction, string logic) =>
        InteractionLogic.For(interaction, ProductType.Floor, REGISTERED).Should().Be(logic);

    // Morningstar knows the Costume Gate as plain furniture, which its name alone tells apart.
    [Theory]
    [InlineData("costume_gate", FurnitureCostumeGateLogic.LOGIC_NAME)]
    [InlineData("vote_count_add", FurnitureVoteCounterLogic.LOGIC_NAME)]
    [InlineData("vote_count_add2", null)]
    [InlineData("lt_r26_totem4", null)]
    public void One_left_as_plain_furniture_is_known_by_its_name(string className, string? logic) =>
        StockFurnitureLogics.LogicOf(className).Should().Be(logic);
}
