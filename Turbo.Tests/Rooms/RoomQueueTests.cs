using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Permissions;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A full room's line (docs/room-queue.md), as the Flash client reads it: whoever the room would
/// let in but for its being full waits in one line in arrival order, blind or watching the room
/// as a spectator, and is told where they stand (<c>RoomQueueStatus</c>: their set first, each
/// with one lane "d" counting who waits ahead). A freed place goes to the head of the line and is
/// held for them: a blind waiter is forwarded into the room, a spectator walks in where they stand
/// (YouAreNotSpectator ahead of their own avatar). A full room used to turn every visitor away.
/// </summary>
public sealed class RoomQueueTests
{
    private const int OWNER = 1;
    private const int INSIDE = 150;
    private const int FIRST = 201;
    private const int SECOND = 202;
    private const int THIRD = 203;

    private static readonly RoomId ROOM = 1;

    private readonly Line _line = new(new RoomConfig());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_full_room_lets_whoever_its_door_would_let_in_wait_and_turns_the_rest_away()
    {
        (await _line.Entry.CheckAccessAsync(FIRST, null, false))
            .Should()
            .Be(RoomEntryAccessType.Queue, "an open door would let them in");

        _line.Lock(RoomDoorModeType.Password, "secret");
        (await _line.Entry.CheckAccessAsync(FIRST, "secret", false))
            .Should()
            .Be(RoomEntryAccessType.Queue);
        (await _line.Entry.CheckAccessAsync(FIRST, "wrong", false))
            .Should()
            .Be(RoomEntryAccessType.Full, "the door would not let them in either");

        _line.Lock(RoomDoorModeType.Locked);
        (await _line.Entry.CheckAccessAsync(FIRST, null, false))
            .Should()
            .Be(RoomEntryAccessType.Full, "a full room's doorbell is not rung");
        (await _line.Entry.CheckAccessAsync(FIRST, null, bypassDoor: true))
            .Should()
            .Be(RoomEntryAccessType.Queue, "a teleporter's arrival passes the door");

        var off = new Line(new RoomConfig { QueueEnabled = false });

        (await off.Entry.CheckAccessAsync(FIRST, null, false))
            .Should()
            .Be(RoomEntryAccessType.Full);
    }

    [Fact]
    public async Task Joining_tells_the_player_where_they_stand_and_a_full_line_takes_nobody()
    {
        var line = new Line(new RoomConfig { QueueMaxLength = 2 });

        (await line.Queue.JoinAsync(FIRST, null, false, Ct)).Should().BeTrue();
        (await line.Queue.JoinAsync(SECOND, null, false, Ct)).Should().BeTrue();
        (await line.Queue.JoinAsync(THIRD, null, false, Ct)).Should().BeFalse();

        var status = line
            .Fakes.SentToPlayer<RoomQueueStatusMessageComposer>(SECOND)
            .Should()
            .ContainSingle()
            .Subject;

        status.RoomId.Should().Be(ROOM);
        Line.Shape(status)
            .Should()
            .Equal(
                (RoomQueueTargetType.Visitor, RoomQueueCodes.NORMAL_LANE, 1),
                (RoomQueueTargetType.Spectator, RoomQueueCodes.NORMAL_LANE, 1)
            );
        line.Fakes.SentToPlayer<RoomQueueStatusMessageComposer>(THIRD).Should().BeEmpty();
    }

    [Fact]
    public async Task A_freed_place_forwards_the_blind_head_of_the_line_and_is_held_for_them()
    {
        await _line.JoinAsync(FIRST, SECOND);

        await _line.LeaveRoomAsync(INSIDE);

        _line.Forwarded().Should().Equal(FIRST);
        _line.Queue.HasHeldPlace(FIRST).Should().BeTrue();
        _line.LastStatus(SECOND).Sets[0].Lanes[0].Ahead.Should().Be(0, "they lead the line now");

        // Theirs alone: the room is full for anyone else, the line's next included.
        (await _line.Entry.CheckAccessAsync(FIRST, null, false))
            .Should()
            .Be(RoomEntryAccessType.Allowed);
        (await _line.Entry.CheckAccessAsync(SECOND, null, false))
            .Should()
            .Be(RoomEntryAccessType.Queue);

        // It lets them past a door that would ring: the door was asked when their turn came.
        _line.Lock(RoomDoorModeType.Locked);
        (await _line.Entry.CheckAccessAsync(FIRST, null, false))
            .Should()
            .Be(RoomEntryAccessType.Allowed);
    }

