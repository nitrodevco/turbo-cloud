using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A player is shown ten Show Message bubbles in five seconds and forty in thirty, whispered or
/// for everyone; the rest are dropped (official client capture 2026-12-25, qlab-ctx43: ten boxes in
/// a stack, clicked 41 times).
/// </summary>
public sealed class WiredMessageLimitTests
{
    private const int CLICK_ME = 30;
    private const int TRIGGER = 1;
    private const int BOXES = 10;
    private const int USER = 5;
    private const int OTHER_USER = 6;

    private readonly WiredRoom _room = new(10, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    public WiredMessageLimitTests()
    {
        _room.Enter(USER, 5, 5);
        _room.Enter(OTHER_USER, 6, 5);
        _room.AddFloorItem(CLICK_ME, 9, 9);
    }

    [Theory]
    [InlineData(WiredChatVisibilityType.SelectedUsersOnly)]
    [InlineData(WiredChatVisibilityType.Everyone)]
    public async Task Ten_reach_a_player_in_five_seconds_and_forty_in_thirty(
        WiredChatVisibilityType visibility
    )
    {
        await BuildAsync(visibility);

        var reached = new List<int>();

        // A click a second, as recorded: 10 with the first, then with the first five seconds on.
        for (var second = 0; second < 36; second++)
            reached.Add(await ClickAsync(USER));

        reached
            .Select((count, second) => (count, second))
            .Where(x => x.count > 0)
            .Should()
            .Equal((10, 0), (10, 5), (10, 10), (10, 15), (10, 30), (10, 35));
    }

    [Fact]
    public async Task Another_player_is_told_what_one_past_the_limit_is_not()
    {
        await BuildAsync(WiredChatVisibilityType.SelectedUsersOnly);

        (await ClickAsync(USER)).Should().Be(BOXES);
        (await ClickAsync(USER)).Should().Be(0);
        (await ClickAsync(OTHER_USER)).Should().Be(BOXES);
    }

    private async Task BuildAsync(WiredChatVisibilityType visibility)
    {
        _room.AddBox<WiredTriggerClickFurni>(TRIGGER, 0, 0, "wf_trg_click_furni");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                TRIGGER,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        for (var box = TRIGGER + 1; box <= TRIGGER + BOXES; box++)
        {
            _room.AddBox<WiredActionShowMessage>(box, 0, 0, "wf_act_show_message");
            (
                await _room.SaveAsync<UpdateActionMessage>(
                    box,
                    intParams: [(int)visibility, 34, -1],
                    stringParam: "told",
                    playerSources:
                    [
                        [WiredPlayerSourceType.TriggeredUser],
                    ],
                    definitionSpecifics: [0]
                )
            )
                .Should()
                .BeTrue();
        }

        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
            },
            Ct
        );
    }

    /// <summary>A click by a user and the second after it; how many bubbles came of it.</summary>
    private async Task<int> ClickAsync(int user)
    {
        var before = Told();

        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(
                ActionContext.CreateForPlayer(_room.Avatars[user].PlayerId, (RoomId)1),
                0,
                Ct
            );

        for (var at = 0; at < 1_000; at += 50)
        {
            _room.Harness.Clock.AdvanceMs(50);
            await Wired.ProcessWiredAsync(_room.Harness.NowMs(), dormant: false, Ct);
        }

        return Told() - before;
    }

    private int Told() =>
        _room.Harness.Fakes.Sent<ChatMessageComposer>().Count(x => x.Text == "told");
}
