using FluentAssertions;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Pick up furni from here" on the inventory's By Room tab (client build 116): a room sends
/// everything a player owns standing in it back to their inventory, as <c>:pickall</c> does,
/// while the player is somewhere else and nobody may be in the room at all.
/// </summary>
public sealed class PickUpAllFromAfarTests : IDisposable
{
    private const string PERSISTENCE = "Turbo.Rooms.Grains.RoomPersistenceGrain";

    // The room harness is room 1, and its furni belong to player 1.
    private const int OWNER = 1;
    private const int OTHER = 9;
    private const int ROOM = 1;
    private const int CHAIR = 2;

    private readonly FurnitureWorld _world = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PickUpAllFromAfarTests()
    {
        _world.AddPlayer(OWNER, "owner");
        _world.AddPlayer(OTHER, "other");
        _world.AddDefinition(CHAIR, "chair", "default_floor");
        _world.AddRoom(ROOM, OTHER);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_players_own_furni_go_home_and_everyone_elses_stay()
    {
        var room = new WiredRoom(10, 10);
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);

        Stand(room, 500, OWNER, x: 1);
        Stand(room, 501, OWNER, x: 2);
        Stand(room, 502, OTHER, x: 3);
        room.Harness.Fakes.Instances[(typeof(IInventoryGrain), (long)OWNER)] = inventory;
        room.Harness.Fakes.Instances[(typeof(IRoomPersistenceGrain), (long)ROOM)] =
            NewPersistence();

        (await room.Harness.Room.PickUpAllOwnedFromAfarAsync(OWNER, Ct)).Should().BeTrue();

        room.Harness.State.ItemsById.Keys.Select(x => x.Value).Should().Equal(502);
        _world.Row(500).RoomEntityId.Should().BeNull();
        _world.Row(501).RoomEntityId.Should().BeNull();
        _world.Row(502).RoomEntityId.Should().Be(ROOM, "it is someone else's");
        (await inventory.GetItemSnapshotsAsync([500, 501], Ct)).Should().HaveCount(2);

        var moved = _world.Movements();

        moved.Should().HaveCount(2);
        moved
            .Should()
            .OnlyContain(x =>
                x.Cause == MovementCauses.ROOM_PICKALL_BY_ROOM
                && x.Actor == OWNER
                && x.CauseRef == ROOM.ToString()
                && x.FromKind == PlaceKind.Room
                && x.ToKind == PlaceKind.Inventory
            );
        moved.Select(x => x.OperationId).Distinct().Should().ContainSingle("one pick-up");
    }

    [Fact]
    public async Task A_room_whose_furni_are_not_loaded_loads_them_first()
    {
        var loads = new RoomLoads(10, 10);

        loads.AddFloorItem(600, 1, 1, "default_floor");
        loads.AddFloorItem(601, 2, 2, "default_floor");

        var room = loads.Activate();

        (await room.Harness.Room.PickUpAllOwnedFromAfarAsync(OWNER, Ct)).Should().BeTrue();

        room.Harness.State.ItemsById.Should().BeEmpty();
        var handedOver = room
            .Harness.Fakes.Log.Of(nameof(IInventoryGrain.AddFurnitureFromRoomItemSnapshotsAsync))
            .Should()
            .ContainSingle()
            .Subject;

        handedOver.Key.Should().Be((long)OWNER);
        ((IEnumerable<RoomItemSnapshot>)handedOver.Args[0]!)
            .Select(x => x.ObjectId.Value)
            .Should()
            .BeEquivalentTo([600, 601]);
    }

    [Fact]
    public async Task A_pick_up_that_fails_is_answered_false()
    {
        var room = new WiredRoom(10, 10);

        Stand(room, 500, OWNER, x: 1);
        room.Harness.Fakes.Handlers[nameof(IRoomPersistenceGrain.WritePickupAsync)] = _ =>
            Task.FromException(new InvalidOperationException("the database is down"));

        (await room.Harness.Room.PickUpAllOwnedFromAfarAsync(OWNER, Ct)).Should().BeFalse();
    }

    private void Stand(WiredRoom room, int id, int ownerId, int x)
    {
        _world.AddFurni(id, ownerId, CHAIR, ROOM, x, 1);

        var item = (RoomFloorItem)room.AddFloorItem(id, x, 1, definitionId: CHAIR);

        item.OwnerId = ownerId;
    }

    private object NewPersistence()
    {
        var grain = GrainHarness.Create(
            typeof(RoomGrain).Assembly,
            PERSISTENCE,
            _world.Fakes,
            _world.Db
        );

        GrainHarness.Replace(grain, new RoomPersistenceLiveState { RoomId = ROOM });
        GrainHarness.Replace<IFurnitureCustody>(
            grain,
            TestCustody.Over(_world.Db, _world.NewRecorderAsync(Ct).GetAwaiter().GetResult())
        );

        return grain;
    }
}
