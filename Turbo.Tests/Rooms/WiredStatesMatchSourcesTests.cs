using FluentAssertions;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// States Match compares the furni of its source with the box's snapshot (official client
/// capture of the box's sources, [0,100,200,201] default 100): all picked furni by default, or
/// only the triggering, selector or signal furni among them. Lamp 30 stands as saved, lamp 31
/// was saved one tile further.
/// </summary>
public sealed class WiredStatesMatchSourcesTests
{
    private readonly WiredRoom _room = new(8, 8);

    [Theory]
    [InlineData(WiredFurniSourceType.SelectedItems, false)]
    [InlineData(WiredFurniSourceType.TriggeredItem, true)]
    public async Task Only_the_source_furni_are_compared(WiredFurniSourceType source, bool passes)
    {
        _room.AddFloorItem(30, 3, 3);
        _room.AddFloorItem(31, 4, 4);

        var condition = _room.AddBox<WiredConditionItemMatches>(1, 0, 0, "wf_cnd_match_snapshot");

        // Position only.
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                1,
                intParams: [0, 0, 1, 0],
                stuffIds: [30, 31],
                furniSources:
                [
                    [source],
                ]
            )
        )
            .Should()
            .BeTrue();

        _room
            .FloorItem(1)
            .ExtraData.UpdateSection(
                WiredFurniSnapshotEntry.SECTION,
                new Dictionary<int, WiredFurniSnapshotEntry>
                {
                    [30] = new(0, 0, 3, 3, 0),
                    [31] = new(0, 0, 5, 4, 0),
                }
            );

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
            Selected = new WiredSelectionSet { SelectedFurniIds = { 30 } },
        };

        condition.Evaluate(ctx).Should().Be(passes);
    }

    // A wall furni could be picked and no snapshot of it was kept, so the condition held whatever
    // became of it.
    [Fact]
    public async Task A_picked_wall_furni_is_compared_with_how_it_was_saved()
    {
        var lamp = _room.AddWallItem(40);
        var condition = _room.AddBox<WiredConditionItemMatches>(1, 0, 0, "wf_cnd_match_snapshot");

        // State only.
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                1,
                intParams: [1, 0, 0, 0],
                stuffIds: [-40],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
        };

        condition.Evaluate(ctx).Should().BeTrue("the lamp is as it was saved");

        await lamp.Logic.SetStateAsync(1, false);

        condition.Evaluate(ctx).Should().BeFalse("the lamp was switched since");
    }

    // A furni the selector hands over that the box did not pick was never compared, so "all
    // match" held whatever state it was in.
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(0, false)]
    public async Task A_selector_furni_is_compared_with_the_picked_furni_of_its_type(
        int state,
        bool passes
    )
    {
        const int TILE_TYPE = 500;

        var first = _room.AddFloorItem(30, 3, 3, definitionId: TILE_TYPE, totalStates: 4);
        var second = _room.AddFloorItem(31, 4, 4, definitionId: TILE_TYPE, totalStates: 4);
        var tile = _room.AddFloorItem(32, 5, 5, definitionId: TILE_TYPE, totalStates: 4);
        var stranger = _room.AddFloorItem(33, 6, 6, totalStates: 4);
        await first.Logic.SetStateAsync(1, false);
        await second.Logic.SetStateAsync(2, false);
        await tile.Logic.SetStateAsync(state, false);
        await stranger.Logic.SetStateAsync(3, false);

        var condition = _room.AddBox<WiredConditionItemMatches>(1, 0, 0, "wf_cnd_match_snapshot");

        // State only, all must match.
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                1,
                intParams: [1, 0, 0, 0],
                stuffIds: [30, 31],
                furniSources:
                [
                    [WiredFurniSourceType.SelectorItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
            SelectorPool = new WiredSelectionSet { SelectedFurniIds = { 32, 33 } },
        };

        condition.Evaluate(ctx).Should().Be(passes);
    }

    // A picked furni that left the room was still held to its entry and never matched, so the
    // condition failed for good; it has left the picks and is no longer asked.
    [Fact]
    public async Task A_picked_furni_taken_out_of_the_room_is_no_longer_compared()
    {
        _room.AddFloorItem(30, 3, 3);
        var gone = _room.AddFloorItem(31, 4, 4);

        var condition = _room.AddBox<WiredConditionItemMatches>(1, 0, 0, "wf_cnd_match_snapshot");

        // Position only, all must match.
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                1,
                intParams: [0, 0, 1, 0],
                stuffIds: [30, 31],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        (
            await _room
                .Harness.Module<Turbo.Rooms.Grains.Modules.RoomObjectModule>()
                .RemoveObjectAsync(
                    Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                    gone,
                    TestContext.Current.CancellationToken
                )
        )
            .Should()
            .BeTrue();

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
        };

        condition.Evaluate(ctx).Should().BeTrue();
    }
}
