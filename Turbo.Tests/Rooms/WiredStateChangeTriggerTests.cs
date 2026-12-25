using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Furni state changes" with its two options (<c>wiredfurni.params.state_trigger.0</c> / <c>.1</c>):
/// every change, or only a change to the state the furni had when the box was saved. The picked
/// lamp is in state 0 when the box is saved.
/// </summary>
public sealed class WiredStateChangeTriggerTests
{
    private const int LAMP = 20;
    private const int WALL_LAMP = 21;
    private const int TILE_TYPE = 500;
    private const int OTHER_TYPE = 501;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, 1, true)]
    [InlineData(false, 0, true)]
    [InlineData(true, 1, false)]
    [InlineData(true, 0, true)]
    public async Task The_trigger_matches_a_change_to(
        bool currentStateOnly,
        int newState,
        bool fires
    )
    {
        var lamp = _room.AddFloorItem(LAMP, 3, 3);
        var trigger = _room.AddBox<WiredTriggerItemStateUpdated>(1, 0, 0, "wf_trg_stuff_state");

        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                1,
                intParams: [currentStateOnly ? 1 : 0],
                stuffIds: [LAMP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        // A change away from the saved state first, so a change "to 0" is a real change.
        await lamp.Logic.SetStateAsync(1, false);
        await lamp.Logic.SetStateAsync(newState, false);

        var matched = await trigger.MatchesEventAsync(
            new RoomItemStateChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                ObjectId = LAMP,
            },
            Ct
        );

        matched.Should().Be(fires);
    }

    // The box lets a wall furni be picked and kept a floor snapshot only, so "for the current
    // state", the box's default, never fired for one.
    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public async Task A_picked_wall_furni_is_compared_with_the_state_it_was_saved_in(
        int newState,
        bool fires
    )
    {
        var lamp = _room.AddWallItem(WALL_LAMP);
        var trigger = _room.AddBox<WiredTriggerItemStateUpdated>(1, 0, 0, "wf_trg_stuff_state");

        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                1,
                intParams: [1],
                stuffIds: [-WALL_LAMP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        await lamp.Logic.SetStateAsync(1, false);
        await lamp.Logic.SetStateAsync(newState, false);

        var matched = await trigger.MatchesEventAsync(
            new RoomItemStateChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                ObjectId = WALL_LAMP,
            },
            Ct
        );

        matched.Should().Be(fires);
    }

    // "For the current state" looked the changed furni up by id, so with the selector as source
    // a furni the box had not picked never fired it.
    [Theory]
    [InlineData(TILE_TYPE, 1, true)]
    [InlineData(TILE_TYPE, 2, false)]
    [InlineData(OTHER_TYPE, 1, false)]
    public async Task A_selector_furni_is_compared_with_the_state_of_a_picked_furni_of_its_type(
        int definitionId,
        int newState,
        bool fires
    )
    {
        const int TILE = 22;

        var lamp = _room.AddFloorItem(LAMP, 3, 3, definitionId: TILE_TYPE, totalStates: 4);
        var tile = _room.AddFloorItem(TILE, 4, 4, definitionId: definitionId, totalStates: 4);
        await lamp.Logic.SetStateAsync(1, false);
        var trigger = _room.AddBox<WiredTriggerItemStateUpdated>(1, 0, 0, "wf_trg_stuff_state");

        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                1,
                intParams: [1],
                stuffIds: [LAMP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectorItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        await tile.Logic.SetStateAsync(newState, false);

        var matched = await trigger.MatchesEventAsync(
            new RoomItemStateChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                ObjectId = TILE,
            },
            Ct
        );

        matched.Should().Be(fires);
    }

    // A chest's contents, lock and settings are its stuff data beside its state. The trigger fired
    // as the chest opened and closed, and not on a deposit, a withdrawal or an unlock (official
    // client capture 2026-12-25, qlab-ctx54). Ours fired on all of them.
    [Fact]
    public async Task A_chests_state_changes_as_it_opens_and_closes_and_not_with_its_contents_or_lock()
    {
        const int CHEST = 23;
        var heard = new StatesHeard(_room, CHEST);
        using var registration = _room.Harness.EventListeners.Register([heard]);
        var chest = (FurnitureWiredChestLogic)
            _room
                .AddFloorItem(CHEST, 5, 5, "wired_chest_furni", createLogic: (factory, ctx) =>
                    new FurnitureWiredFurniChestLogic(factory, ctx)
                )
                .Logic;
        var map = (IMapStuffData)chest.StuffData;
        _room.Harness.Fakes.Handlers[nameof(IWiredChestGrain.WithdrawAsync)] = _ =>
            Task.FromResult(
                new WiredChestMoveResultSnapshot
                {
                    Failure = null,
                    TransactionId = 1,
                    Coins = 0,
                    Items = [],
                    Summary = WiredChestSummarySnapshot.Empty with { ItemCount = 3 },
                }
            );

        await chest.GiveAsync(
            1,
            "a1",
            1,
            null,
            WiredChestIterationMode.FirstInFirstOut,
            WiredTransactionType.Manual,
            string.Empty,
            earningsCategory: null,
            fromHold: false,
            Ct
        );
        await chest.SetLockedAsync(true);

        map.Data[WiredChestData.CONTENTS_COUNT].Should().Be("3");
        chest.IsLocked.Should().BeTrue();
        heard.States.Should().BeEmpty();

        await chest.SetStateAsync(WiredChestData.OPEN_STATE);
        await chest.SetStateAsync(WiredChestData.CLOSED_STATE);

        heard.States.Should().Equal(WiredChestData.OPEN_STATE, WiredChestData.CLOSED_STATE);
    }

    private sealed class StatesHeard(WiredRoom room, int itemId) : IRoomEventListener
    {
        public List<int> States { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            if (evt is RoomItemStateChangedEvent changed && changed.ObjectId == itemId)
                States.Add(room.FloorItem(itemId).Logic.GetState());

            return Task.CompletedTask;
        }
    }
}
