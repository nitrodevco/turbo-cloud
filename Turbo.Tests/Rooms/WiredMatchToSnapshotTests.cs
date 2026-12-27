using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Match furni to position &amp; state" with its four boxes (state, direction, position,
/// altitude) as the editor saves them: the lamp saved at (3,3) facing north is moved and turned
/// by a player, and a click puts it back.
/// </summary>
public sealed class WiredMatchToSnapshotTests
{
    private const int CLICK_ME = 23;
    private const int LAMP = 20;
    private const int REFERENCE = 40;
    private const int TILE_A = 41;
    private const int TILE_B = 42;
    private const int TILE_TYPE = 500;
    private const int OTHER_TYPE = 501;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    [Fact]
    public async Task A_moved_and_turned_furni_goes_back_to_its_saved_tile_and_direction()
    {
        await BuildAsync([0, 1, 1, 0]);
        var lamp = _room.FloorItem(LAMP);

        (
            await Furni.MoveFloorItemAsync(
                ActionContext.CreateForSystem(1),
                lamp,
                _room.Map.ToIdx(6, 1),
                null,
                Rotation.East,
                true,
                Ct
            )
        )
            .Should()
            .BeTrue();

        await ClickAsync();

        (lamp.X, lamp.Y, lamp.Rotation).Should().Be((3, 3, Rotation.North));
    }

    [Fact]
    public async Task It_goes_back_every_time_it_is_moved_away()
    {
        await BuildAsync([0, 0, 1, 0]);
        var lamp = _room.FloorItem(LAMP);

        foreach (var (x, y) in new[] { (6, 1), (1, 6) })
        {
            await Furni.MoveFloorItemAsync(
                ActionContext.CreateForSystem(1),
                lamp,
                _room.Map.ToIdx(x, y),
                null,
                null,
                true,
                Ct
            );

            await ClickAsync();

            (lamp.X, lamp.Y).Should().Be((3, 3));
        }
    }

    [Fact]
    public async Task With_every_box_ticked_a_furni_moved_onto_a_stack_comes_back_down()
    {
        await BuildAsync([1, 1, 1, 1]);
        var lamp = _room.FloorItem(LAMP);
        _room.AddFloorItem(30, 6, 1);

        (
            await Furni.MoveFloorItemAsync(
                ActionContext.CreateForSystem(1),
                lamp,
                _room.Map.ToIdx(6, 1),
                null,
                Rotation.South,
                true,
                Ct
            )
        )
            .Should()
            .BeTrue();
        await lamp.Logic.SetStateAsync(1);
        lamp.Z.ToInt().Should().BeGreaterThan(0);

        await ClickAsync();

        (lamp.X, lamp.Y, lamp.Z, lamp.Rotation, lamp.Logic.GetState())
            .Should()
            .Be((3, 3, Altitude.Zero, Rotation.North, 0));
    }

    [Fact]
    public async Task A_one_furni_snapshot_gives_its_state_to_every_furni_of_its_type_a_selector_picks()
    {
        // Recorded on hhus (WIN63-202610121709, a public wired room): the box snapshots one tile in
        // state 3, takes its furni from a selector, and every tile the selector picks turns to 3 (here the
        // test furni have two states, so the snapshot holds 1).
        // Habbo offers this box triggered, picked, selector and signal furni (allowedFurniSources
        // [[0, 100, 200, 201]] in WiredFurniAction).
        _room.AddFloorItem(REFERENCE, 6, 6, definitionId: TILE_TYPE);
        _room.AddFloorItem(TILE_A, 2, 2, definitionId: TILE_TYPE);
        _room.AddFloorItem(TILE_B, 3, 2, definitionId: TILE_TYPE);
        await _room.FloorItem(REFERENCE).Logic.SetStateAsync(1);

        await BuildWithSelectorAsync([REFERENCE], WiredFurniSourceType.SelectorItems);
        await ClickAsync();

        _room.FloorItem(TILE_A).Logic.GetState().Should().Be(1);
        _room.FloorItem(TILE_B).Logic.GetState().Should().Be(1);
    }