    [Fact]
    public async Task An_unused_held_place_runs_out_and_passes_to_the_next()
    {
        await _line.JoinAsync(FIRST, SECOND);
        await _line.LeaveRoomAsync(INSIDE);

        _line.Room.Clock.AdvanceMs(new RoomConfig().QueueHeldPlaceMs - 1);
        await _line.Queue.ExpireHeldPlacesAsync(_line.Room.Harness.NowMs(), Ct);
        _line.Forwarded().Should().Equal(FIRST);

        _line.Room.Clock.AdvanceMs(1);
        await _line.Queue.ExpireHeldPlacesAsync(_line.Room.Harness.NowMs(), Ct);

        _line.Forwarded().Should().Equal(FIRST, SECOND);
        _line.LeftLine().Should().Equal((FIRST, false));
        _line.Queue.HasHeldPlace(FIRST).Should().BeFalse();
    }

    [Fact]
    public async Task A_waiter_banned_while_waiting_is_refused_at_their_turn_and_the_place_goes_on()
    {
        await _line.JoinAsync(FIRST, SECOND);

        _line.Room.Harness.State.BannedUntilByPlayerId[FIRST] = _line
            .Room.Clock.GetUtcNow()
            .UtcDateTime.AddHours(1);
        await _line.LeaveRoomAsync(INSIDE);

        _line.LeftLine().Should().Equal((FIRST, true));
        _line.Forwarded().Should().Equal(SECOND);
    }

    [Fact]
    public async Task A_password_changed_while_waiting_keeps_them_out_when_their_turn_comes()
    {
        _line.Lock(RoomDoorModeType.Password, "secret");
        (await _line.Queue.JoinAsync(FIRST, "secret", false, Ct)).Should().BeTrue();

        _line.Lock(RoomDoorModeType.Password, "changed");
        await _line.LeaveRoomAsync(INSIDE);

        _line.LeftLine().Should().Equal((FIRST, true));
        _line.Forwarded().Should().BeEmpty();
    }

    [Fact]
    public async Task Leaving_the_line_moves_everyone_behind_up()
    {
        await _line.JoinAsync(FIRST, SECOND, THIRD);

        await _line.Grain.LeaveQueueAsync(FIRST, Ct);

        _line.LastStatus(SECOND).Sets[0].Lanes[0].Ahead.Should().Be(0);
        _line.LastStatus(THIRD).Sets[0].Lanes[0].Ahead.Should().Be(1);
    }

    [Fact]
    public async Task A_waiter_watches_while_a_spectator_place_is_free_and_otherwise_keeps_waiting_blind()
    {
        var line = new Line(new RoomConfig { QueueMaxSpectators = 1 });

        await line.JoinAsync(FIRST, SECOND);

        (await line.Grain.ChangeQueueAsync(FIRST, RoomQueueTargetType.Spectator, Ct))
            .Should()
            .BeTrue("the caller starts their watch");
        (await line.Grain.ChangeQueueAsync(SECOND, RoomQueueTargetType.Spectator, Ct))
            .Should()
            .BeFalse("there is no place to watch from");

        // No CantConnect, which would end the wait: the window comes back as it was.
        line.Fakes.Sent<CantConnectMessageComposer>().Should().BeEmpty();
        line.LastStatus(SECOND).Sets[0].Target.Should().Be(RoomQueueTargetType.Visitor);

        // A spectator asking for the visitors' line keeps watching, in the same place: the client
        // has no message that ends a watch without an avatar.
        (await line.Grain.ChangeQueueAsync(FIRST, RoomQueueTargetType.Visitor, Ct))
            .Should()
            .BeFalse();
        line.Queue.IsSpectating(FIRST).Should().BeTrue();
        Line.Shape(line.LastStatus(FIRST))
            .Should()
            .Equal(
                (RoomQueueTargetType.Spectator, RoomQueueCodes.NORMAL_LANE, 0),
                (RoomQueueTargetType.Visitor, RoomQueueCodes.NORMAL_LANE, 0)
            );
    }

