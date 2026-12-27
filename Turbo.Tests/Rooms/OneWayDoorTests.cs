using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A one-way gate, as the official client capture of 2026-10-17 has one at direction 2: entered
/// from the tile its direction points at, it sends OneWayDoorStatus 1, walks the avatar through
/// to the tile behind and sends 0 as it arrives; from behind nothing happens. The item's data
/// never changes, and the message carries a third int, 0.
/// </summary>
public sealed class OneWayDoorTests
{
    private const int GATE = 90;
    private const int OWNER_AVATAR = 1;
    private const int OWNER = 100 + OWNER_AVATAR;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);
    private long _now;

    public OneWayDoorTests()
    {
        _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
        {
            OwnerId = (PlayerId)OWNER,
        };
    }

    [Fact]
    public async Task Entered_from_the_front_it_walks_the_avatar_through_and_shuts_on_arrival()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        var gate = AddGate(5, 5, Rotation.East);
        var legacy = gate.Logic.GetLegacyString();

        (await EnterAsync()).Should().BeTrue();
        Statuses().Should().Equal(1);

        var gateIdx = _room.Map.ToIdx(5, 5);
        var path = new List<(int, int)>();
        bool? occupiedAtShut = null;

        for (var tick = 0; tick < 30 && (avatar.IsWalking || occupiedAtShut is null); tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            path.Add((avatar.X, avatar.Y));
            await RunTimersAsync();

            if (occupiedAtShut is null && Statuses().Count() == 2)
                occupiedAtShut = _room.TileFlags()[gateIdx].Has(RoomTileFlags.AvatarOccupied);
        }

        path.Distinct().Should().Equal((6, 5), (5, 5), (4, 5));
        Statuses().Should().Equal(1, 0);
        occupiedAtShut
            .Should()
            .BeFalse("it shuts once the avatar is off it, on its way to the back");
        gate.Logic.GetLegacyString().Should().Be(legacy);
        _room.Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>().Should().BeEmpty();
        _room.TileFlags()[gateIdx].Has(RoomTileFlags.Walkable).Should().BeFalse();
    }

    [Fact]
    public async Task Entered_on_the_last_step_onto_the_front_tile_it_lets_the_avatar_through()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 7, 5);
        AddGate(5, 5, Rotation.East);

        (
            await _room.Harness.Room.WalkAvatarToAsync(
                ActionContext.CreateForPlayer(OWNER, 1),
                6,
                5,
                Ct
            )
        )
            .Should()
            .BeTrue();
        _now += 10_000;
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);

        (await EnterAsync()).Should().BeTrue();

        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }

        (avatar.X, avatar.Y).Should().Be((4, 5));
    }

    [Fact]
    public async Task Entered_from_behind_nothing_happens()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 4, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeFalse();

        Statuses().Should().BeEmpty();
        avatar.IsWalking.Should().BeFalse();
        (avatar.X, avatar.Y).Should().Be((4, 5));
    }

    // Official client, live, 2026-12-25: a gate with its exit blocked is still entered, and lets
    // the avatar out once the way is free (there a furni blocked it). Turbo refused to open.
    [Fact]
    public async Task With_someone_on_the_way_out_the_avatar_waits_in_the_gate_and_walks_on_once_they_leave()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        var blocker = _room.Enter(2, 4, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((5, 5));
        avatar.IsWalking.Should().BeFalse();
        Statuses().Should().Equal(1);
        _room
            .TileFlags()[_room.Map.ToIdx(5, 5)]
            .Has(RoomTileFlags.Walkable)
            .Should()
            .BeFalse("nobody else walks through the gate while it waits open");

        (await WalkAsync(blocker, 1, 5)).Should().BeTrue();
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((4, 5));
        Statuses().Should().Equal(1, 0);
    }

    [Fact]
    public async Task With_the_way_out_taken_during_the_walk_through_it_lets_the_avatar_out_later()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        await RunAsync(1);

        var blocker = _room.Enter(2, 4, 5);

        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((5, 5));
        Statuses().Should().Equal(1);

        (await WalkAsync(blocker, 1, 5)).Should().BeTrue();
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((4, 5));
        Statuses().Should().Equal(1, 0);
    }

    // Nobody else may walk into the gate meanwhile, which used to refuse the turn as if the one in
    // it had nothing to stand on.
    [Fact]
    public async Task Turned_with_someone_waiting_in_it_the_gate_lets_them_out_the_new_way()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        _room.Enter(2, 4, 5);
        var gate = AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        await RunAsync(20);
        (avatar.X, avatar.Y).Should().Be((5, 5));

        (
            await _room.Harness.Room.MoveFloorItemByIdAsync(
                ActionContext.CreateForPlayer(OWNER, 1),
                GATE,
                5,
                5,
                Rotation.South,
                Ct
            )
        )
            .Should()
            .Be(FurniturePlacementResultType.Done);

        gate.Rotation.Should().Be(Rotation.South);

        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((5, 4));
        Statuses().Should().Equal(1, 0);
    }

    // Official client, live, 2026-12-25: status 0 came with the walk order, before the first step.
    [Fact]
    public async Task An_avatar_waiting_in_the_gate_may_walk_back_and_it_shuts_as_they_set_off()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        _room.Enter(2, 4, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        await RunAsync(20);

        (await OrderWalkAsync(7, 5)).Should().BeTrue();

        (avatar.X, avatar.Y).Should().Be((5, 5));
        Statuses().Should().Equal(1, 0);

        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((7, 5));
        Statuses().Should().Equal(1, 0);
    }

    [Fact]
    public async Task A_walk_elsewhere_ordered_before_the_first_step_shuts_the_gate_without_them()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        (await OrderWalkAsync(8, 5)).Should().BeTrue();

        Statuses().Should().Equal(1, 0);

        (await PathAsync(avatar)).Should().Equal((6, 5), (7, 5), (8, 5));
        Statuses().Should().Equal(1, 0);

        await RunAsync(5);
        (await OrderWalkAsync(6, 5)).Should().BeTrue();
        await RunAsync(20);

        (await EnterAsync()).Should().BeTrue("it lets them through another time");
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((4, 5));
        Statuses().Should().Equal(1, 0, 1, 0);
    }

    // A press on the gate walks to its tile as well as using it, so this order comes with most uses.
    [Fact]
    public async Task A_walk_to_the_gates_own_tile_leaves_the_pass_as_it_is()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        (await OrderWalkAsync(5, 5)).Should().BeFalse();

        Statuses().Should().Equal(1);
        (await PathAsync(avatar)).Should().Equal((6, 5), (5, 5), (4, 5));

        await RunAsync(5);

        Statuses().Should().Equal(1, 0);
    }

    [Fact]
    public async Task A_walk_to_the_way_out_goes_round_the_gate_and_shuts_it()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        (await OrderWalkAsync(4, 5)).Should().BeTrue();

        Statuses().Should().Equal(1, 0);

        var path = await PathAsync(avatar);

        path.Should().NotContain((5, 5));
        path[^1].Should().Be((4, 5));
    }

    [Fact]
    public async Task A_walk_refused_while_they_wait_leaves_the_gate_open_and_them_waiting()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 6, 5);
        var blocker = _room.Enter(2, 4, 5);
        AddGate(5, 5, Rotation.East);

        (await EnterAsync()).Should().BeTrue();
        await RunAsync(20);

        (await OrderWalkAsync(4, 5)).Should().BeFalse();
        Statuses().Should().Equal(1);

        (await WalkAsync(blocker, 1, 5)).Should().BeTrue();
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((4, 5));
        Statuses().Should().Equal(1, 0);
    }

    // Official client, live, 2026-12-25: a gate with a hole behind it, and one at the map's edge.
    [Theory]
    [InlineData(5, true)]
    [InlineData(0, false)]
    public async Task With_no_floor_behind_it_the_avatar_still_goes_in_and_comes_back(
        int gateX,
        bool hasHoleBehind
    )
    {
        var avatar = _room.Enter(OWNER_AVATAR, gateX + 1, 5);
        AddGate(gateX, 5, Rotation.East);

        if (hasHoleBehind)
            _room.Harness.State.TileFlags[_room.Map.ToIdx(gateX - 1, 5)] = RoomTileFlags.Disabled;

        (await EnterAsync()).Should().BeTrue();
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((gateX, 5));
        Statuses().Should().Equal(1);

        (await OrderWalkAsync(gateX + 2, 5)).Should().BeTrue();
        await RunAsync(20);

        (avatar.X, avatar.Y).Should().Be((gateX + 2, 5));
        Statuses().Should().Equal(1, 0);
    }

    [Fact]
    public async Task A_shut_gate_cannot_be_walked_onto()
    {
        _room.Enter(OWNER_AVATAR, 6, 5);
        AddGate(5, 5, Rotation.East);

        (
            await _room.Harness.Room.WalkAvatarToAsync(
                ActionContext.CreateForPlayer(OWNER, 1),
                5,
                5,
                Ct
            )
        )
            .Should()
            .BeFalse();
    }

    // W2 action.0.B2b / action.15.B2: Toggle Furni State and Toggle To Random State picking the
    // gate only flashed, no ObjectDataUpdate for it (official client capture 2026-10-24
    // 23-12-11, 2/2 + 3/3).
    [Theory]
    [InlineData("wf_act_toggle_state")]
    [InlineData("wf_act_toggle_to_rnd")]
    public async Task Wired_toggles_leave_the_gate_as_it_is(string logic)
    {
        var gate = AddGate(5, 5, Rotation.East);
        var legacy = gate.Logic.GetLegacyString();
        FurnitureWiredActionLogic toggle =
            logic == "wf_act_toggle_state"
                ? _room.AddBox<WiredActionToggleItemState>(7, 0, 0, logic)
                : _room.AddBox<WiredActionToggleToRandomState>(7, 0, 0, logic);

        (
            await _room.SaveAsync<UpdateActionMessage>(
                7,
                intParams: logic == "wf_act_toggle_state" ? [0] : [],
                stuffIds: [GATE],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        for (var run = 0; run < 4; run++)
        {
            var ctx = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };

            await toggle.ExecuteAsync(ctx, Ct);

            ctx.FloorItemStateUpdates.Should().BeEmpty();
        }

        gate.Logic.GetLegacyString().Should().Be(legacy);
    }

    [Fact]
    public void The_status_carries_a_third_int_zero()
    {
        var packet = PacketHarness.Encode(
            new OneWayDoorStatusMessageComposer { FurniId = 7, Status = 1 }
        );

        (packet.PopInt(), packet.PopInt(), packet.PopInt()).Should().Be((7, 1, 0));
        packet.Remaining.Should().Be(0);
    }

    private Task<bool> EnterAsync() =>
        _room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            GATE,
            new EnterOneWayDoorInteraction(),
            Ct
        );

    // A walk the player asks for themselves, as a click on the floor does.
    private Task<bool> OrderWalkAsync(int x, int y) =>
        _room.Harness.Room.WalkAvatarToAsync(ActionContext.CreateForPlayer(OWNER, 1), x, y, Ct);

    // The tiles of the walk the avatar is on, the one it stands on first.
    private async Task<List<(int X, int Y)>> PathAsync(IRoomAvatar avatar)
    {
        var path = new List<(int X, int Y)>();

        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            await RunAsync(1);

            if (path.Count == 0 || path[^1] != (avatar.X, avatar.Y))
                path.Add((avatar.X, avatar.Y));
        }

        return path;
    }

    private Task<bool> WalkAsync(IRoomAvatar avatar, int x, int y) =>
        _room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(avatar, x, y, Ct);

    // Avatar ticks, each with a second of room time and the timers it brings due.
    private async Task RunAsync(int ticks)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            _room.Clock.AdvanceMs(1000);
            await _room
                .Harness.Module<RoomTimerSystem>()
                .ProcessTimersAsync(_room.Harness.NowMs(), Ct);
        }
    }

    private IEnumerable<int> Statuses() =>
        _room.Harness.Fakes.SentToRoom<OneWayDoorStatusMessageComposer>().Select(x => x.Status);

    // One avatar tick ahead: far enough for the gate's own timer, short of its fallback.
    private Task RunTimersAsync() =>
        _room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(_room.Harness.NowMs() + 600, Ct);

    private IRoomFloorItem AddGate(int x, int y, Rotation rotation)
    {
        var item = new RoomFloorItem
        {
            ObjectId = GATE,
            OwnerId = OWNER,
            OwnerName = "owner",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = 1000 + GATE,
                SpriteId = 1000 + GATE,
                Name = "one_way_door*1",
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                LogicName = "one_way_door",
                TotalStates = 2,
                Width = 1,
                Length = 1,
                StackHeight = Altitude.Zero,
                CanStack = false,
                CanWalk = false,
                CanSit = false,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
                UsagePolicy = FurnitureUsageType.Controller,
                CustomParams = "",
                ExtraData = null,
            },
        };

        item.SetExtraData(null);
        item.SetPosition(x, y);
        item.SetPositionZ(Altitude.Zero);
        item.SetRotation(rotation);
        item.SetLogic(
            new FurnitureOneWayDoorLogic(
                _room.StuffData,
                new RoomFloorItemContext(_room.Harness.Room, item)
            )
        );

        _room.Harness.State.ItemsById.Add(item);
        _room.Map.AddItem(item);

        return item;
    }
}
