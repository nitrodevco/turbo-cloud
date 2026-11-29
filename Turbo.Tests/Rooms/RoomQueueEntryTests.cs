using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Room.Session;
using Turbo.Primitives.Messages.Outgoing.Nft;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Rooms;
using Turbo.Rooms.Configuration;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The way into a full room's line and out of it (docs/room-queue.md), as <c>RoomService</c>
/// drives it: the connection opens, the pending entry names the room, then the room takes the
/// player into its line, or answers the line's own <c>queue_full</c>. Quitting and entering
/// another room take them out; the queue window's spectator button starts their watch only when
/// the room gives them a place to watch from. And the wire: <c>ChangeQueue</c> carries its target,
/// <c>RoomQueueStatus</c> its sets as <c>RoomQueueStatusMessageParser</c> reads them.
/// </summary>
public sealed class RoomQueueEntryTests
{
    private const int PLAYER = 42;
    private static readonly RoomId FULL_ROOM = 5;
    private static readonly RoomId OTHER_ROOM = 6;

    private static readonly RoomEntrySnapshot TELEPORTED = new()
    {
        Method = RoomEntryMethodType.Teleport,
        TeleportId = 77,
        SourceRoomId = 9,
    };

    private readonly Fakes _fakes = new();
    private readonly IRoomService _rooms;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RoomQueueEntryTests()
    {
        _fakes.Handlers["GetPendingRoomAsync"] = _ =>
            Task.FromResult(new RoomPendingSnapshot { RoomId = -1, State = RoomEntryState.None });
        _fakes.Handlers["GetOwnedNftChatStyleIdsAsync"] = _ => Task.FromResult(new List<int>());
        _fakes.Handlers["JoinQueueAsync"] = _ => Task.FromResult(true);

        _rooms = new RoomService(
            NullLogger<IRoomService>.Instance,
            Options.Create(new RoomConfig()),
            _fakes.Create<Orleans.IGrainFactory>(),
            TimeProvider.System
        );
    }

    [Fact]
    public async Task A_full_room_opens_the_connection_and_puts_the_player_in_its_line()
    {
        // They came through a teleporter, whose entry the presence holds for this room.
        _fakes.Handlers["GetPendingRoomEntryAsync"] = _ => Task.FromResult(TELEPORTED);

        await OpenAsync(FULL_ROOM, RoomEntryAccessType.Queue, password: "secret");

        _fakes
            .Sent()
            .Select(x => x.GetType())
            .Should()
            .Equal(typeof(OpenConnectionMessageComposer));

        var pending = _fakes.Log.Of(nameof(IPlayerPresenceGrain.SetPendingRoomAsync)).Single();
        var join = _fakes.Log.Of(nameof(IRoomGrain.JoinQueueAsync)).Single();

        pending.Args[0].Should().Be(FULL_ROOM);
        pending.Args[1].Should().Be(RoomEntryState.Queued);
        Convert.ToInt64(join.Key).Should().Be(FULL_ROOM.Value);
        join.Args.Take(3)
            .Should()
            .Equal((Turbo.Primitives.Players.PlayerId)PLAYER, "secret", TELEPORTED);
        _fakes
            .Log.Calls.ToList()
            .IndexOf(pending)
            .Should()
            .BeLessThan(
                _fakes.Log.Calls.ToList().IndexOf(join),
                "whatever the room tells the presence of its line finds the room named"
            );
        _fakes.Log.Of("GetEntryViewAsync").Should().BeEmpty("the room is not streamed");
    }

