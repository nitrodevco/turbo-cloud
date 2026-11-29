using System.Collections.Immutable;
using FluentAssertions;
using Orleans;
using Orleans.Runtime;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Permissions;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Settings;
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
/// held for them, and they arrive the way they came: a blind waiter is forwarded into the room, a
/// spectator walks in where they stand (YouAreNotSpectator ahead of their own avatar), and only
/// while the place is still theirs. A full room used to turn every visitor away.
/// </summary>
public sealed class RoomQueueTests
{
    private const int OWNER = 1;
    private const int INSIDE = 150;
    private const int FIRST = 201;
    private const int SECOND = 202;
    private const int THIRD = 203;

    private static readonly RoomId ROOM = 1;

    private static readonly RoomEntrySnapshot TELEPORTED = new()
    {
        Method = RoomEntryMethodType.Teleport,
        TeleportId = 77,
        SourceRoomId = 9,
    };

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

        (await line.JoinAsync(FIRST)).Should().BeTrue();
        (await line.JoinAsync(SECOND)).Should().BeTrue();
        (await line.JoinAsync(THIRD)).Should().BeFalse();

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
        await _line.JoinAllAsync(FIRST, SECOND);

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
    public async Task A_turn_sends_them_in_the_way_they_came_to_the_door()
    {
        (await _line.JoinAsync(FIRST, TELEPORTED)).Should().BeTrue();

        await _line.LeaveRoomAsync(INSIDE);

        _line
            .Fakes.Log.Of("ForwardToRoomAsync")
            .Should()
            .ContainSingle()
            .Which.Args[1]
            .Should()
            .Be(TELEPORTED, "the far half and the room they came from reach the room again");
    }

