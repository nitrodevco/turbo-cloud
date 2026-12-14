using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The execution limit add-on, set to 1 execution per 10 pulses (5 s), on a fresh stack: a click
/// teleports the clicker onto a furni. Measured on the official server (confidential capture,
/// addon.5.R4): the first activation runs, the next one inside the window is blocked, and one
/// after the window runs again.
/// </summary>
public sealed class WiredExecutionLimitAddonTests
{
    private const int CLICK_ME = 20;
    private const int TARGET = 21;
    private const int OWNER = 106;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    public WiredExecutionLimitAddonTests()
    {
        _room.AddFloorItem(CLICK_ME, 7, 4);
        _room.AddFloorItem(TARGET, 5, 5);
        _room.Enter(5, 1, 1);
    }

    [Fact]
    public async Task Addon5R4_OneExecutionPerWindow_BlocksTheSecondClickUntilTheWindowEnds()
    {
        await BuildAsync(executions: 1, windowPulses: 10);

        await ClickAsync();
        _room.Positions().Should().Equal("5@5,5");

        await ReturnUserAsync();
        await ClickAsync();
        // The second click is inside the 5 s window.
        _room.Positions().Should().Equal("5@1,1");

        _room.Clock.AdvanceMs(5_000);
        await ClickAsync();
        _room.Positions().Should().Equal("5@5,5");
    }

    // Stack lab ctx3 (official client capture 2026-12-14), 1 execution per pulse and six clicks
    // 300 ms apart: ran, dropped, ran, ran, dropped, ran. Two that ran were 314 ms apart, so a
    // window does not start with the first firing: the windows lie on the room's clock.
    [Fact]
    public async Task The_windows_lie_on_the_rooms_clock_and_do_not_start_with_the_first_firing()
    {
        await BuildAsync(executions: 1, windowPulses: 1);

        // 100 ms into a half-second window.
        _room.Clock.AdvanceMs(500 - _room.Harness.NowMs() % 500 + 100);

        var ran = new List<bool>();

        for (var click = 0; click < 6; click++)
        {
            await ReturnUserAsync();
            await ClickAsync();
            ran.Add(_room.Positions().SequenceEqual(["5@5,5"]));
            _room.Clock.AdvanceMs(300);
        }

        ran.Should().Equal(true, false, true, true, false, true);
    }

    // An event the trigger turns down is no execution: Says Keyword for the owner only heard a
    // visitor say it first, and that used up the one execution the window allowed, so the
    // owner's own word did nothing (inferred: the limit counts executions, and none was made).
    [Fact]
    [Trait("evidence", "inferred")]
    public async Task An_event_the_trigger_turns_down_spends_no_execution()
    {
        _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
        {
            OwnerId = (PlayerId)OWNER,
        };
        _room.Enter(6, 2, 1, playerId: OWNER);
        _room.AddBox<WiredTriggerHabboSaysKeyword>(1, 0, 0, "wf_trg_says_something");
        (await _room.SaveAsync<UpdateTriggerMessage>(1, intParams: [1, 0, 0], stringParam: "go"))
            .Should()
            .BeTrue();
        await BuildRestAsync(executions: 1, windowPulses: 10);

        await SaysAsync(objectId: 5, playerId: 105);
        await SaysAsync(objectId: 6, playerId: OWNER);

        _room.Positions().Should().Equal("5@1,1", "6@5,5");
    }

    private async Task SaysAsync(int objectId, int playerId)
    {
        await Wired.OnRoomEventAsync(
            new PlayerChatEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForPlayer((PlayerId)playerId, (RoomId)1),
                PlayerId = (PlayerId)playerId,
                ObjectId = objectId,
                ChatType = RoomChatType.Chat,
                StyleId = 0,
                TrackingId = 0,
                Gesture = default,
                Text = "go",
            },
            Ct
        );
        await TickAsync(3);
    }

    private async Task BuildAsync(int executions, int windowPulses)
    {
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");

        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                1,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        await BuildRestAsync(executions, windowPulses);
    }

    /// <summary>The limit and a teleport of the triggering user onto the target, under the trigger on 0,0.</summary>
    private async Task BuildRestAsync(int executions, int windowPulses)
    {
        _room.AddBox<WiredAddonExecutionLimit>(2, 0, 0, "wf_xtra_execution_limit");
        _room.AddBox<WiredActionTeleportTo>(3, 0, 0, "wf_act_teleport_to");

        (await _room.SaveAsync<UpdateAddonMessage>(2, intParams: [executions, windowPulses]))
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                3,
                intParams: [1],
                stuffIds: [TARGET],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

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

    private async Task ClickAsync()
    {
        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);
        await TickAsync(3);
    }

    private Task ReturnUserAsync() =>
        _room
            .Harness.Module<RoomAvatarModule>()
            .RelocateAvatarAsync(_room.Avatars[5], _room.Map.ToIdx(1, 1), Ct);

    // The ticks move only the wired system's clock; the add-on reads the room's, so a click and
    // its ticks take no room time.
    private async Task TickAsync(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