    [Fact]
    public async Task A_selector_furni_of_a_type_nobody_picked_is_left_alone()
    {
        _room.AddFloorItem(REFERENCE, 6, 6, definitionId: TILE_TYPE);
        _room.AddFloorItem(TILE_A, 2, 2, definitionId: TILE_TYPE);
        _room.AddFloorItem(TILE_B, 3, 2, definitionId: OTHER_TYPE);
        await _room.FloorItem(REFERENCE).Logic.SetStateAsync(1);

        await BuildWithSelectorAsync([REFERENCE], WiredFurniSourceType.SelectorItems);
        await ClickAsync();

        _room.FloorItem(TILE_A).Logic.GetState().Should().Be(1);
        _room.FloorItem(TILE_B).Logic.GetState().Should().Be(0);
    }

    [Fact]
    public async Task Two_picks_of_one_type_give_a_selector_furni_one_of_their_states()
    {
        const int REFERENCE_B = 43;

        _room.AddFloorItem(REFERENCE, 6, 6, definitionId: TILE_TYPE, totalStates: 4);
        _room.AddFloorItem(REFERENCE_B, 6, 5, definitionId: TILE_TYPE, totalStates: 4);
        _room.AddFloorItem(TILE_A, 2, 2, definitionId: TILE_TYPE, totalStates: 4);
        _room.AddFloorItem(TILE_B, 3, 2, definitionId: TILE_TYPE, totalStates: 4);
        await _room.FloorItem(REFERENCE).Logic.SetStateAsync(1);
        await _room.FloorItem(REFERENCE_B).Logic.SetStateAsync(2);
        await _room.FloorItem(TILE_A).Logic.SetStateAsync(3);
        await _room.FloorItem(TILE_B).Logic.SetStateAsync(3);

        await BuildWithSelectorAsync([REFERENCE, REFERENCE_B], WiredFurniSourceType.SelectorItems);
        await ClickAsync();

        _room.FloorItem(TILE_A).Logic.GetState().Should().BeOneOf(1, 2);
        _room.FloorItem(TILE_B).Logic.GetState().Should().BeOneOf(1, 2);
    }

    [Fact]
    public async Task Picked_furni_of_one_type_each_go_back_to_their_own_state()
    {
        _room.AddFloorItem(TILE_A, 2, 2, definitionId: TILE_TYPE, totalStates: 4);
        _room.AddFloorItem(TILE_B, 3, 2, definitionId: TILE_TYPE, totalStates: 4);
        await _room.FloorItem(TILE_A).Logic.SetStateAsync(1);
        await _room.FloorItem(TILE_B).Logic.SetStateAsync(2);

        await BuildWithSelectorAsync([TILE_A, TILE_B], WiredFurniSourceType.SelectedItems);
        await _room.FloorItem(TILE_A).Logic.SetStateAsync(3);
        await _room.FloorItem(TILE_B).Logic.SetStateAsync(3);

        // Often enough that a pick taking its twin's entry would show.
        for (var i = 0; i < 8; i++)
        {
            await ClickAsync();

            _room.FloorItem(TILE_A).Logic.GetState().Should().Be(1);
            _room.FloorItem(TILE_B).Logic.GetState().Should().Be(2);
        }
    }

    // The tile's own place is not asked again when only its altitude changes: under a lamp
    // nothing may be stacked on, the placement check refused it and the tile stayed down.
    [Fact]
    public async Task A_tile_under_a_furni_nothing_stacks_on_still_takes_the_saved_altitude()
    {
        const int NON_STACKABLE_LAMP = 44;

        var reference = _room.AddFloorItem(REFERENCE, 6, 6, definitionId: TILE_TYPE);
        var under = _room.AddFloorItem(TILE_A, 2, 2, definitionId: TILE_TYPE);
        var open = _room.AddFloorItem(TILE_B, 3, 2, definitionId: TILE_TYPE);
        (
            await Furni.MoveFloorItemAsync(
                ActionContext.CreateForSystem(1),
                reference,
                _room.Map.ToIdx(6, 6),
                Altitude.FromInt(150),
                null,
                true,
                Ct
            )
        )
            .Should()
            .BeTrue();
        _room.AddFloorItem(NON_STACKABLE_LAMP, 2, 2, canStack: false);

        await BuildWithSelectorAsync(
            [REFERENCE],
            WiredFurniSourceType.SelectorItems,
            intParams: [0, 0, 0, 1]
        );
        await ClickAsync();

        open.Z.Should().Be(Altitude.FromInt(150));
        under.Z.Should().Be(Altitude.FromInt(150));
    }

