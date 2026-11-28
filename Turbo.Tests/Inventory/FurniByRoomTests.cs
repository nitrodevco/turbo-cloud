using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Turbo.Inventory.Configuration;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Inventory;

/// <summary>
/// The inventory's By Room tab (client build 116) lists the rooms where the player's own furni
/// stand, counted from the rows, most first, each with its name, owner and door as the navigator
/// knows the room.
/// </summary>
public sealed class FurniByRoomTests : IDisposable
{
    private const int OWNER = 8;
    private const int OTHER = 9;
    private const int HOME = 5;
    private const int SHOP = 6;
    private const int GONE = 7;
    private const int CHAIR = 2;

    private readonly FurnitureWorld _world = new();
    private readonly HashSet<int> _hiddenOwners = [];
    private readonly HashSet<int> _unknownRooms = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FurniByRoomTests()
    {
        _world.AddPlayer(OWNER, "owner");
        _world.AddPlayer(OTHER, "other");
        _world.AddDefinition(CHAIR, "chair", "default_floor");
        _world.AddRoom(HOME, OWNER);
        _world.AddRoom(SHOP, OTHER);
        _world.AddRoom(GONE, OTHER);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_rooms_holding_the_players_furni_are_listed_most_first_with_their_counts()
    {
        Furni(100, OWNER, SHOP, count: 3);
        Furni(200, OWNER, HOME, count: 1);
        Furni(300, OWNER, roomId: null, count: 2);
        Furni(400, OTHER, HOME, count: 5);

        var rooms = await (await InventoryAsync()).GetFurnitureRoomsAsync(Ct);

        rooms
            .Select(x => (x.RoomId.Value, x.FurnitureCount))
            .Should()
            .Equal(
                [(SHOP, 3), (HOME, 1)],
                "only the player's own furni count, and those in the inventory are in no room"
            );
        rooms[0].RoomName.Should().Be($"room-{SHOP}");
        rooms[0].OwnerName.Should().Be("other");
        rooms[1].OwnerName.Should().Be("owner");
        rooms[1].DoorMode.Should().Be(RoomDoorModeType.Locked);
    }

    [Fact]
    public async Task A_player_with_nothing_in_any_room_gets_an_empty_list_without_asking_the_navigator()
    {
        Furni(300, OWNER, roomId: null, count: 2);

        (await (await InventoryAsync()).GetFurnitureRoomsAsync(Ct)).Should().BeEmpty();

        _world.Fakes.Log.Of(nameof(INavigatorService.GetRoomsByIdsAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_list_holds_the_hotels_number_of_rooms_those_with_the_most_furni()
    {
        Furni(100, OWNER, SHOP, count: 1);
        Furni(200, OWNER, HOME, count: 2);

        var rooms = await (await InventoryAsync(maxRooms: 1)).GetFurnitureRoomsAsync(Ct);

        rooms.Select(x => x.RoomId.Value).Should().Equal(HOME);
        (
            (IReadOnlyCollection<RoomId>)
                _world.Fakes.Log.Of(nameof(INavigatorService.GetRoomsByIdsAsync)).Single().Args[0]!
        )
            .Should()
            .Equal(new RoomId(HOME));
    }

    [Fact]
    public async Task A_room_that_hides_its_owner_names_none_unless_it_is_the_players()
    {
        _hiddenOwners.UnionWith([HOME, SHOP]);
        Furni(100, OWNER, SHOP, count: 1);
        Furni(200, OWNER, HOME, count: 2);

        var rooms = await (await InventoryAsync()).GetFurnitureRoomsAsync(Ct);

        rooms.Single(x => x.RoomId.Value == SHOP).OwnerName.Should().BeEmpty();
        rooms
            .Single(x => x.RoomId.Value == HOME)
            .OwnerName.Should()
            .Be("owner", "the client tells the player's own rooms apart by the name");
    }

    [Fact]
    public async Task A_room_the_navigator_does_not_know_is_left_out()
    {
        _unknownRooms.Add(GONE);
        Furni(100, OWNER, GONE, count: 4);
        Furni(200, OWNER, HOME, count: 1);

        var rooms = await (await InventoryAsync()).GetFurnitureRoomsAsync(Ct);

        rooms.Select(x => x.RoomId.Value).Should().Equal(HOME);
    }

    [Fact]
    public async Task The_count_in_one_room_is_the_players_own_furni_standing_there()
    {
        Furni(100, OWNER, SHOP, count: 3);
        Furni(200, OWNER, roomId: null, count: 1);
        Furni(400, OTHER, SHOP, count: 5);

        var inventory = await InventoryAsync();

        (await inventory.GetFurnitureCountInRoomAsync(new RoomId(SHOP), Ct)).Should().Be(3);
        (await inventory.GetFurnitureCountInRoomAsync(new RoomId(HOME), Ct)).Should().Be(0);
    }

    private void Furni(int firstId, int ownerId, int? roomId, int count)
    {
        for (var i = 0; i < count; i++)
            _world.AddFurni(firstId + i, ownerId, CHAIR, roomId, x: i);
    }

    /// <summary>
    /// The owner's inventory, its navigator answering for every room asked but
    /// <see cref="_unknownRooms"/>: room n is "room-n", owned by its row's owner, with a locked door.
    /// </summary>
    private async Task<IInventoryGrain> InventoryAsync(int maxRooms = 500)
    {
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);

        _world.Fakes.Handlers[nameof(INavigatorService.GetRoomsByIdsAsync)] = call =>
            Task.FromResult(
                ((IReadOnlyCollection<RoomId>)call.Args[0]!)
                    .Where(x => !_unknownRooms.Contains(x.Value))
                    .ToImmutableDictionary(x => x, RoomInfo)
            );

        GrainHarness.Replace(inventory, new InventoryConfig { FurniByRoomMaxRooms = maxRooms });
        GrainHarness.Replace(inventory, _world.Fakes.Create<INavigatorService>());

        return inventory;
    }

    private RoomInfoSnapshot RoomInfo(RoomId roomId) =>
        ((RoomInfoSnapshot)RuntimeHelpers.GetUninitializedObject(typeof(RoomInfoSnapshot))) with
        {
            RoomId = roomId,
            Name = $"room-{roomId.Value}",
            OwnerId = roomId.Value == HOME ? OWNER : OTHER,
            OwnerName = roomId.Value == HOME ? "owner" : "other",
            DoorMode = RoomDoorModeType.Locked,
            HideOwner = _hiddenOwners.Contains(roomId.Value),
        };
}
