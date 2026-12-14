using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// User Performs Action on the actions that are a posture or sleep, as Habbo fired a lone box
/// set to each while one user went through the same steps (official client capture 2026-12-14,
/// room WIRED TEST, 1/1 each): Sit on sitting down on the floor or a chair, Stand whenever a
/// sit or a lay ended, Lay on lying down in a bed, Idle on falling asleep, Awake on waking up;
/// nothing for a button asking for the posture already held, for stand on a chair or sit in a
/// bed (Habbo changed nothing), or for a second request to sleep. Ours fired Sit and Stand from
/// the buttons only, every time they were pressed, Idle on every request and never Awake or Lay.
/// </summary>
public sealed class WiredPerformsActionPostureTests
{
    private const int USER = 1;
    private const int BOX = 10;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private readonly RoomPlayerAvatar _user;
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    private ActionContext User => _room.ContextFor(USER);

    public WiredPerformsActionPostureTests()
    {
        _room.AddFloorItem(20, 4, 4, canWalk: false, canSit: true);
        _room.AddFloorItem(21, 6, 4, canWalk: false, canLay: true);
        _user = _room.Enter(USER, 2, 2);
    }

    [Theory]
    [InlineData(WiredAvatarActionType.Sit, new[] { "sit button", "onto the chair" })]
    [InlineData(
        WiredAvatarActionType.Stand,
        new[] { "stand button", "off the chair", "off the bed" }
    )]
    [InlineData(WiredAvatarActionType.Lay, new[] { "into the bed" })]
    [InlineData(WiredAvatarActionType.Sleep, new[] { "sleep" })]
    [InlineData(WiredAvatarActionType.Awake, new[] { "wave" })]
    public async Task The_box_fires_on_the_steps_habbo_fired_it_on(
        WiredAvatarActionType action,
        string[] fired
    )
    {
        var trigger = _room.AddBox<WiredTriggerHabboPerformsAction>(
            BOX,
            0,
            0,
            "wf_trg_user_performs_action"
        );
        (await _room.SaveAsync<UpdateTriggerMessage>(BOX, intParams: [(int)action]))
            .Should()
            .BeTrue();
        await StartAsync();

        var steps = new (string Name, Func<Task> Run)[]
        {
            ("sit button", () => PostureAsync(AvatarPostureType.Sit)),
            ("sit button again", () => PostureAsync(AvatarPostureType.Sit)),
            ("stand button", () => PostureAsync(AvatarPostureType.Stand)),
            ("stand button again", () => PostureAsync(AvatarPostureType.Stand)),
            ("onto the chair", () => WalkToAsync(4, 4)),
            ("stand button on the chair", () => PostureAsync(AvatarPostureType.Stand)),
            ("off the chair", () => WalkToAsync(4, 5)),
            ("into the bed", () => WalkToAsync(6, 4)),
            ("sit button in the bed", () => PostureAsync(AvatarPostureType.Sit)),
            ("off the bed", () => WalkToAsync(6, 5)),
            ("sleep", () => ExpressAsync(AvatarExpressionType.Idle)),
            ("sleep again", () => ExpressAsync(AvatarExpressionType.Idle)),
            ("wave", () => ExpressAsync(AvatarExpressionType.Wave)),
        };
        var firedOn = new List<string>();

        foreach (var (name, run) in steps)
        {
            var before = trigger.GetState();

            await run();
            await TickAsync(2);

            if (trigger.GetState() != before)
                firedOn.Add(name);
        }

        firedOn.Should().Equal(fired);
    }

    private async Task PostureAsync(AvatarPostureType posture) =>
        await _room.Harness.Room.SetAvatarPostureAsync(User, posture, Ct);

    private async Task ExpressAsync(AvatarExpressionType expression) =>
        await _room.Harness.Room.SetAvatarExpressionAsync(User, expression, Ct);

    private async Task WalkToAsync(int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(User, x, y, Ct)).Should().BeTrue();

        for (var tick = 0; tick < 30 && (_user.IsWalking || _user.NeedsInvoke); tick++)
        {
            _now += 1_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }

        (_user.X, _user.Y).Should().Be((x, y));
    }

    private async Task StartAsync()
    {
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
            },
            Ct
        );
        await TickAsync(1);
    }

    private async Task TickAsync(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