    // A picked furni taken out of the room kept its entry, so furni of its type still took
    // what it had been saved as.
    [Fact]
    public async Task A_picked_furni_taken_out_of_the_room_no_longer_counts_for_its_type()
    {
        const int REFERENCE_B = 43;

        _room.AddFloorItem(REFERENCE, 6, 6, definitionId: TILE_TYPE, totalStates: 4);
        _room.AddFloorItem(REFERENCE_B, 6, 5, definitionId: TILE_TYPE, totalStates: 4);
        _room.AddFloorItem(TILE_A, 2, 2, definitionId: TILE_TYPE, totalStates: 4);
        await _room.FloorItem(REFERENCE).Logic.SetStateAsync(1);
        await _room.FloorItem(REFERENCE_B).Logic.SetStateAsync(2);

        await BuildWithSelectorAsync([REFERENCE, REFERENCE_B], WiredFurniSourceType.SelectorItems);
        (
            await _room
                .Harness.Module<RoomObjectModule>()
                .RemoveObjectAsync(
                    ActionContext.CreateForSystem(1),
                    _room.FloorItem(REFERENCE_B),
                    Ct
                )
        )
            .Should()
            .BeTrue();

        // Often enough that the removed furni's entry being rolled would show.
        for (var i = 0; i < 8; i++)
        {
            await _room.FloorItem(TILE_A).Logic.SetStateAsync(3);
            await ClickAsync();

            _room.FloorItem(TILE_A).Logic.GetState().Should().Be(1);
        }
    }

