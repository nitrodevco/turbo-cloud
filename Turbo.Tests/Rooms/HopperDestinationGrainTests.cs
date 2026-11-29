using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Database.Entities.Furniture;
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
/// Where a hopper sends a player: another room where a hopper of its kind stands, its own or
/// lent by the Builders Club, and whose door would let them in (open to everyone, not hidden by
/// the Builders Club, not full, the player not banned), told back to the hopper they stepped
/// into, never returned to the room. The rooms are read a few at a time from a random one,
/// round past the last to the first, and reading goes on while every room read was full.
/// </summary>
public sealed class HopperDestinationGrainTests : IDisposable
{
    private const int OWNER = 1;
    private const int TRAVELLER = 2;
    private const int VIP_HOPPER = 4716;
    private const int COSTUME_HOPPER = 4735;
    private const int FROM_ROOM = 1;
    private const int FROM_HOPPER = 100;
    private const int SEARCH = 7;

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
    public async Task Rooms_that_would_turn_them_away_are_never_picked()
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

    // Read from a random room, round past the last to the first: every room is among the first
    // read from as many starting points as any other. Read from a random place without going
    // round, the first and last rooms were read first a fraction as often as the middle ones.
    [Fact]
    public async Task Every_room_is_as_likely_to_be_read_first_as_any_other()
    {
        foreach (var roomId in new[] { 2, 3, 4, 5, 6 })
            HopperIn(roomId * 100, roomId);

        var readFirst = new List<RoomId[]>();

        for (var start = 0; start < 5; start++)
        {
            _world.Fakes.Log.Calls.Clear();
            await FindAsync(Grain(candidates: 2, new ScriptedRandom(start)));
            readFirst.Add([
                .. (ImmutableArray<RoomId>)
                    _world
                        .Fakes.Log.Of(nameof(IRoomDirectoryGrain.GetRoomPopulationsAsync))
                        .First()
                        .Args[0]!,
            ]);
        }

        readFirst.Should().AllSatisfy(rooms => rooms.Should().HaveCount(2));
        readFirst
            .SelectMany(rooms => rooms)
            .GroupBy(roomId => roomId)
            .Select(group => group.Count())
            .Should()
            .Equal(2, 2, 2, 2, 2);
    }

    // The rooms read first were all full: it reads on, round to the first, rather than say
    // there is nowhere to go while a room would take them.
    [Fact]
    public async Task While_every_room_read_is_full_it_reads_on()
    {
        foreach (var roomId in new[] { 3, 4, 5, 6 })
        {
            HopperIn(roomId * 100, roomId, room => room.PlayersMax = 1);
            _populations[roomId] = 1;
        }

        HopperIn(200, 2);

        var answer = await FindAsync(Grain(candidates: 1, new ScriptedRandom(1)));

        Destination(answer).Should().Be(((RoomId?)2, (RoomObjectId)200));
    }

    [Fact]
    public async Task A_hopper_lent_by_the_builders_club_is_one_to_arrive_in()
    {
        _world.AddRoom(2, OWNER);
        _world.Db.Insert(
            new BuildersClubFurnitureEntity
            {
                RoomEntityId = 2,
                RoomObjectId = 2_000_000_001,
                FurnitureDefinitionEntityId = VIP_HOPPER,
                PlacedByPlayerEntityId = OWNER,
            }
        );

        Destination(await FindAsync()).Should().Be(((RoomId?)2, (RoomObjectId)2_000_000_001));
    }

    [Fact]
    public async Task With_none_the_hopper_is_told_there_is_nowhere_to_go()
    {
        HopperIn(300, 3, room => room.DoorMode = RoomDoorModeType.Locked);

        var answer = await FindAsync();

        answer
            .Should()
            .Be(new HopperDestinationInteraction { PlayerId = TRAVELLER, SearchId = SEARCH });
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
                    SearchId = SEARCH,
                }
            );
    }

    [Fact]
    public async Task A_failed_search_still_answers_so_the_hopper_lets_them_out_at_once()
    {
        HopperIn(200, 2);
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetRoomPopulationsAsync)] = _ =>
            throw new InvalidOperationException("the directory is down");

        var answer = await FindAsync();

        answer
            .Should()
            .Be(new HopperDestinationInteraction { PlayerId = TRAVELLER, SearchId = SEARCH });
    }

    private HopperDestinationGrain Grain(int? candidates = null, Random? random = null)
    {
        var grain = GrainHarness.Create<HopperDestinationGrain>(_world.Fakes, _world.Db);

        if (candidates is { } limit)
            GrainHarness.Replace(grain, new RoomConfig { HopperDestinationCandidates = limit });

        if (random is not null)
            GrainHarness.Replace(grain, random);

        return grain;
    }

    /// <summary>Asks where a VIP hopper in <see cref="FROM_ROOM"/> sends the traveller; what the hopper is told.</summary>
    private async Task<HopperDestinationInteraction> FindAsync(HopperDestinationGrain? grain = null)
    {
        await (grain ?? Grain()).FindDestinationAsync(
            VIP_HOPPER,
            FROM_ROOM,
            FROM_HOPPER,
            TRAVELLER,
            SEARCH,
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

    /// <summary>
    /// Answers each draw with the next of <paramref name="draws"/>, then 0: the first draw is the
    /// room reading starts from.
    /// </summary>
    private sealed class ScriptedRandom(params int[] draws) : Random
    {
        private int _next;

        public override int Next(int maxValue) =>
            Math.Min(_next < draws.Length ? draws[_next++] : 0, maxValue - 1);
    }
}
