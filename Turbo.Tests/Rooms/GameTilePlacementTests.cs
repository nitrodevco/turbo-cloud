using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A Battle Banzai or a Freeze tile lies on the bare floor, however it gets there. Habbo refused
/// one placed from Builders Club onto a box ("room.error.cant_set_item") and sent one moved there
/// by hand back where it stood (official client capture 2026-12-21, WIRED TEST). Ours kept the
/// tile off other furni only when wired moved it, so a player stacked one on a box.
/// </summary>
public sealed class GameTilePlacementTests
{
    private const int BOX = 1;
    private const int TILE = 2;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    private RoomActionModule Actions => _room.Harness.Module<RoomActionModule>();

    public GameTilePlacementTests()
    {
        _room.AddFloorItem(BOX, 3, 3, canWalk: false);
        _room.Harness.State.IsFurniLoaded = true;
    }

    [Theory]
    [InlineData(FurnitureBattleBanzaiTileLogic.LOGIC_NAME)]
    [InlineData(FurnitureFreezeTileLogic.LOGIC_NAME)]
    public async Task A_game_tile_from_the_inventory_is_placed_on_the_floor_and_not_on_a_box(
        string logic
    )
    {
        (await Furni.PlaceFloorItemAsync(Owner, NewTile(logic), 3, 3, Rotation.North, Ct))
            .Should()
            .BeFalse();
        Furni.TryGetItem(TILE, out _).Should().BeFalse();

        (await Furni.PlaceFloorItemAsync(Owner, NewTile(logic), 5, 5, Rotation.North, Ct))
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task A_game_tile_in_the_room_is_moved_across_the_floor_and_not_onto_a_box()
    {
        _room.AddBox<FurnitureFreezeTileLogic>(TILE, 1, 1, FurnitureFreezeTileLogic.LOGIC_NAME);

        (await Actions.MoveFloorItemByIdAsync(Owner, (RoomObjectId)TILE, 3, 3, Rotation.North, Ct))
            .Should()
            .BeFalse();
        (_room.FloorItem(TILE).X, _room.FloorItem(TILE).Y).Should().Be((1, 1));

        (await Actions.MoveFloorItemByIdAsync(Owner, (RoomObjectId)TILE, 5, 5, Rotation.North, Ct))
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task Another_furni_goes_onto_a_game_tile()
    {
        _room.AddBox<FurnitureBattleBanzaiTileLogic>(
            TILE,
            5,
            5,
            FurnitureBattleBanzaiTileLogic.LOGIC_NAME
        );

        (await Actions.MoveFloorItemByIdAsync(Owner, (RoomObjectId)BOX, 5, 5, Rotation.North, Ct))
            .Should()
            .BeTrue();
    }

    private static RoomFloorItem NewTile(string logic) => WiredRoom.NewFloorItem(TILE, 0, 0, logic);
}
