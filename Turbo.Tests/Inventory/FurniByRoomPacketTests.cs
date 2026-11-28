using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Incoming.Inventory.Furni;
using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Inventory;

/// <summary>
/// Client build 116's By Room tab of the inventory: it asks for the rooms where the player's own
/// furni stand (7720) and has all of them in one room sent home (7721), in packets of the port's
/// own block. The pick-up is answered either way, because the client waits for the answer.
/// </summary>
public sealed class FurniByRoomPacketTests
{
    private const int PLAYER = 1;
    private const int ROOM = 77;

    [Fact]
    public void The_packets_have_the_headers_and_layouts_the_client_writes_and_reads()
    {
        PacketHarness.Incoming("RequestFurniByRoomMessageEvent").Should().Be(7720);
        PacketHarness.Incoming("PickUpAllItemsFromRoomMessageEvent").Should().Be(7721);

        PacketHarness.Parse(7720, []).Should().BeOfType<RequestFurniByRoomMessage>();
        PacketHarness
            .Parse(7721, PacketHarness.Payload(w => w.Int(ROOM)))
            .Should()
            .Be(new PickUpAllItemsFromRoomMessage { RoomId = new RoomId(ROOM) });

        var list = PacketHarness.Encode(
            new FurniByRoomInventoryEventMessageComposer
            {
                Rooms =
                [
                    Room(ROOM, "Garden", "owner", RoomDoorModeType.Open, 3),
                    Room(78, "Shop", "", RoomDoorModeType.FriendsOnly, 1),
                ],
            }
        );

        list.Header.Should().Be(7720);
        list.PopInt().Should().Be(2);
        list.PopInt().Should().Be(ROOM);
        list.PopString().Should().Be("Garden");
        list.PopString().Should().Be("owner");
        list.PopInt().Should().Be(0);
        list.PopInt().Should().Be(3);
        list.PopInt().Should().Be(78);
        list.PopString().Should().Be("Shop");
        list.PopString().Should().BeEmpty();
        list.PopInt().Should().Be(7);
        list.PopInt().Should().Be(1);
        list.End.Should().BeTrue();

        var result = PacketHarness.Encode(
            new PickUpAllItemsFromRoomResultEventMessageComposer
            {
                RoomId = new RoomId(ROOM),
                Success = true,
            }
        );

        result.Header.Should().Be(7721);
        result.PopInt().Should().Be(ROOM);
        result.PopBoolean().Should().BeTrue();
        result.End.Should().BeTrue();
    }

    [Fact]
    public async Task The_tab_is_answered_with_the_players_rooms_to_the_session_that_asked()
    {
        var harness = new PacketHarness();

        harness.Fakes.Handlers[nameof(IInventoryGrain.GetFurnitureRoomsAsync)] = _ =>
            Task.FromResult<ImmutableArray<FurnitureRoomSnapshot>>([
                Room(ROOM, "Garden", "owner", RoomDoorModeType.Open, 3),
            ]);

        var reply = (await harness.SendAsync(7720, [])).Should().ContainSingle().Subject;

        harness
            .Fakes.Log.Of(nameof(IInventoryGrain.GetFurnitureRoomsAsync))
            .Should()
            .ContainSingle()
            .Which.Key.Should()
            .Be((long)PLAYER);
        reply.Header.Should().Be(7720);
        reply.PopInt().Should().Be(1);
        reply.PopInt().Should().Be(ROOM);
    }

    /// <summary>
    /// The rows say whether anything of the player's stands in the room before the room is asked:
    /// a room id the client makes up loads no room. Nothing of theirs left there is a success,
    /// after which the client asks for its list again.
    /// </summary>
    [Theory]
    [InlineData(ROOM, 3, true, true, true)]
    [InlineData(ROOM, 3, false, true, false)]
    [InlineData(ROOM, 0, true, false, true)]
    [InlineData(0, 3, true, false, true)]
    public async Task A_pick_up_asks_the_room_only_for_furni_standing_there_and_is_always_answered(
        int roomId,
        int standing,
        bool roomSucceeds,
        bool roomAsked,
        bool success
    )
    {
        var harness = new PacketHarness();

        harness.Fakes.Handlers[nameof(IInventoryGrain.GetFurnitureCountInRoomAsync)] = _ =>
            Task.FromResult(standing);
        harness.Fakes.Handlers[nameof(IRoomGrain.PickUpAllOwnedFromAfarAsync)] = _ =>
            Task.FromResult(roomSucceeds);

        var replies = await harness.SendAsync(
            7721,
            PacketHarness.Payload(w => w.Int(roomId)),
            PLAYER,
            roomId: -1
        );

        var asked = harness.Fakes.Log.Of(nameof(IRoomGrain.PickUpAllOwnedFromAfarAsync));

        if (roomAsked)
        {
            var call = asked.Should().ContainSingle().Subject;

            call.Key.Should().Be((long)roomId, "the room named, not the one the player is in");
            call.Args[0].Should().Be(new PlayerId(PLAYER));
        }
        else
            asked.Should().BeEmpty();

        var reply = replies.Should().ContainSingle().Subject;

        reply.Header.Should().Be(7721);
        reply.PopInt().Should().Be(roomId);
        reply.PopBoolean().Should().Be(success);
    }

    private static FurnitureRoomSnapshot Room(
        int roomId,
        string name,
        string ownerName,
        RoomDoorModeType doorMode,
        int count
    ) =>
        new()
        {
            RoomId = new RoomId(roomId),
            RoomName = name,
            OwnerName = ownerName,
            DoorMode = doorMode,
            FurnitureCount = count,
        };
}
