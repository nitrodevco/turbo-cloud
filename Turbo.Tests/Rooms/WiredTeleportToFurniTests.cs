using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Teleport To Furni" with a signal's users, as a hotel builds it: a stack sends a signal with
/// every user a selector picked, a second stack receives it and teleports those users onto a
/// furni. The box is saved the way the client sends it, and run with a real execution context.
/// A teleport puts a user down without walking, so users already standing on the furni do not stop
/// the others; a closed tile and a furni nobody can stand on still do. Without "fast teleportation"
/// the user lands on the first avatar cycle 1.5 s after the box fired (official client capture
/// 2026-10-16 to 2026-10-24).
/// </summary>
public sealed class WiredTeleportToFurniTests
{
    private const int BOX = 7;
    private const int TARGET = 30;

    private const long FIRED_AT = 10_000;
    private const int ROOM_TICK_MS = 50;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    public WiredTeleportToFurniTests()
    {
        // Three users standing apart; one furni, on a tile of its own, to teleport them to.
        _room.Enter(5, 1, 1);
        _room.Enter(6, 1, 3);
        _room.Enter(7, 3, 1);
    }

    [Fact]
    public async Task EveryUserTheSignalCarries_IsTeleportedOntoTheFurni()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers);

        var moved = await ExecuteAsync(box, signalUsers: [5, 6, 7], triggerer: 5);

        moved.Should().BeTrue();
        _room.Positions().Should().Equal("5@5,5", "6@5,5", "7@5,5");
    }

    [Fact]
    public async Task OnlyTheTriggererIsTeleported_WhenTheBoxUsesTheTriggeredUser()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.TriggeredUser);

        await ExecuteAsync(box, signalUsers: [5, 6, 7], triggerer: 5);

        _room.Positions().Should().Equal("5@5,5", "6@1,3", "7@3,1");
    }

    [Fact]
    public async Task ASignalWithNoUsers_TeleportsNobody()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers);

        var moved = await ExecuteAsync(box, signalUsers: [], triggerer: 5);

        moved.Should().BeFalse();
        _room.Positions().Should().Equal("5@1,1", "6@1,3", "7@3,1");
    }

    [Fact]
    public async Task TheSourceTheClientPicksIsKeptWhenTheBoxIsSaved()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers);

        box.GetPlayerSources()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Equal(WiredPlayerSourceType.SignalUsers);
        box.GetFurniSources()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Equal(WiredFurniSourceType.SelectedItems);
    }

    [Fact]
    public async Task ATeleportWithNowhereToStand_OnOrBesideTheFurni_IsRefused()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers, targetCanWalk: false);

        for (var x = 4; x <= 6; x++)
        for (var y = 4; y <= 6; y++)
            _room.TileFlags()[_room.Map.ToIdx(x, y)] |= RoomTileFlags.Closed;

        var moved = await ExecuteAsync(box, signalUsers: [5, 6, 7], triggerer: 5);

        moved.Should().BeFalse();
        _room.Positions().Should().Equal("5@1,1", "6@1,3", "7@3,1");
    }

    /// <summary>
    /// Onto a furni nobody can stand on (an antenna) Habbo puts the user on the tile in front of
    /// it, or the next free one clockwise (official client capture 2026-10-18, 2/2 each).
    /// </summary>
    [Theory]
    [InlineData(Rotation.North, new int[0], "5,4")]
    [InlineData(Rotation.East, new int[0], "6,5")]
    [InlineData(Rotation.South, new int[0], "5,6")]
    [InlineData(Rotation.West, new int[0], "4,5")]
    [InlineData(Rotation.West, new[] { 4, 5 }, "4,4")]
    [InlineData(Rotation.West, new[] { 4, 5, 4, 4 }, "5,4")]
    [InlineData(Rotation.North, new[] { 5, 4 }, "6,4")]
    public async Task ATeleportOntoAFurniNobodyCanStandOn_LandsInFrontOfIt_OrTheNextFreeTileClockwise(
        Rotation rotation,
        int[] taken,
        string landing
    )
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers, targetCanWalk: false);
        _room.FloorItem(TARGET).SetRotation(rotation);

        for (var i = 0; i < taken.Length; i += 2)
            _room.AddFloorItem(31 + i, taken[i], taken[i + 1], canWalk: false);

        var moved = await ExecuteAsync(box, signalUsers: [5, 6], triggerer: 5);

        moved.Should().BeTrue();
        _room.Positions().Should().Equal($"5@{landing}", $"6@{landing}", "7@3,1");
    }

    [Fact]
    public async Task ASlideOntoAUser_StillStops_UnlessTheMovementPhysicsLetItThrough()
    {
        // 6 stands on the tile 5 is slid to.
        PutUserOn(6, 2, 1);

        var blocked = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };
        var through = new WiredExecutionContext(_room.Harness.Room)
        {
            Policy = new WiredPolicy { MovePhysics = WiredMovePhysicsFlags.MoveThroughUsers },
            CancellationToken = Ct,
        };
        var avatar = _room.Avatars[5];
        var tile = _room.Map.ToIdx(2, 1);

        (await blocked.ProcessUserMovementAsync(avatar, tile, SlideAvatarMoveType.Slide))
            .Should()
            .BeFalse("a slide does not go through a user by default");
        (await through.ProcessUserMovementAsync(avatar, tile, SlideAvatarMoveType.Slide))
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task ATeleportOntoAUser_IsNotBlockedByThem()
    {
        PutUserOn(6, 2, 1);
        var context = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };

        (
            await context.ProcessUserMovementAsync(
                _room.Avatars[5],
                _room.Map.ToIdx(2, 1),
                SlideAvatarMoveType.None
            )
        )
            .Should()
            .BeTrue();
        _room.Positions().Should().Equal("5@2,1", "6@2,1", "7@3,1");
    }

    // --- "Fast teleportation" ---

    // Official client capture 2026-10-16 (walk-on + Teleport To, 2 of 2 runs): AvatarEffect 4 with
    // the box flash, UserUpdate at the target +2.0 s, AvatarEffect 0 +3.5 s and no WiredMovements.
    // Ours sent a WiredMovements glide (500 ms) in the tick the box fired.
    // Official client capture 2026-10-16 to 2026-10-24, every Teleport To recorded (wired matrix
    // action.8.B3/B4): AvatarEffect 4 at the fire, one UserUpdate where the user still stands
    // (+1.0 to +1.5 s), the landing UserUpdate one avatar cycle later and AvatarEffect 0 1.5 s
    // after that, no WiredMovements. A walk-on fires on a cycle: +1.5 / +2.0 / +3.5 s (2026-10-16
    // and 10-18, 16 fires); a click between two, so it all comes sooner (2026-10-24, B4 +1.15 /
    // +1.65 / +3.15 s). Ours sent no update before the landing, landed 2.0 s after any fire and
    // its landing went out on the cycle after that.
    // Fast, a click between two cycles (2026-12-27, lab ctx71 t1 and ctx75 q): shown on the first
    // cycle, landed on the second, AvatarEffect 0 half a second later. Ours landed 1.0 s after any
    // fire and told the room on the cycle after that.
    [Theory]
    [InlineData(false, 0, 1_500, 2_000, 3_500)]
    [InlineData(false, 200, 1_300, 1_800, 3_300)]
    [InlineData(true, 0, 500, 1_000, 1_500)]
    [InlineData(true, 200, 300, 800, 1_300)]
    public async Task ATeleport_ShowsTheUserWhereTheyStandOnceMore_ThenLandsOnTheNextAvatarCycle(
        bool fast,
        int intoCycle,
        int stillAt,
        int landsAt,
        int effectOffAt
    )
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers, fast: fast);
        await TickUntilAsync(FIRED_AT + intoCycle);

        var context = await RunAsync(box, signalUsers: [5]);

        context.UserMoves.Should().BeEmpty();
        _room.Avatars[5].EffectId.Should().Be(fast ? 235 : 4);

        var (updates, effectOff) = await WatchAsync(FIRED_AT + intoCycle);

        updates.Should().Equal($"+{stillAt} 1,1", $"+{landsAt} 5,5");
        effectOff.Should().Be(effectOffAt);
    }

    // Official client capture 2026-12-27 (lab ctx71 t0 and t1, 3/3 each): a user walking when the
    // box fires walks on until the cycle before they land, where they stand on the tile they were
    // stepping onto; with "fast teleportation" that is the next one. The walk does not go on
    // after the landing. Ours kept a normal teleport's user walking until they landed.
    [Theory]
    [InlineData(false, "+300 1,2>1,3", "+800 1,3>1,4", "+1300 1,4", "+1800 5,5")]
    [InlineData(true, "+300 1,2", "+800 5,5")]
    public async Task ATeleport_EndsAWalkOneCycleBeforeItLands(bool fast, params string[] shown)
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers, fast: fast);
        await TickUntilAsync(FIRED_AT - ROOM_TICK_MS);
        (
            await _room
                .Harness.Module<RoomAvatarModule>()
                .WalkAvatarToAsync(_room.Avatars[5], 1, 7, Ct)
        )
            .Should()
            .BeTrue();

        for (var t = FIRED_AT; t <= FIRED_AT + 200; t += ROOM_TICK_MS)
            await TickRoomAsync(t);

        _room.Avatars[5].NextTileId.Should().Be(_room.Map.ToIdx(1, 2));

        await RunAsync(box, signalUsers: [5]);

        (await WatchAsync(FIRED_AT + 200)).Updates.Should().Equal(shown);
        _room.Avatars[5].IsWalking.Should().BeFalse();
    }

    // Official client capture 2026-12-27 (lab ctx75 p, 2/2 each): a standing user who asks to walk
    // while the teleport is on its way sets out until the cycle before they land, which drops a walk
    // asked for just before it; one asked for after it starts where they land.
    [Theory]
    [InlineData(300, "+800 1,1>1,2", "+1300 1,2", "+1800 5,5")]
    [InlineData(1_100, "+1300 1,1", "+1800 5,5")]
    [InlineData(1_500, "+1300 1,1", "+1800 5,5>4,6")]
    public async Task AWalkAskedForDuringATeleport_IsDroppedOnlyJustBeforeItLands(
        int asksAt,
        params string[] shown
    )
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers);
        await TickUntilAsync(FIRED_AT + 200);
        await RunAsync(box, signalUsers: [5]);

        var updates = new List<string>();

        for (var at = 0; at < 1_800; at += ROOM_TICK_MS)
        {
            if (at == asksAt)
                await _room
                    .Harness.Module<RoomAvatarModule>()
                    .WalkAvatarToAsync(_room.Avatars[5], 1, 7, Ct);

            updates.AddRange(await UpdatesOfTickAsync(at + ROOM_TICK_MS, FIRED_AT + 200));
        }

        updates.Should().Equal(shown);
    }

    /// <summary>The room's ticks up to and with <paramref name="until"/>.</summary>
    private async Task TickUntilAsync(long until)
    {
        for (var t = FIRED_AT - 1_000; t <= until; t += ROOM_TICK_MS)
            await TickRoomAsync(t);
    }

    /// <summary>
    /// What the room is told of user 5 in the four seconds after a fire (where they stand, and the
    /// tile they step onto), and when their effect went.
    /// </summary>
    private async Task<(List<string> Updates, long EffectOffAt)> WatchAsync(long firedAt)
    {
        var updates = new List<string>();
        var effectOff = -1L;

        for (var after = ROOM_TICK_MS; after <= 4_000; after += ROOM_TICK_MS)
        {
            updates.AddRange(await UpdatesOfTickAsync(after, firedAt));

            if (effectOff < 0 && _room.Avatars[5].EffectId == 0)
                effectOff = after;
        }

        return (updates, effectOff);
    }

    private async Task<List<string>> UpdatesOfTickAsync(int after, long firedAt)
    {
        var before = _room.Harness.Fakes.AvatarUpdates().Count;

        await TickRoomAsync(firedAt + after);

        return
        [
            .. _room
                .Harness.Fakes.AvatarUpdates()
                .Skip(before)
                .SelectMany(x => x)
                .Where(x => x.ObjectId == 5)
                .Select(x => $"+{after} {x.X},{x.Y}{StepOf(x.Status)}"),
        ];

        static string StepOf(string status) =>
            status.Split('/').FirstOrDefault(x => x.StartsWith("mv ")) is { } step
                ? ">" + string.Join(',', step[3..].Split(',').Take(2))
                : string.Empty;
    }

    // Official client capture 2026-12-23: AvatarEffect 4 over a wired 5, and 5 again after it.
    [Fact]
    public async Task ATeleport_ShowsItsEffectOverAWiredOne()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers);
        _room.Avatars[5].SetWiredEffect(5);
        await TickRoomAsync(FIRED_AT);

        await RunAsync(box, signalUsers: [5]);
        _room.Avatars[5].ShownEffectId.Should().Be(4);

        for (var t = FIRED_AT + ROOM_TICK_MS; t <= FIRED_AT + 4_000; t += ROOM_TICK_MS)
            await TickRoomAsync(t);

        _room.Avatars[5].ShownEffectId.Should().Be(5);
    }

    // Official client capture 2026-12-24 (Teleport To): one who had kept a tile's 233 was sent 4 and
    // then 233; one put on a trampoline 4 and then 193, not on landing; one held in a snow trap 163,
    // 4 and then 0, and they walked off half a second after landing.
    [Theory]
    [InlineData(233, false, false, 4, 233)]
    [InlineData(0, true, false, 4, 193)]
    [InlineData(0, false, true, 4, 0)]
    public async Task What_comes_on_after_a_teleport_is_the_kept_effect_or_that_of_the_area_landed_on(
        int kept,
        bool ontoATrampoline,
        bool outOfATrap,
        params int[] sent
    )
    {
        var box = await PlaceBoxAsync(
            WiredPlayerSourceType.SignalUsers,
            trampoline: ontoATrampoline
        );
        var avatar = _room.Avatars[5];
        avatar.SetEffect(kept);
        await TickRoomAsync(FIRED_AT);

        if (outOfATrap)
        {
            avatar.SetEffect(163, AvatarEffectSource.Trap, FIRED_AT + 2_500);
            avatar.HeldUntilMs = _room.Harness.NowMs() + 60_000;
            (await WalkAwayAsync()).Should().BeFalse();
        }

        await RunAsync(box, signalUsers: [5]);

        for (var t = FIRED_AT + ROOM_TICK_MS; t <= FIRED_AT + 4_000; t += ROOM_TICK_MS)
            await TickRoomAsync(t);

        _room.Positions()[0].Should().Be("5@5,5");
        _room
            .Harness.Fakes.SentToRoom<AvatarEffectMessageComposer>()
            .Where(x => x.ObjectId == 5)
            .Select(x => x.EffectId)
            .Should()
            .Equal(sent);
        (await WalkAwayAsync()).Should().BeTrue();

        Task<bool> WalkAwayAsync() =>
            _room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(avatar, 6, 6, Ct);
    }

    /// <summary>A room tick as the room runs it: the avatars on their cycle, then wired.</summary>
    private async Task TickRoomAsync(long t)
    {
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(t, Ct);
        await Wired.ProcessWiredAsync(t, dormant: false, Ct);
    }

    [Fact]
    public async Task FastTeleportation_DoesNotLeaveUsersWhoAreAlreadyOnTheFurni()
    {
        var box = await PlaceBoxAsync(WiredPlayerSourceType.SignalUsers, fast: true);
        PutUserOn(5, 5, 5);

        await ExecuteAsync(box, signalUsers: [5, 6, 7], triggerer: 5);

        // Whoever is there stays there, and the others arrive: the option is about the animation.
        _room.Positions().Should().Equal("5@5,5", "6@5,5", "7@5,5");
    }

    private async Task<WiredExecutionContext> RunAsync(WiredActionTeleportTo box, int[] signalUsers)
    {
        var context = new WiredExecutionContext(_room.Harness.Room)
        {
            Signal = new WiredSelectionSet([], signalUsers.Select(x => (RoomObjectId)x)),
            CancellationToken = Ct,
        };

        await box.ExecuteAsync(context, Ct);

        return context;
    }

    private void PutUserOn(int objectId, int x, int y)
    {
        var avatar = _room.Avatars[objectId];

        _room.Map.RemoveAvatarAtIdx(avatar, _room.Map.ToIdx(avatar.X, avatar.Y), false);
        avatar.SetPosition(x, y);
        _room.Map.AddAvatarAtIdx(avatar, _room.Map.ToIdx(x, y), false);
    }

    private async Task<WiredActionTeleportTo> PlaceBoxAsync(
        WiredPlayerSourceType playerSource,
        bool targetCanWalk = true,
        bool fast = false,
        bool trampoline = false
    )
    {
        if (trampoline)
            _room.AddFloorItem(
                TARGET,
                5,
                5,
                canWalk: true,
                customParams: "193",
                createLogic: (stuff, ctx) => new FurnitureEffectAreaLogic(stuff, ctx)
            );
        else
            _room.AddFloorItem(TARGET, 5, 5, canWalk: targetCanWalk);

        var box = _room.AddBox<WiredActionTeleportTo>(BOX, 2, 2, "wf_act_teleport_to");

        // The client's save: the picked furni, the sources it chose and a zero delay.
        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: [fast ? 1 : 0],
                stuffIds: [TARGET],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                playerSources:
                [
                    [playerSource],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        return box;
    }

    private async Task<bool> ExecuteAsync(
        WiredActionTeleportTo box,
        int[] signalUsers,
        int triggerer
    )
    {
        var context = new WiredExecutionContext(_room.Harness.Room)
        {
            Signal = new WiredSelectionSet([], signalUsers.Select(x => (RoomObjectId)x)),
            Selected = new WiredSelectionSet([], [(RoomObjectId)triggerer]),
            CancellationToken = Ct,
        };

        var moved = await box.ExecuteAsync(context, Ct);

        // Past the landing of a teleport that is not fast.
        await Wired.ProcessWiredAsync(FIRED_AT, dormant: false, Ct);

        return moved;
    }
}
