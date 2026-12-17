using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Furniture.Wall;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Wall;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A furni whose definition names a logic it cannot run (one nothing registered, or the other
/// kind of furni's) is plain furniture of its own kind. A wall item fell back to floor
/// furniture's logic, which it cannot be given either, and the exception stopped the room's whole
/// furni load: the wheel of fortune, wall furni with a floor logic, did so in any room it was in.
/// </summary>
public sealed class FurniLogicKindTests
{
    private const int WALL_ITEM = 20;
    private const int CHAIR = 10;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("no_such_logic")]
    [InlineData("gate")]
    [InlineData(DefaultFurnitureLogic.FLOOR)]
    public async Task A_room_loads_whole_with_a_wall_item_whose_logic_it_cannot_run(string logic)
    {
        var room = await LoadAsync(WallItem(logic));

        room.Harness.State.ItemsById[CHAIR].Logic.Should().BeOfType<FurnitureGateLogic>();
        room.Harness.State.ItemsById[WALL_ITEM].Logic.GetType().Should().Be<FurnitureWallLogic>();
        room.Harness.State.IsFurniLoaded.Should().BeTrue();
    }

    [Fact]
    public void A_floor_item_with_a_wall_logic_is_plain_floor_furniture()
    {
        var room = new WiredRoom();
        var item = WiredRoom.NewFloorItem(CHAIR, 1, 1, "dimmer");

        room.Harness.Room.ObjectModule.EnsureLogic(item).Should().BeTrue();

        item.Logic.GetType().Should().Be<FurnitureFloorLogic>();
    }

    // A fallback is the type's answer until the type itself changes, not a stale logic to remake
    // each time the room looks for one (a plugin loading or unloading).
    [Fact]
    public async Task A_fallback_is_not_taken_for_a_stale_logic()
    {
        var room = await LoadAsync(WallItem("gate"));
        var item = room.Harness.State.ItemsById[WALL_ITEM];
        var fallback = item.Logic;

        await room.Harness.Room.ObjectModule.RebindStaleLogicsAsync(Ct);

        item.Logic.Should().BeSameAs(fallback);
    }

    [Fact]
    public async Task The_wheel_of_fortune_on_the_wall_spins_and_stops_on_a_segment()
    {
        var room = await LoadAsync(WallItem("habbo_wheel"));
        var wheel = (RoomWallItem)room.Harness.State.ItemsById[WALL_ITEM];

        // Across the room from it: the client asks for no distance.
        room.Enter(1, 7, 7);

        (await SpinAsync(room, 101)).Should().BeTrue();
        wheel.Logic.StuffData.GetState().Should().Be(WheelStates.SPINNING);
        (await SpinAsync(room, 101)).Should().BeFalse("it is spinning already");

        await PassTimeAsync(room);

        wheel
            .Logic.StuffData.GetState()
            .Should()
            .BeInRange(WheelStates.MIN_VALUE, WheelStates.MAX_VALUE);
        (await SpinAsync(room, 999)).Should().BeFalse("they are not in the room");
    }

    [Fact]
    public async Task A_wheel_keeps_its_segment_when_its_room_loads()
    {
        var room = await LoadAsync(Wheel(7));

        State(room).Should().Be(7);

        await PassTimeAsync(room);

        State(room).Should().Be(7);
    }

    [Fact]
    public async Task A_wheel_whose_room_unloaded_mid_spin_is_as_nobody_had_spun_it()
    {
        var room = await LoadAsync(Wheel(WheelStates.SPINNING));

        State(room).Should().Be(WheelStates.UNSPUN);

        await PassTimeAsync(room);

        State(room).Should().Be(WheelStates.UNSPUN, "the spin is over");
    }

    [Theory]
    [InlineData(7, true)]
    [InlineData(7, false)]
    [InlineData(WheelStates.SPINNING, true)]
    [InlineData(WheelStates.SPINNING, false)]
    public async Task A_wheel_picked_up_or_placed_is_as_nobody_had_spun_it(int state, bool pickedUp)
    {
        var wheel = Wheel(state);
        var room = await LoadAsync(pickedUp ? wheel : WallItem("default_wall"));
        var ctx = ActionContext.CreateForSystem(1);

        if (pickedUp)
        {
            (await room.Harness.Room.ObjectModule.RemoveObjectAsync(ctx, wheel, Ct))
                .Should()
                .BeTrue();
        }
        else
        {
            room.Harness.State.ItemsById.Remove(wheel.ObjectId);
            (
                await room
                    .Harness.Module<RoomFurniModule>()
                    .PlaceWallItemAsync(ctx, wheel, 0, 2, Altitude.Zero, 4, Rotation.North, Ct)
            )
                .Should()
                .BeTrue();
        }

        wheel.Logic.StuffData.GetState().Should().Be(WheelStates.UNSPUN);
        wheel.ExtraData.GetJsonString().Should().Contain("\"0\"");

        await PassTimeAsync(room);

        wheel.Logic.StuffData.GetState().Should().Be(WheelStates.UNSPUN, "nobody spun it");
    }

    private static int State(WiredRoom room) =>
        room.Harness.State.ItemsById[WALL_ITEM].Logic.StuffData.GetState();

    private static Task PassTimeAsync(WiredRoom room)
    {
        room.Harness.Clock.AdvanceMs(60_000);

        return room.Harness.Room.TimerSystem.ProcessTimersAsync(room.Harness.NowMs(), Ct);
    }

    /// <summary>A wheel with that state in its row.</summary>
    private static RoomWallItem Wheel(int state)
    {
        var wheel = WallItem("habbo_wheel");

        wheel.SetExtraData($$$"""{"stuff":{"Data":"{{{state}}}"}}""");

        return wheel;
    }

    private static Task<bool> SpinAsync(WiredRoom room, int playerId) =>
        room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer((PlayerId)playerId, (RoomId)1),
            WALL_ITEM,
            new SpinWheelInteraction(),
            Ct
        );

    /// <summary>A room that read a gate and the wall item from its rows.</summary>
    private static async Task<WiredRoom> LoadAsync(RoomWallItem wallItem)
    {
        var room = new WiredRoom();

        room.Harness.State.IsFurniLoaded = false;
        room.Harness.Fakes.Handlers["LoadByRoomIdAsync"] = _ =>
            Task.FromResult<(
                IReadOnlyList<IRoomFloorItem>,
                IReadOnlyList<IRoomWallItem>,
                IReadOnlyDictionary<PlayerId, string>
            )>(
                (
                    [WiredRoom.NewFloorItem(CHAIR, 1, 1, "gate")],
                    [wallItem],
                    new Dictionary<PlayerId, string>()
                )
            );
        await room.Harness.Module<RoomFurniModule>().EnsureFurniLoadedAsync(Ct);

        return room;
    }

    private static RoomWallItem WallItem(string logic)
    {
        var floor = WiredRoom.NewFloorItem(WALL_ITEM, 0, 0, logic, className: "some_wall_item");
        var item = new RoomWallItem
        {
            ObjectId = WALL_ITEM,
            OwnerId = 1,
            OwnerName = "test",
            Definition = floor.Definition with { ProductType = ProductType.Wall },
        };

        item.SetExtraData(null);

        return item;
    }
}