    [Fact]
    public async Task An_unused_held_place_runs_out_and_passes_to_the_next()
    {
        await _line.JoinAllAsync(FIRST, SECOND);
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
    public async Task A_status_that_does_not_arrive_holds_up_nothing_the_line_does()
    {
        await _line.JoinAllAsync(FIRST, SECOND, THIRD);
        await _line.LeaveRoomAsync(INSIDE);

        // A presence that cannot take the line's news (a call that timed out).
        _line.Fakes.Handlers["SendComposerAsync"] = call =>
            call.Args[0] is RoomQueueStatusMessageComposer
                ? Task.FromException(new TimeoutException("presence"))
                : Fakes.NotHandled;

        _line.Room.Clock.AdvanceMs(new RoomConfig().QueueHeldPlaceMs);
        await _line.Queue.ExpireHeldPlacesAsync(_line.Room.Harness.NowMs(), Ct);

        _line.Forwarded().Should().Equal(FIRST, SECOND);
    }

    [Fact]
    public async Task A_ban_the_line_was_not_told_of_is_found_when_their_turn_comes()
    {
        await _line.JoinAllAsync(FIRST, SECOND);

        // Banned another way than the room's own ban (a row the room loaded later, say).
        _line.Room.Harness.State.BannedUntilByPlayerId[FIRST] = _line
            .Room.Clock.GetUtcNow()
            .UtcDateTime.AddHours(1);
        await _line.LeaveRoomAsync(INSIDE);

        _line.LeftLine().Should().Equal((FIRST, true));
        _line.Forwarded().Should().Equal(SECOND);
    }

    [Fact]
    public async Task Banning_a_waiter_takes_them_out_of_the_line_at_once()
    {
        await _line.JoinAllAsync(FIRST, SECOND);

        (
            await _line
                .Room.Harness.Module<RoomModerationModule>()
                .BanPlayerAsync(
                    ActionContext.CreateForPlayer(OWNER, ROOM),
                    FIRST,
                    RoomBanDurationType.Hour,
                    Ct
                )
        )
            .Should()
            .BeTrue();

        _line.LeftLine().Should().Equal((FIRST, true));
        _line.LastStatus(SECOND).Sets[0].Lanes[0].Ahead.Should().Be(0);
        _line.Forwarded().Should().BeEmpty("the room is still full");
    }

    [Fact]
    public async Task A_password_changed_while_waiting_keeps_them_out_when_their_turn_comes()
    {
        _line.Lock(RoomDoorModeType.Password, "secret");
        (await _line.Queue.JoinAsync(FIRST, "secret", RoomEntrySnapshot.Default, Ct))
            .Should()
            .BeTrue();

        _line.Lock(RoomDoorModeType.Password, "changed");
        await _line.LeaveRoomAsync(INSIDE);

        _line.LeftLine().Should().Equal((FIRST, true));
        _line.Forwarded().Should().BeEmpty();
    }

    [Fact]
    public async Task Leaving_the_line_moves_everyone_behind_up()
    {
        await _line.JoinAllAsync(FIRST, SECOND, THIRD);

        await _line.Grain.LeaveQueueAsync(FIRST, Ct);

        _line.LastStatus(SECOND).Sets[0].Lanes[0].Ahead.Should().Be(0);
        _line.LastStatus(THIRD).Sets[0].Lanes[0].Ahead.Should().Be(1);
    }

    [Fact]
    public async Task A_place_held_for_one_who_asks_again_is_theirs_without_a_second_place_in_line()
    {
        await _line.JoinAllAsync(FIRST, SECOND);
        await _line.LeaveRoomAsync(INSIDE);

        // Their client asked for the room as their turn came: told Queue, then given the place.
        (await _line.JoinAsync(FIRST)).Should().BeTrue();

        _line.Forwarded().Should().Equal(FIRST, FIRST);
        _line.Room.Harness.State.Queue.Select(x => x.PlayerId).Should().Equal((PlayerId)SECOND);

        // Leaving gives back the place and leaves nothing behind to be given a second turn.
        await _line.Grain.LeaveQueueAsync(FIRST, Ct);

        _line.Queue.HasHeldPlace(FIRST).Should().BeFalse();
        _line.Room.Harness.State.Queue.Should().BeEmpty();
        _line.Forwarded().Should().Equal(FIRST, FIRST, SECOND);
    }

    [Fact]
    public async Task A_player_reloading_a_full_room_keeps_their_place_from_the_line()
    {
        await _line.JoinAllAsync(FIRST);

        await _line.Grain.HoldPlaceForReentryAsync(INSIDE, Ct);
        await _line.LeaveRoomAsync(INSIDE);

        _line.Forwarded().Should().BeEmpty("the place is the reloader's");

        await _line.EnterAsync(INSIDE);

        _line.Queue.HasHeldPlace(INSIDE).Should().BeFalse("it is their avatar's again");
        _line.Queue.IsFull().Should().BeTrue();
        _line.Forwarded().Should().BeEmpty();
        _line.Room.Harness.State.AvatarsByPlayerId.Keys.Should().Equal((PlayerId)INSIDE);
    }

    [Fact]
    public async Task A_room_with_places_left_holds_none_for_a_reload()
    {
        _line.Room.Harness.State.RoomSnapshot = _line.Room.Harness.State.RoomSnapshot with
        {
            PlayersMax = 2,
        };

        await _line.Grain.HoldPlaceForReentryAsync(INSIDE, Ct);

        _line.Queue.HasHeldPlace(INSIDE).Should().BeFalse("nobody waits for a place it would keep");
    }

    [Fact]
    public async Task The_change_button_takes_no_place_until_the_room_is_shown()
    {
        await _line.JoinAllAsync(FIRST);

        (await _line.Grain.ChangeQueueAsync(FIRST, RoomQueueTargetType.Spectator, Ct))
            .Should()
            .BeTrue("the caller starts their watch");
        _line.Queue.IsSpectating(FIRST).Should().BeFalse("nothing of the room is shown them yet");

        // Their turn comes before their presence has the room's stream: they wait blind still,
        // and are sent in as a blind waiter is, not told to walk in where they stand.
        await _line.LeaveRoomAsync(INSIDE);

        _line.Forwarded().Should().Equal(FIRST);
        _line.Fakes.Log.Of("EnterQueuedRoomAsync").Should().BeEmpty();
        (await _line.Grain.StartSpectatingAsync(FIRST, Ct))
            .Should()
            .BeNull("their place is held: they are no longer in the line");
    }

    [Fact]
    public async Task A_waiter_watches_while_a_spectator_place_is_free_and_otherwise_keeps_waiting_blind()
    {
        var line = new Line(new RoomConfig { QueueMaxSpectators = 1 });

        await line.JoinAllAsync(FIRST, SECOND);

        await line.SpectateAsync(FIRST);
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
    public async Task One_walking_in_from_watching_still_takes_a_spectator_place()
    {
        var line = new Line(new RoomConfig { QueueMaxSpectators = 1 });

        await line.JoinAllAsync(FIRST, SECOND);
        await line.SpectateAsync(FIRST);
        await line.LeaveRoomAsync(INSIDE);

        // FIRST watches until their avatar is made.
        (await line.Grain.ChangeQueueAsync(SECOND, RoomQueueTargetType.Spectator, Ct))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_spectators_view_opens_with_YouAreSpectator_before_the_room_and_ends_with_their_place()
    {
        await _line.JoinAllAsync(FIRST);

        var view = (await _line.Grain.StartSpectatingAsync(FIRST, Ct))!;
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
        _line.Queue.IsSpectating(FIRST).Should().BeTrue("the view and the place come together");

        // A spectator is no visitor: the room counts its avatars only.
        (await _line.Grain.GetRoomPopulationAsync(Ct)).Should().Be(1);

        (await _line.Grain.StartSpectatingAsync(SECOND, Ct))
            .Should()
            .BeNull("they wait in no line");
    }

    [Fact]
    public async Task A_freed_place_lets_a_spectator_walk_in_where_they_stand()
    {
        await _line.JoinAllAsync(FIRST);
        await _line.SpectateAsync(FIRST);

        await _line.LeaveRoomAsync(INSIDE);

        var told = _line.Fakes.Log.Of("EnterQueuedRoomAsync").Should().ContainSingle().Subject;

        Convert.ToInt64(told.Key).Should().Be(FIRST);
        told.Args[0].Should().Be(ROOM);
        told.Args[1].Should().Be((PlayerId)OWNER);
        _line.Forwarded().Should().BeEmpty("a spectator is not sent round through the door");
        _line.Queue.HasHeldPlace(FIRST).Should().BeTrue();
    }

    [Fact]
    public async Task A_spectator_walking_in_is_told_first_they_no_longer_spectate_and_it_counts_once()
    {
        var events = new TestEventBus();

        events.Record<RoomEnteredEvent>();
        GrainHarness.Replace(_line.Grain, events.System);
        await _line.JoinAllAsync(FIRST, SECOND);
        await _line.SpectateAsync(FIRST);
        await _line.LeaveRoomAsync(INSIDE);

        var tail = (await _line.WalkInAsync(FIRST))!.Value;

        tail.Select(x => x.GetType())
            .Take(2)
            .Should()
            .Equal(typeof(YouAreNotSpectatorMessageComposer), typeof(UsersMessageComposer));
        _line.Queue.HasHeldPlace(FIRST).Should().BeFalse("the place is theirs now");
        await events.WhenPublishedAsync<RoomEnteredEvent>(1);
        events
            .Of<RoomEnteredEvent>()
            .Should()
            .ContainSingle()
            .Which.PlayerId.Should()
            .Be((PlayerId)FIRST);

        // One who came in through the door is entered as anyone is: the service raises theirs.
        await _line.LeaveRoomAsync(FIRST);
        _line.Forwarded().Should().Equal(SECOND);
        (await _line.EnterAsync(SECOND))
            .Should()
            .NotContain(x => x is YouAreNotSpectatorMessageComposer);
        await events.WhenPublishedAsync<RoomEnteredEvent>(1);
        events.Of<RoomEnteredEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_spectator_holding_a_place_who_asks_for_the_room_again_is_entered_as_anyone()
    {
        var events = new TestEventBus();

        events.Record<RoomEnteredEvent>();
        GrainHarness.Replace(_line.Grain, events.System);
        await _line.JoinAllAsync(FIRST);
        await _line.SpectateAsync(FIRST);
        await _line.LeaveRoomAsync(INSIDE);

        // Their client asked again: a new room session, which shows nothing it watched.
        var tail = await _line.EnterAsync(FIRST);

        tail.Should().NotContain(x => x is YouAreNotSpectatorMessageComposer);
        _line.Queue.HasHeldPlace(FIRST).Should().BeFalse();
        await events.WhenPublishedAsync<RoomEnteredEvent>(0);
        events.Of<RoomEnteredEvent>().Should().BeEmpty("the service raises it for this entry");
    }

    [Fact]
    public async Task A_spectator_whose_place_was_taken_away_does_not_walk_in()
    {
        await _line.JoinAllAsync(FIRST);
        await _line.SpectateAsync(FIRST);
        await _line.LeaveRoomAsync(INSIDE);

        // Banned between the room telling their presence to walk in and the presence coming back.
        await _line.Queue.RefuseAsync(FIRST, Ct);

        (await _line.WalkInAsync(FIRST)).Should().BeNull();
        _line.Room.Harness.State.AvatarsByPlayerId.Should().NotContainKey((PlayerId)FIRST);
    }

    [Fact]
    public async Task A_spectator_whose_place_ran_out_or_whose_room_closes_does_not_walk_in()
    {
        await _line.JoinAllAsync(FIRST);
        await _line.SpectateAsync(FIRST);
        await _line.LeaveRoomAsync(INSIDE);

        _line.Room.Clock.AdvanceMs(new RoomConfig().QueueHeldPlaceMs);
        (await _line.WalkInAsync(FIRST)).Should().BeNull("the place ran out");

        var closing = new Line(new RoomConfig());

        await closing.JoinAllAsync(FIRST);
        await closing.SpectateAsync(FIRST);
        await closing.LeaveRoomAsync(INSIDE);
        closing.Room.Harness.State.IsDeleting = true;

        (await closing.WalkInAsync(FIRST)).Should().BeNull("the room is being deleted");
        closing.Room.Harness.State.AvatarsByPlayerId.Should().NotContainKey((PlayerId)FIRST);
    }

    [Fact]
    public async Task A_room_cleared_for_unloading_sends_its_line_away_and_gives_it_no_place()
    {
        await _line.JoinAllAsync(FIRST, SECOND);
        await _line.SpectateAsync(SECOND);

        await _line.Room.Harness.Module<RoomModerationModule>().RemoveEveryoneAndUnloadAsync(Ct);

        _line.LeftLine().Should().BeEquivalentTo([(FIRST, false), (SECOND, false)]);
        _line.Forwarded().Should().BeEmpty();
        _line.Fakes.Log.Of("EnterQueuedRoomAsync").Should().BeEmpty();
        _line.Queue.IsWaiting.Should().BeFalse();
    }

    [Fact]
    public async Task A_room_with_a_line_stays_loaded_and_one_that_deactivates_sends_the_line_away()
    {
        await _line.JoinAllAsync(FIRST);

        // The directory unloads a room it counts nobody in: a line is somebody.
        _line.Grain.DeactivateRoom();
        _line.Deactivations().Should().Be(0);

        await _line.Grain.OnDeactivateAsync(
            new DeactivationReason(DeactivationReasonCode.ShuttingDown, "test"),
            Ct
        );

        _line.LeftLine().Should().Equal((FIRST, false));
        _line.Queue.IsWaiting.Should().BeFalse();

        _line.Grain.DeactivateRoom();
        _line.Deactivations().Should().Be(1, "nobody waits any more");
    }

    [Fact]
    public async Task A_room_left_empty_while_a_place_is_held_for_its_line_does_not_unload_itself()
    {
        var line = new Line(new RoomConfig { QueueHeldPlaceMs = 60_000 });

        await line.JoinAllAsync(FIRST);
        await line.LeaveRoomAsync(INSIDE);

        // Habbo's empty room unloads after 35 s; the place waits for FIRST for 60.
        await line.TickForAsync(50_000);

        line.Deactivations().Should().Be(0, "FIRST is on their way in");
    }

    [Fact]
    public async Task Every_free_place_goes_to_the_line_in_order()
    {
        await _line.JoinAllAsync(FIRST, SECOND, THIRD);

        _line.Room.Harness.State.RoomSnapshot = _line.Room.Harness.State.RoomSnapshot with
        {
            PlayersMax = 3,
        };
        await _line.Queue.AdmitAsync(Ct);

        _line.Forwarded().Should().Equal(FIRST, SECOND);
        _line.LastStatus(THIRD).Sets[0].Lanes[0].Ahead.Should().Be(0);
    }

    [Fact]
    public async Task The_owner_raising_the_visitor_limit_lets_the_line_in()
    {
        using var sqlite = new SqliteDb();
        var line = await Line.SavedAsync(sqlite);

        await line.JoinAllAsync(FIRST, SECOND, THIRD);

        var result = await line.Grain.SaveRoomSettingsAsync(
            ActionContext.CreateForPlayer(OWNER, ROOM),
            Settings(maximumVisitors: 3),
            Ct
        );

        result.Error.Should().Be(RoomSettingsSaveErrorType.None);
        line.Forwarded().Should().Equal(FIRST, SECOND);
    }

    private static RoomSettingsUpdateSnapshot Settings(int maximumVisitors) =>
        new()
        {
            Name = "Party",
            Description = "",
            DoorMode = (int)RoomDoorModeType.Open,
            Password = string.Empty,
            MaximumVisitors = maximumVisitors,
            CategoryId = null,
            Tags = [],
            TradeMode = RoomTradeModeType.Disabled,
            AllowPets = true,
            AllowPetsEat = true,
            AllowWalkThrough = false,
            HideWalls = false,
            WallThickness = RoomThicknessType.Normal,
            FloorThickness = RoomThicknessType.Normal,
            WhoCanMute = ModSettingType.Owner,
            WhoCanKick = ModSettingType.Owner,
            WhoCanBan = ModSettingType.Owner,
            ChatProtection = ChatFloodSensitivityType.Minimal,
            LeaveOnDoorTile = false,
            IdleSleepEnabled = false,
            IdleSleepTimeoutSeconds = 0,
            IdleAutokickEnabled = false,
            IdleAutokickTimeoutSeconds = 0,
            MuteAllPets = false,
        };

    /// <summary>A room with one place, taken by <see cref="INSIDE"/>, and its line.</summary>
    private sealed class Line
    {
        public Line(RoomConfig config, SqliteDb? db = null)
        {
            Room = new WiredRoom(8, 8, roomConfig: config, db: db);
            Room.Harness.State.RoomSnapshot = Room.Harness.State.RoomSnapshot with
            {
                OwnerId = (PlayerId)OWNER,
                Name = "Party",
                Description = string.Empty,
                DoorMode = RoomDoorModeType.Open,
                Password = string.Empty,
                Tags = ImmutableArray<string>.Empty,
                ChatProtection = ChatFloodSensitivityType.Minimal,
                PlayersMax = 1,
                ModSettings = ModSettingsSnapshot.OwnerOnly,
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

        /// <summary>The line's room with its row saved, so its owner can save its settings.</summary>
        public static async Task<Line> SavedAsync(SqliteDb sqlite)
        {
            sqlite.Insert(
                new PlayerEntity
                {
                    Id = OWNER,
                    Name = "owner",
                    Figure = "hd-180-1",
                    Gender = AvatarGenderType.Male,
                    PlayerStatus = PlayerStatusType.Offline,
                }
            );
            sqlite.Insert(
                new RoomModelEntity
                {
                    Id = 1,
                    Name = "model",
                    Model = "00",
                    DoorX = 0,
                    DoorY = 0,
                    DoorRotation = Rotation.North,
                    Enabled = true,
                    Custom = false,
                }
            );

            var line = new Line(new RoomConfig(), sqlite);

            await using var ctx = await line.Grain._dbCtxFactory.CreateDbContextAsync(Ct);

            ctx.Rooms.Add(
                new RoomEntity
                {
                    Id = 1,
                    LastActive = ManualTimeProvider.FixedStart.UtcDateTime,
                    Name = "Party",
                    PlayerEntityId = OWNER,
                    RoomModelEntityId = 1,
                    DoorMode = RoomDoorModeType.Open,
                    Password = null,
                    UsersNow = 1,
                    PlayersMax = 1,
                    WallHeight = -1,
                    HideWalls = false,
                    ThicknessWall = RoomThicknessType.Normal,
                    ThicknessFloor = RoomThicknessType.Normal,
                    AllowBlocking = false,
                    AllowPets = true,
                    AllowPetsEat = true,
                    TradeType = RoomTradeModeType.Disabled,
                    MuteType = ModSettingType.Owner,
                    KickType = ModSettingType.Owner,
                    BanType = ModSettingType.Owner,
                    ChatFloodType = ChatFloodSensitivityType.Minimal,
                    PlayerEntity = null!,
                    RoomModelEntity = null!,
                }
            );
            await ctx.SaveChangesAsync(Ct);

            return line;
        }

        public WiredRoom Room { get; }

        public RoomGrain Grain => Room.Harness.Room;

        public RoomQueueModule Queue => Room.Harness.Module<RoomQueueModule>();

        public RoomEntryModule Entry => Room.Harness.Module<RoomEntryModule>();

        public Fakes Fakes => Room.Harness.Fakes;

        public int Deactivations() =>
            Fakes.Log.Calls.Count(x =>
                x.Interface == typeof(IGrainRuntime)
                && x.Method == nameof(IGrainRuntime.DeactivateOnIdle)
            );

        /// <summary>The room's own tick, every avatar tick, for this long.</summary>
        public async Task TickForAsync(int forMs)
        {
            var tick = typeof(RoomGrain).GetMethod(
                "ProcessRoomTickAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
            )!;

            for (var elapsed = 0; elapsed < forMs; elapsed += 500)
            {
                Room.Harness.Clock.AdvanceMs(500);
                await (Task)tick.Invoke(Grain, [Ct])!;
            }
        }

        public void Lock(RoomDoorModeType door, string password = "") =>
            Room.Harness.State.RoomSnapshot = Room.Harness.State.RoomSnapshot with
            {
                DoorMode = door,
                Password = password,
            };

        public Task<bool> JoinAsync(int playerId, RoomEntrySnapshot? arrival = null) =>
            Queue.JoinAsync(playerId, null, arrival ?? RoomEntrySnapshot.Default, Ct);

        public async Task JoinAllAsync(params int[] players)
        {
            foreach (var player in players)
                (await JoinAsync(player)).Should().BeTrue();
        }

        /// <summary>As the window's spectator button and the presence's watch take a place.</summary>
        public async Task SpectateAsync(int playerId)
        {
            (await Grain.ChangeQueueAsync(playerId, RoomQueueTargetType.Spectator, Ct))
                .Should()
                .BeTrue();
            (await Grain.StartSpectatingAsync(playerId, Ct)).Should().NotBeNull();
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
                Summary(playerId),
                RoomEntrySnapshot.Default,
                Ct
            );

        public Task<ImmutableArray<IComposer>?> WalkInAsync(int playerId) =>
            Grain.WalkInFromLineAsync(
                ActionContext.CreateForPlayer((PlayerId)playerId, ROOM),
                Summary(playerId),
                Ct
            );

        private static PlayerSummarySnapshot Summary(int playerId) =>
            new()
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
            };
    }
}
