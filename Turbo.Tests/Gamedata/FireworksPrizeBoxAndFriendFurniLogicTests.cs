using FluentAssertions;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the fireworks, the recycler prize boxes and the friend furni get their logics: a new
/// definition through the gamedata import, by the client's name for its logic (the fireworks and
/// the boxes by the server's key behind <c>furniture_</c>, the love locks, the Habboween locks and
/// the Wild West wanted poster through the aliases); one of a Morningstar hotel by its interaction
/// type. The love locks had no way there but a Morningstar import, so a hotel built from Habbo's
/// gamedata ran its locks as plain furniture.
/// </summary>
public sealed class FireworksPrizeBoxAndFriendFurniLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureFireworksLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("fireworks_07", "furniture_fireworks", "other", FireworksFurniture.LOGIC_NAME)]
    [InlineData("nft_fireworks_13", "furniture_fireworks", "other", FireworksFurniture.LOGIC_NAME)]
    [InlineData("ecotron_box", "furniture_ecotron_box", "table", EcotronBox.LOGIC_NAME)]
    [InlineData("hs_box", "furniture_ecotron_box", "table", EcotronBox.LOGIC_NAME)]
    [InlineData("matic_box", "furniture_ecotron_box", "table", EcotronBox.LOGIC_NAME)]
    [InlineData("valentines_lovelock", "furniture_lovelock", "other", FriendFurniData.LOGIC_NAME)]
    [InlineData(
        "hween14_lovelock",
        "furniture_hween_lovelock",
        "other",
        FriendFurniData.LOGIC_NAME
    )]
    [InlineData(
        "wildwest_wanted_poster",
        "furniture_wildwest_wanted",
        "other",
        FriendFurniData.LOGIC_NAME
    )]
    public void A_new_definition_gets_its_logic(
        string className,
        string clientLogic,
        string clientCategory,
        string logic
    )
    {
        NewDefinitions
            .LogicOf(className, clientLogic, clientCategory, REGISTERED)
            .Should()
            .Be(logic);
        REGISTERED.Should().Contain(logic);
    }

    [Theory]
    [InlineData("fireworks", FireworksFurniture.LOGIC_NAME)]
    [InlineData("love_lock", FriendFurniData.LOGIC_NAME)]
    public void A_morningstar_interaction_maps_to_it(string interaction, string logic) =>
        InteractionLogic.For(interaction, ProductType.Floor, REGISTERED).Should().Be(logic);
}
