using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Where a hopper sends a player: another room where a hopper of its kind stands and whose door
/// would let them in (open to everyone, not hidden by the Builders Club, not full, the player
/// not banned), told back to the hopper they stepped into, never returned to the room.
/// </summary>
public sealed class HopperDestinationGrainTests : IDisposable
{
    private const int OWNER = 1;
    private const int TRAVELLER = 2;
    private const int VIP_HOPPER = 4716;
    private const int COSTUME_HOPPER = 4735;
    private const int FROM_ROOM = 1;
    private const int FROM_HOPPER = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FurnitureWorld _world = new();
    private readonly Dictionary<RoomId, int> _populations = [];

    public HopperDestinationGrainTests()
    {
        _world.AddPlayer(OWNER, "owner");
        _world.AddPlayer(TRAVELLER, "traveller");
        _world.AddDefinition(VIP_HOPPER, "vip_hopper", "vip_hopper");
        _world.AddDefinition(COSTUME_HOPPER, "hween12_costume_hopper", "hween12_costume_hopper");
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetRoomPopulationsAsync)] = call =>
            Task.FromResult(
                ((ImmutableArray<RoomId>)call.Args[0]!).ToImmutableDictionary(
                    roomId => roomId,
                    roomId => _populations.GetValueOrDefault(roomId)
                )
            );

        HopperIn(FROM_HOPPER, FROM_ROOM);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Only_another_room_whose_door_would_let_them_in_is_picked()
    {
        HopperIn(200, 2);
        HopperIn(300, 3, room => room.DoorMode = RoomDoorModeType.Locked);
        HopperIn(400, 4, room => room.DoorMode = RoomDoorModeType.Password);
        HopperIn(500, 5, room => room.DoorMode = RoomDoorModeType.FriendsOnly);
        HopperIn(600, 6, room => room.HiddenByBc = true);
        HopperIn(700, 7, room => room.PlayersMax = 2);
        _populations[7] = 2;
        HopperIn(800, 8);
        Ban(8, DateTime.UtcNow.AddDays(1));
        HopperIn(900, 9, definitionId: COSTUME_HOPPER);
        // A ban that has run out is no ban.
        HopperIn(1000, 10);
        Ban(10, DateTime.UtcNow.AddDays(-1));
        // One in an inventory stands nowhere.
        _world.AddFurni(1100, OWNER, VIP_HOPPER, roomId: null);

        var picked = new HashSet<(RoomId?, RoomObjectId)>();

        for (var run = 0; run < 40; run++)
            picked.Add(Destination(await FindAsync()));

        picked.Should().BeEquivalentTo([((RoomId?)2, (RoomObjectId)200), (10, 1000)]);
    }

    [Fact]
    public async Task With_none_the_hopper_is_told_there_is_nowhere_to_go()
    {
        HopperIn(300, 3, room => room.DoorMode = RoomDoorModeType.Locked);

        var answer = await FindAsync();

        answer.Should().Be(new HopperDestinationInteraction { PlayerId = TRAVELLER });
    }

    [Fact]
    public async Task The_answer_goes_to_the_hopper_they_stepped_into()
    {
        HopperIn(200, 2);

        await FindAsync();

        var told = _world.Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemRemotelyAsync)).Single();

        Convert.ToInt32(told.Key).Should().Be(FROM_ROOM);
        told.Args[0].Should().Be((RoomObjectId)FROM_HOPPER);
        told.Args[1]
            .Should()
            .Be(
                new HopperDestinationInteraction
                {
                    PlayerId = TRAVELLER,
                    RoomId = 2,
                    ItemId = 200,
                }
            );
    }

    // HopperDestinationCandidates bounds how many it reads at once, from a random place in the
    // list: every room stays in reach.
    [Fact]
    public async Task Reading_only_a_few_at_a_time_still_reaches_every_room()
    {
        HopperIn(200, 2);
        HopperIn(300, 3);
        HopperIn(400, 4);

        var grain = NewGrain();
        GrainHarness.Replace(grain, new RoomConfig { HopperDestinationCandidates = 1 });

        var picked = new HashSet<RoomId?>();

        for (var run = 0; run < 60; run++)
            picked.Add((await FindAsync(grain)).RoomId);

        picked.Should().BeEquivalentTo(new RoomId?[] { 2, 3, 4 });
    }

    [Fact]
    public async Task A_failed_search_still_answers_so_the_hopper_lets_them_out_at_once()
    {
        HopperIn(200, 2);
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetRoomPopulationsAsync)] = _ =>
            throw new InvalidOperationException("the directory is down");

        var answer = await FindAsync();

        answer.Should().Be(new HopperDestinationInteraction { PlayerId = TRAVELLER });
    }

    private HopperDestinationGrain NewGrain() =>
        GrainHarness.Create<HopperDestinationGrain>(_world.Fakes, _world.Db);

    /// <summary>Asks where a VIP hopper in <see cref="FROM_ROOM"/> sends the traveller; what the hopper is told.</summary>
    private async Task<HopperDestinationInteraction> FindAsync(HopperDestinationGrain? grain = null)
    {
        await (grain ?? NewGrain()).FindDestinationAsync(
            VIP_HOPPER,
            FROM_ROOM,
            FROM_HOPPER,
            TRAVELLER,
            Ct
        );

        return (HopperDestinationInteraction)
            _world.Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemRemotelyAsync)).Last().Args[1]!;
    }

    private static (RoomId?, RoomObjectId) Destination(HopperDestinationInteraction answer) =>
        (answer.RoomId, answer.ItemId);

    /// <summary>A room of the owner's, changed as given, with a hopper standing in it.</summary>
    private void HopperIn(
        int itemId,
        int roomId,
        Action<RoomEntity>? change = null,
        int definitionId = VIP_HOPPER
    )
    {
        _world.AddRoom(roomId, OWNER);

        if (change is not null)
        {
            using var db = _world.Db.CreateDbContext();
            var room = db.Rooms.Single(x => x.Id == roomId);

            change(room);
            db.SaveChanges();
        }

        _world.AddFurni(itemId, OWNER, definitionId, roomId);
    }

    private void Ban(int roomId, DateTime until) =>
        _world.Db.Insert(
            new RoomBanEntity
            {
                Id = roomId,
                RoomEntityId = roomId,
                PlayerEntityId = TRAVELLER,
                DateExpires = until,
                RoomEntity = null!,
                PlayerEntity = null!,
            }
        );
}