    [Fact]
    public async Task A_spectators_view_opens_with_YouAreSpectator_before_the_room_and_ends_with_their_place()
    {
        await _line.JoinAsync(FIRST);

        (await _line.Grain.GetSpectatorViewAsync(FIRST, Ct)).Should().BeNull("they wait blind");

        await _line.Grain.ChangeQueueAsync(FIRST, RoomQueueTargetType.Spectator, Ct);

        var view = (await _line.Grain.GetSpectatorViewAsync(FIRST, Ct))!;
        var types = view.Composers.Select(x => x.GetType()).ToList();

        types[0].Should().Be<YouAreSpectatorMessageComposer>();
        types
            .IndexOf(typeof(FloorHeightMapMessageComposer))
            .Should()
            .BeGreaterThan(
                0,
                "the client builds the room on it, and must know it spectates by then"
            );
        types.Should().Contain(typeof(RoomEntryInfoMessageComposer));
        types.Should().NotContain(typeof(YouAreControllerMessageComposer));
        view.Composers[^1]
            .Should()
            .BeOfType<RoomQueueStatusMessageComposer>()
            .Which.Sets[0]
            .Target.Should()
            .Be(RoomQueueTargetType.Spectator);

        // A spectator is no visitor: the room counts its avatars only.
        (await _line.Grain.GetRoomPopulationAsync(Ct)).Should().Be(1);
    }

    [Fact]
    public async Task A_freed_place_lets_a_spectator_walk_in_where_they_stand()
    {
        await _line.JoinAsync(FIRST);
        await _line.Grain.ChangeQueueAsync(FIRST, RoomQueueTargetType.Spectator, Ct);

        await _line.LeaveRoomAsync(INSIDE);

        var told = _line.Fakes.Log.Of("EnterQueuedRoomAsync").Should().ContainSingle().Subject;

        Convert.ToInt64(told.Key).Should().Be(FIRST);
        told.Args[0].Should().Be(ROOM);
        told.Args[1].Should().Be((PlayerId)OWNER);
        _line.Forwarded().Should().BeEmpty("a spectator is not sent round through the door");
        _line.Queue.HasHeldPlace(FIRST).Should().BeTrue();
    }

    [Fact]
    public async Task A_spectator_walking_in_is_told_first_they_no_longer_spectate()
    {
        var events = new TestEventBus();

        events.Record<RoomEnteredEvent>();
        GrainHarness.Replace(_line.Grain, events.System);
        await _line.JoinAsync(FIRST, SECOND);
        await _line.Grain.ChangeQueueAsync(FIRST, RoomQueueTargetType.Spectator, Ct);
        await _line.LeaveRoomAsync(INSIDE);

        var tail = await _line.EnterAsync(FIRST);

        tail.Select(x => x.GetType())
            .Take(2)
            .Should()
            .Equal(typeof(YouAreNotSpectatorMessageComposer), typeof(UsersMessageComposer));
        _line.Queue.HasHeldPlace(FIRST).Should().BeFalse("the place is theirs now");
        await events.WhenPublishedAsync<RoomEnteredEvent>(1);

        // One who came in through the door is entered as anyone is.
        await _line.LeaveRoomAsync(FIRST);
        _line.Forwarded().Should().Equal(SECOND);
        (await _line.EnterAsync(SECOND))
            .Should()
            .NotContain(x => x is YouAreNotSpectatorMessageComposer);
    }

    [Fact]
    public async Task A_room_that_unloads_sends_its_line_away_and_gives_it_no_place()
    {
        await _line.JoinAsync(FIRST, SECOND);
        await _line.Grain.ChangeQueueAsync(SECOND, RoomQueueTargetType.Spectator, Ct);

        await _line.Room.Harness.Module<RoomModerationModule>().RemoveEveryoneAndUnloadAsync(Ct);

        _line.LeftLine().Should().BeEquivalentTo([(FIRST, false), (SECOND, false)]);
        _line.Forwarded().Should().BeEmpty();
        _line.Fakes.Log.Of("EnterQueuedRoomAsync").Should().BeEmpty();
        _line.Queue.IsWaiting.Should().BeFalse();
    }

    [Fact]
    public async Task Every_place_a_room_has_goes_to_the_line_in_order()
    {
        await _line.JoinAsync(FIRST, SECOND, THIRD);

        _line.Room.Harness.State.RoomSnapshot = _line.Room.Harness.State.RoomSnapshot with
        {
            PlayersMax = 3,
        };
        await _line.Queue.AdmitAsync(Ct);

        _line.Forwarded().Should().Equal(FIRST, SECOND);
        _line.LastStatus(THIRD).Sets[0].Lanes[0].Ahead.Should().Be(0);
    }