    // The waiting run restores what the box held when it was fired, and leaves the new save alone:
    // it dropped the new picks' entries for good.
    [Fact]
    public async Task A_box_saved_while_a_run_waits_keeps_both_snapshots()
    {
        _room.AddFloorItem(TILE_A, 2, 2);
        _room.AddFloorItem(TILE_B, 3, 2);
        _room.Enter(5, 7, 7);
        _room.AddFloorItem(CLICK_ME, 7, 4);
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionMatchToSnapshot>(2, 0, 0, "wf_act_match_to_sshot");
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
        await PickAsync(TILE_A);
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
            },
            Ct
        );
        await RunAsync(1);
        await SetStatesAsync(1);

        await PressAsync();
        await RunAsync(1);
        await PickAsync(TILE_B);
        await SetStatesAsync(0);
        await RunAsync(10);

        States().Should().Be((0, 0), "the run that waited puts the first tile back to 0");

        await PressAsync();
        await RunAsync(10);

        States().Should().Be((0, 1), "the box saved since puts its own tile back to 1");

        async Task PickAsync(int tile) =>
            (
                await _room.SaveAsync<UpdateActionMessage>(
                    2,
                    intParams: [1, 0, 0, 0],
                    stuffIds: [tile],
                    furniSources:
                    [
                        [WiredFurniSourceType.SelectedItems],
                    ],
                    definitionSpecifics: [6]
                )
            )
                .Should()
                .BeTrue();

        Task PressAsync() =>
            _room
                .FloorItem(CLICK_ME)
                .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);

        async Task SetStatesAsync(int second)
        {
            await _room.FloorItem(TILE_A).Logic.SetStateAsync(1);
            await _room.FloorItem(TILE_B).Logic.SetStateAsync(second);
        }

        (int, int) States() =>
            (_room.FloorItem(TILE_A).Logic.GetState(), _room.FloorItem(TILE_B).Logic.GetState());

        async Task RunAsync(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                _now += 500;
                await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
            }
        }
    }

    [Fact]
    public async Task A_wall_item_a_selector_picks_takes_the_state_of_a_picked_one_of_its_type()
    {
        const int WALL_REFERENCE = 50;
        const int WALL_SAME = 51;
        const int WALL_OTHER = 52;
        const int WALL_TYPE = 600;

        _room.Enter(5, 7, 7);
        _room.AddFloorItem(CLICK_ME, 7, 4);
        var reference = _room.AddWallItem(WALL_REFERENCE, WALL_TYPE);
        var same = _room.AddWallItem(WALL_SAME, WALL_TYPE);
        var other = _room.AddWallItem(WALL_OTHER);
        await reference.Logic.SetStateAsync(1);
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredSelectorItemsByType>(3, 0, 0, "wf_slc_furni_bytype");
        _room.AddBox<WiredActionMatchToSnapshot>(2, 0, 0, "wf_act_match_to_sshot");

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
            await _room.SaveAsync<UpdateSelectorMessage>(
                3,
                intParams: [0],
                stuffIds: [-WALL_REFERENCE, -WALL_OTHER],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [false, false]
            )
        )
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [1, 0, 0, 0],
                stuffIds: [-WALL_REFERENCE],
                furniSources:
                [
                    [WiredFurniSourceType.SelectorItems],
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

        await ClickAsync();

        same.Logic.GetState().Should().Be(1);
        other.Logic.GetState().Should().Be(0);
    }

    /// <summary>
    /// A click trigger, an area selector over (2,2)-(3,2) and the box saved for state only with
    /// <paramref name="picks"/> and <paramref name="source"/>.
    /// </summary>
    private async Task BuildWithSelectorAsync(
        int[] picks,
        WiredFurniSourceType source,
        int[]? intParams = null
    )
    {
        _room.Enter(5, 7, 7);
        _room.AddFloorItem(CLICK_ME, 7, 4);
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredSelectorItemsInArea>(3, 0, 0, "wf_slc_furni_area");
        _room.AddBox<WiredActionMatchToSnapshot>(2, 0, 0, "wf_act_match_to_sshot");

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
            await _room.SaveAsync<UpdateSelectorMessage>(
                3,
                intParams: [2, 2, 2, 1],
                definitionSpecifics: [false, false]
            )
        )
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: intParams ?? [1, 0, 0, 0],
                stuffIds: picks,
                furniSources:
                [
                    [source],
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

    // Seen on Habbo (2026-12-14, qlab-ctx13 o and q): one lamp sent two tiles south and the other
    // onto the tile it left; a firing put both back 10 times of 16 and only the second 6 times,
    // whichever of the two the box had picked first.
    [Fact]
    public async Task Furni_go_back_in_a_random_order_so_one_in_anothers_way_may_block_it()
    {
        const int FIRST = 50;
        const int SECOND = 51;

        _room.Enter(5, 7, 7);
        _room.AddFloorItem(CLICK_ME, 7, 4);
        _room.AddFloorItem(FIRST, 3, 2, canWalk: false, canStack: false);
        _room.AddFloorItem(SECOND, 3, 4, canWalk: false, canStack: false);
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionMatchToSnapshot>(2, 0, 0, "wf_act_match_to_sshot");
        (await _room.SaveAsync<UpdateTriggerMessage>(1, stuffIds: [CLICK_ME])).Should().BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [0, 0, 1, 0],
                stuffIds: [FIRST, SECOND],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        await TickAsync(1);

        var (first, second) = (_room.FloorItem(FIRST), _room.FloorItem(SECOND));
        var outcomes = new HashSet<bool>();

        for (var i = 0; i < 60 && outcomes.Count < 2; i++)
        {
            await MoveAsync(second, 3, 6);
            await MoveAsync(first, 3, 4);
            await ClickAsync();

            (first.X, first.Y).Should().Be((3, 2));
            outcomes.Add((second.X, second.Y) == (3, 4));

            await ClickAsync();

            (second.X, second.Y).Should().Be((3, 4));
        }

        outcomes.Should().BeEquivalentTo([true, false]);
    }

    private async Task MoveAsync(
        Turbo.Primitives.Rooms.Object.Furniture.Floor.IRoomFloorItem item,
        int x,
        int y
    ) =>
        (
            await Furni.MoveFloorItemAsync(
                ActionContext.CreateForSystem(1),
                item,
                _room.Map.ToIdx(x, y),
                null,
                null,
                true,
                Ct
            )
        )
            .Should()
            .BeTrue();

    private async Task BuildAsync(int[] intParams)
    {
        _room.Enter(5, 7, 7);
        _room.AddFloorItem(CLICK_ME, 7, 4);
        _room.AddFloorItem(LAMP, 3, 3);
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionMatchToSnapshot>(2, 0, 0, "wf_act_match_to_sshot");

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
                intParams: intParams,
                stuffIds: [LAMP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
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
        await TickAsync(4);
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
