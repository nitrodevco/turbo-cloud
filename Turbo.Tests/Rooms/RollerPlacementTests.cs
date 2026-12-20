using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// No roller goes on a roller, and a roller carries nothing bigger than one tile. A roller from
/// the inventory went on one anyway: a new item has no logic until it is placed, and the spot was
/// checked before it had one, so it was not known for a roller there.
/// </summary>
public sealed class RollerPlacementTests
{
    private const int ROLLER = 1;
    private const int NEW_ITEM = 2;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    public RollerPlacementTests()
    {
        _room.AddFloorItem(ROLLER, 2, 2, "roller", createLogic: (factory, ctx) =>
            new FurnitureRollerLogic(factory, ctx)
        );
        _room.Harness.State.IsFurniLoaded = true;
    }

    [Theory]
    [InlineData("roller", 1, false)]
    [InlineData("default_floor", 2, false)]
    [InlineData("default_floor", 1, true)]
    public async Task A_new_item_from_the_inventory_goes_on_a_roller_only_when_it_may(
        string logic,
        int width,
        bool placed
    )
    {
        var item = WiredRoom.NewFloorItem(NEW_ITEM, 0, 0, logic, width: width);

        (await Furni.PlaceFloorItemAsync(Owner, item, 2, 2, Rotation.North, Ct))
            .Should()
            .Be(placed);

        Furni.TryGetItem(NEW_ITEM, out _).Should().Be(placed);
    }

    [Fact]
    public void A_roller_in_the_room_is_not_moved_onto_another()
    {
        var other = _room.AddFloorItem(NEW_ITEM, 5, 5, "roller", createLogic: (factory, ctx) =>
            new FurnitureRollerLogic(factory, ctx)
        );

        Furni.CanPlaceFloorItem((RoomObjectId)NEW_ITEM, 2, 2, other.Rotation).Should().BeFalse();
        Furni.CanPlaceFloorItem((RoomObjectId)NEW_ITEM, 3, 3, other.Rotation).Should().BeTrue();
    }
}
