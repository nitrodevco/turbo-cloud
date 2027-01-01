using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Freeze user" paints the effect its editor names for the chosen option
/// (<c>wiredfurni.params.freeze.effect.0</c> to <c>.4</c>: <c>${fx_218}</c>, <c>${fx_12}</c>,
/// <c>${fx_11}</c>, <c>${fx_53}</c>, <c>${fx_163}</c>). A user clicks a furni and is frozen.
/// </summary>
public sealed class WiredFreezeEffectTests
{
    private const int CLICK_ME = 23;
    private const int THAW_ME = 24;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    private RoomGameSystem Game => _room.Harness.Module<RoomGameSystem>();

    public WiredFreezeEffectTests()
    {
        _room.Enter(5, 1, 1);
        _room.AddFloorItem(CLICK_ME, 7, 4);
        _room.AddFloorItem(THAW_ME, 7, 6);
    }

    [Theory]
    [InlineData(0, 218)]
    [InlineData(1, 12)]
    [InlineData(2, 11)]
    [InlineData(3, 53)]
    [InlineData(4, 163)]
    public async Task The_frozen_user_wears_the_effect_of_the_chosen_option(int option, int effect)
    {
        await BuildAsync(option);

        await ClickAsync();
        await TickAsync(4);

        _room.Avatars[5].EffectId.Should().Be(effect);
    }

    // LAB-W3 wlab9 action.32.R1b (official client capture 2026-10-25,
    // explore/wlab9-full-20261025-025051.jsonl): Hutch. wore the game effect 223, Freeze sent
    // AvatarEffect 218 and Unfreeze AvatarEffect 223, which stayed (1/1); with nothing worn,
    // Unfreeze sends 0 (action.31.R7, action.32.R3, action.32.B3, 2026-10-24).
    //
    // A wired effect is under the freeze's and is shown again after it (official client capture
    // 2026-12-23). A pool's is not put on again: in one that showed 29 over the 233 the user kept,
    // Freeze sent 218 and Unfreeze 233 (2026-12-24).
    [Theory]
    [InlineData(223, 0, 0, 218, 223)]
    [InlineData(0, 0, 0, 218, 0)]
    [InlineData(0, 0, 5, 218, 5)]
    [InlineData(223, 0, 5, 218, 5)]
    [InlineData(233, 29, 0, 218, 233)]
    public async Task Unfreeze_puts_back_the_effect_kept_under_the_freeze(
        int worn,
        int pool,
        int wired,
        params int[] shown
    )
    {
        await BuildAsync(0);
        _room.AddBox<WiredTriggerClickFurni>(3, 1, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionUnfreezeUser>(4, 1, 0, "wf_act_unfreeze");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                3,
                stuffIds: [THAW_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                4,
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        await RebuildAsync(1, 0);
        _room.Avatars[5].SetEffect(worn);
        if (pool > 0)
            _room.Avatars[5].SetEffect(pool, AvatarEffectSource.Water);
        _room.Avatars[5].SetWiredEffect(wired);

        await ClickAsync(CLICK_ME);
        await TickAsync(4);
        await ClickAsync(THAW_ME);
        await TickAsync(4);

        _room.Avatars[5].IsFrozen.Should().BeFalse();
        _room.Avatars[5].EffectId.Should().Be(worn);
        _room
            .Harness.Fakes.SentToRoom<AvatarEffectMessageComposer>()
            .Select(x => x.EffectId)
            .Should()
            .Equal(shown);
    }

    // Official client capture 2026-12-27 (lab ctx71 f, 4/4): a walking user ends on the tile they
    // were stepping onto, and the cycle that shows them standing there brings the effect.
    [Fact]
    public async Task A_walking_user_is_frozen_on_the_tile_they_step_onto()
    {
        var user = _room.Avatars[5];
        await BuildAsync(0);
        (await _room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(user, 6, 1, Ct))
            .Should()
            .BeTrue();
        await CycleAsync(1);
        user.NextTileId.Should().Be(_room.Map.ToIdx(2, 1));

        await ClickAsync();
        await CycleAsync(6);

        (user.X, user.Y).Should().Be((2, 1));
        user.IsWalking.Should().BeFalse();
        user.IsFrozen.Should().BeTrue();
        user.EffectId.Should().Be(218);

        async Task CycleAsync(int cycles)
        {
            for (var i = 0; i < cycles; i++)
            {
                await TickAsync(1);
                await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            }
        }
    }

    private async Task BuildAsync(int option)
    {
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionFreezeUser>(2, 0, 0, "wf_act_freeze");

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
        (
            await _room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [option, 0],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        await RebuildAsync(0, 0);
    }

    private async Task RebuildAsync(int x, int y)
    {
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(x, y)],
            },
            Ct
        );

        await TickAsync(1);
    }

    private Task ClickAsync(int item = CLICK_ME) =>
        _room
            .FloorItem(item)
            .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);

    private async Task TickAsync(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