    [Fact]
    public async Task A_full_line_is_answered_with_the_lines_own_error_which_the_client_quits_on()
    {
        _fakes.Handlers["JoinQueueAsync"] = _ => Task.FromResult(false);

        await OpenAsync(FULL_ROOM, RoomEntryAccessType.Queue);

        _fakes
            .Sent()
            .Select(x => x.GetType())
            .Should()
            .Equal(typeof(OpenConnectionMessageComposer), typeof(CantConnectMessageComposer));

        var refusal = _fakes.Sent<CantConnectMessageComposer>().Single();

        refusal.ErrorType.Should().Be(RoomConnectionErrorType.EnterQueue);
        refusal.AdditionalInfo.Should().Be(RoomQueueCodes.QUEUE_FULL);
        _fakes.Log.Of(nameof(IPlayerPresenceGrain.ClearPendingRoomAsync)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Quitting_takes_the_player_out_of_the_line_they_wait_in()
    {
        WaitsIn(FULL_ROOM);

        await _rooms.CloseRoomForPlayerAsync(PLAYER, Ct);

        LeftLineOf().Should().Equal(FULL_ROOM.Value);
        _fakes.Sent<CloseConnectionMessageComposer>().Should().ContainSingle();
    }

    [Fact]
    public async Task Entering_another_room_leaves_the_line_and_asking_for_the_same_keeps_the_place()
    {
        WaitsIn(FULL_ROOM);

        await OpenAsync(FULL_ROOM, RoomEntryAccessType.Queue);
        LeftLineOf().Should().BeEmpty("they ask for the room they wait for");

        // Turned away from it, too: leaving the line comes first, whatever the other room says.
        await OpenAsync(OTHER_ROOM, RoomEntryAccessType.Banned);
        LeftLineOf().Should().Equal(FULL_ROOM.Value);
    }

    [Theory]
    [InlineData(RoomEntryAccessType.Full)]
    [InlineData(RoomEntryAccessType.Banned)]
    [InlineData(RoomEntryAccessType.HiddenByBuildersClub)]
    public async Task Turned_away_from_the_room_they_wait_for_they_leave_its_line(
        RoomEntryAccessType access
    )
    {
        // Through a teleporter they could wait; from the navigator its door now shuts them out.
        WaitsIn(FULL_ROOM);

        await OpenAsync(FULL_ROOM, access);

        LeftLineOf()
            .Should()
            .Equal(
                [FULL_ROOM.Value],
                "a wait their client no longer knows of would send them in later"
            );
    }

    [Fact]
    public async Task A_player_reloading_their_room_has_their_place_held_before_their_avatar_leaves()
    {
        var view = await new WiredRoom(8, 8).Harness.Room.GetEntryViewAsync(PLAYER, Ct);

        _fakes.Handlers["GetEntryViewAsync"] = _ => Task.FromResult(view);

        await OpenAsync(FULL_ROOM, RoomEntryAccessType.Allowed);

        var calls = _fakes.Log.Calls.ToList();
        var hold = calls.Single(x => x.Method == nameof(IRoomGrain.HoldPlaceForReentryAsync));
        var leave = calls.First(x => x.Method == nameof(IPlayerPresenceGrain.ClearActiveRoomAsync));

        Convert.ToInt64(hold.Key).Should().Be(FULL_ROOM.Value);
        calls.IndexOf(hold).Should().BeLessThan(calls.IndexOf(leave));

        await OpenAsync(OTHER_ROOM, RoomEntryAccessType.Queue);
        _fakes
            .Log.Of(nameof(IRoomGrain.HoldPlaceForReentryAsync))
            .Should()
            .ContainSingle("only a player let in walks in again");
    }

    [Fact]
    public async Task A_doorbell_answered_late_leaves_the_ringers_wait_for_another_room_alone()
    {
        // The ringer went to wait in another room's line while the doorbell rang.
        _fakes.Handlers["AnswerDoorbellAsync"] = _ =>
            Task.FromResult<Turbo.Primitives.Players.PlayerId?>(PLAYER);
        WaitsIn(OTHER_ROOM);

        await _rooms.AnswerDoorbellAsync(
            ActionContext.CreateForPlayer(1, FULL_ROOM),
            "ringer",
            accepted: true,
            Ct
        );

        _fakes.Log.Of(nameof(IPlayerPresenceGrain.ClearPendingRoomAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_spectator_button_starts_a_watch_only_when_the_room_gives_a_place_to_watch_from()
    {
        await _rooms.ChangeQueueAsync(PLAYER, RoomQueueTargetType.Spectator, Ct);
        _fakes.Log.Of(nameof(IRoomGrain.ChangeQueueAsync)).Should().BeEmpty("they wait in no line");

        WaitsIn(FULL_ROOM);
        _fakes.Handlers["ChangeQueueAsync"] = _ => Task.FromResult(false);
        await _rooms.ChangeQueueAsync(PLAYER, RoomQueueTargetType.Spectator, Ct);
        _fakes.Log.Of(nameof(IPlayerPresenceGrain.SpectateRoomAsync)).Should().BeEmpty();

        _fakes.Handlers["ChangeQueueAsync"] = _ => Task.FromResult(true);
        await _rooms.ChangeQueueAsync(PLAYER, RoomQueueTargetType.Spectator, Ct);

        var change = _fakes.Log.Of(nameof(IRoomGrain.ChangeQueueAsync)).Last();

        Convert.ToInt64(change.Key).Should().Be(FULL_ROOM.Value);
        change.Args[1].Should().Be(RoomQueueTargetType.Spectator);
        _fakes
            .Log.Of(nameof(IPlayerPresenceGrain.SpectateRoomAsync))
            .Should()
            .ContainSingle()
            .Which.Args[0]
            .Should()
            .Be(FULL_ROOM);
        _fakes
            .Sent<UserNftChatStylesMessageComposer>()
            .Should()
            .ContainSingle("a spectator's view opens as every entry does");
    }

    [Fact]
    public void ChangeQueue_carries_the_target_the_window_asks_for()
    {
        var message = PacketHarness.Parse(
            PacketHarness.Incoming("ChangeQueueMessageEvent"),
            PacketHarness.Payload(w => w.Int(1))
        );

        message
            .Should()
            .BeOfType<ChangeQueueMessage>()
            .Which.Target.Should()
            .Be(RoomQueueTargetType.Spectator);
    }

    [Fact]
    public void RoomQueueStatus_is_written_as_the_client_reads_it()
    {
        var packet = PacketHarness.Encode(
            new RoomQueueStatusMessageComposer
            {
                RoomId = FULL_ROOM,
                Sets =
                [
                    new RoomQueueSetSnapshot
                    {
                        Name = RoomQueueCodes.VISITOR_SET,
                        Target = RoomQueueTargetType.Visitor,
                        Lanes = [new RoomQueueLaneSnapshot { Type = "d", Ahead = 3 }],
                    },
                    new RoomQueueSetSnapshot
                    {
                        Name = RoomQueueCodes.SPECTATOR_SET,
                        Target = RoomQueueTargetType.Spectator,
                        Lanes = [new RoomQueueLaneSnapshot { Type = "d", Ahead = 3 }],
                    },
                ],
            }
        );

        packet.PopInt().Should().Be(5, "flatId");
        packet.PopInt().Should().Be(2, "two sets");
        packet.PopString().Should().Be(RoomQueueCodes.VISITOR_SET);
        packet.PopInt().Should().Be(2, "the first set's target is the one waited in");
        packet.PopInt().Should().Be(1, "one lane");
        packet.PopString().Should().Be("d");
        packet.PopInt().Should().Be(3);
        packet.PopString().Should().Be(RoomQueueCodes.SPECTATOR_SET);
        packet.PopInt().Should().Be(1);
        packet.PopInt().Should().Be(1);
        packet.PopString().Should().Be("d");
        packet.PopInt().Should().Be(3);
        packet.Remaining.Should().Be(0);
    }

    private void WaitsIn(RoomId roomId) =>
        _fakes.Handlers["GetPendingRoomAsync"] = _ =>
            Task.FromResult(
                new RoomPendingSnapshot { RoomId = roomId, State = RoomEntryState.Queued }
            );

    private Task OpenAsync(RoomId roomId, RoomEntryAccessType access, string? password = null) =>
        _rooms.OpenRoomForPlayerIdAsync(
            ActionContext.CreateForPlayer(PLAYER, -1),
            PLAYER,
            roomId,
            access,
            password,
            Ct
        );

    private IEnumerable<long> LeftLineOf() =>
        _fakes.Log.Of(nameof(IRoomGrain.LeaveQueueAsync)).Select(x => Convert.ToInt64(x.Key));
}