    /// <summary>A room with one place, taken by <see cref="INSIDE"/>, and its line.</summary>
    private sealed class Line
    {
        public Line(RoomConfig config)
        {
            Room = new WiredRoom(8, 8, roomConfig: config);
            Room.Harness.State.RoomSnapshot = Room.Harness.State.RoomSnapshot with
            {
                OwnerId = (PlayerId)OWNER,
                DoorMode = RoomDoorModeType.Open,
                Password = string.Empty,
                PlayersMax = 1,
            };
            // Everything an entry loads is loaded: the room is full, so its visitors walked in.
            Room.Harness.State.IsPetsLoaded = true;
            Room.Harness.State.IsBotsLoaded = true;
            Room.Harness.State.IsMutesLoaded = true;
            Room.Harness.State.IsBansLoaded = true;
            Room.Harness.State.IsFilterLoaded = true;

            Fakes.Handlers["GetResolvedAsync"] = _ =>
                Task.FromResult(ResolvedPermissionsSnapshot.EMPTY);
            Fakes.Handlers["CreateAvatarFromPlayerSnapshot"] = call => new RoomPlayerAvatar
            {
                ObjectId = (RoomObjectId)call.Args[0]!,
                PlayerId = ((PlayerSummarySnapshot)call.Args[1]!).PlayerId,
            };

            Room.Enter(50, 3, 3, playerId: INSIDE);
        }

        public WiredRoom Room { get; }

        public RoomGrain Grain => Room.Harness.Room;

        public RoomQueueModule Queue => Room.Harness.Module<RoomQueueModule>();

        public RoomEntryModule Entry => Room.Harness.Module<RoomEntryModule>();

        public Fakes Fakes => Room.Harness.Fakes;

        public void Lock(RoomDoorModeType door, string password = "") =>
            Room.Harness.State.RoomSnapshot = Room.Harness.State.RoomSnapshot with
            {
                DoorMode = door,
                Password = password,
            };

        public async Task JoinAsync(params int[] players)
        {
            foreach (var player in players)
                (await Queue.JoinAsync(player, null, false, Ct)).Should().BeTrue();
        }

        public Task LeaveRoomAsync(int playerId) =>
            Grain.RemoveAvatarFromPlayerAsync(
                ActionContext.CreateForPlayer(playerId, ROOM),
                playerId,
                Ct
            );

        public RoomQueueStatusMessageComposer LastStatus(int playerId) =>
            Fakes.SentToPlayer<RoomQueueStatusMessageComposer>(playerId).Last();

        public static IEnumerable<(RoomQueueTargetType, string, int)> Shape(
            RoomQueueStatusMessageComposer status
        ) =>
            status.Sets.SelectMany(set =>
                set.Lanes.Select(lane => (set.Target, lane.Type, lane.Ahead))
            );

        /// <summary>Who the room forwarded into itself, in order.</summary>
        public IEnumerable<long> Forwarded() =>
            Fakes
                .Log.Of("ForwardToRoomAsync")
                .Where(x => (RoomId)x.Args[0]! == ROOM)
                .Select(x => Convert.ToInt64(x.Key));

        /// <summary>Who the room told it let go from its line, and whether as refused.</summary>
        public IEnumerable<(long, bool)> LeftLine() =>
            Fakes
                .Log.Of("OnLeftRoomQueueAsync")
                .Select(x => (Convert.ToInt64(x.Key), (bool)x.Args[1]!));

        public async Task<IReadOnlyList<IComposer>> EnterAsync(int playerId) =>
            await Grain.CreateAvatarFromPlayerAsync(
                ActionContext.CreateForPlayer((PlayerId)playerId, ROOM),
                new PlayerSummarySnapshot
                {
                    PlayerId = (PlayerId)playerId,
                    Name = "player",
                    Motto = string.Empty,
                    Figure = string.Empty,
                    Gender = default,
                    AchievementScore = 0,
                    BadgesRank = 0,
                    IsOnline = true,
                    CreatedAt = DateTime.UtcNow,
                    LastUpdated = DateTime.UtcNow,
                    RespectPoints = 0,
                    RespectsLeft = 0,
                    PetRespectsLeft = 0,
                    RespectReplenishesLeft = 0,
                },
                RoomEntrySnapshot.Default,
                Ct
            );
    }
}
