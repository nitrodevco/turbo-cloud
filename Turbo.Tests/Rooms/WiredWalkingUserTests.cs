using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Wired.Variables.User;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What wired does to a user in the middle of a step, as Habbo answered it (official client capture
/// 2026-12-27, <c>scripts/wired-stack-lab</c> ctx79 to ctx87): Carry Users, a furni raised under
/// them, a write to their <c>@position</c>, Move/Rotate User, and the selectors that go by a tile.
/// Move User To Furni has <see cref="WiredMoveUserToFurniTests"/>. Unless a test says otherwise the
/// user walks row 5 to (26,5) and the box fires on the step from (10,5) to (11,5), so 15 steps are
/// left after it and a way of up to 16 is "closer". Ours stood them where they were moved, slid the
/// carried ones and took them to be on the tile they came from.
/// </summary>
public sealed class WiredWalkingUserTests
{
    private const int FURNI = 24;
    private const string POSITION_X = "-230";
    private const string POSITION_Y = "-231";
    private const string POSITION = "-234";

    private readonly WiredWalkingUser _walker = new();

    public WiredWalkingUserTests()
    {
        var room = _walker.Room.Harness.Room;
        IWiredVariable[] variables =
        [
            new UserPositionXVariable(room),
            new UserPositionYVariable(room),
            new UserPositionVariable(room),
        ];

        foreach (var variable in variables)
            room.WiredSystem.VariablesById()[variable.GetVarSnapshot().VariableId] = variable;
    }

    // The furni is on (11,5), the tile being stepped onto.
    [Theory]
    [InlineData(0, 2, "11,7>12,6", 26, 5)]
    [InlineData(2, 0, "13,5>14,5", 26, 5)]
    [InlineData(-1, 0, "10,5>11,5", 26, 5)]
    // Further than "closer", but not after one more step: ways of 17 and 17.5.
    [InlineData(-2, 0, "9,5>10,5", 26, 5)]
    [InlineData(0, 5, "11,10>12,9", 26, 5)]
    [InlineData(-2, 1, "9,6>10,5", 26, 5)]
    // Further after that step as well, ways of 18 and 19: the walk ends with it.
    [InlineData(-3, 0, "8,5>9,5", 9, 5)]
    [InlineData(-4, 0, "7,5>8,5", 8, 5)]
    [InlineData(0, 6, "11,11>12,10", 12, 10)]
    [InlineData(-2, 2, "9,7>10,6", 10, 6)]
    public async Task A_user_stepping_onto_a_moved_furni_is_carried_and_walks_on(
        int dx,
        int dy,
        string next,
        int endX,
        int endY
    )
    {
        _walker.Room.AddFloorItem(FURNI, 11, 5);
        await BuildMoveAsync(dx, dy, WiredCarryUserType.StandingOnFurni);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>{11 + dx},{5 + dy} {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be(next);
        await _walker.ShouldEndUpAsync((endX, endY));
    }

    [Fact]
    public async Task On_the_last_step_a_carried_user_ends_the_walk_where_they_are_carried()
    {
        _walker.Room.AddFloorItem(FURNI, 11, 5);
        await BuildMoveAsync(0, 2, WiredCarryUserType.StandingOnFurni);
        await _walker.WalkToStepAsync(goal: (11, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>11,7 {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be("11,7");
        await _walker.ShouldEndUpAsync((11, 7));
    }

    // The furni they step off, and a furni moved without the add-on.
    [Theory]
    [InlineData(10, WiredCarryUserType.StandingOnFurni)]
    [InlineData(11, null)]
    public async Task A_user_not_on_the_moved_furni_or_not_carried_walks_on(
        int furniX,
        WiredCarryUserType? carry
    )
    {
        _walker.Room.AddFloorItem(FURNI, furniX, 5);
        await BuildMoveAsync(0, 2, carry);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Room.FloorItem(FURNI).Y.Should().Be(7);
        _walker.Moves().Should().BeEmpty();
        (await _walker.NextUpdateAsync()).Should().Be("11,5>12,5");
        await _walker.ShouldEndUpAsync((26, 5));
    }

    // A 3x3 field on (10,11), crossed along row 12: both tiles of the step are on it.
    [Fact]
    public async Task A_user_between_two_tiles_of_a_furni_is_carried_from_the_one_they_step_onto()
    {
        _walker.Room.AddFloorItem(FURNI, 10, 11, width: 3, length: 3);
        await BuildMoveAsync(0, 3, WiredCarryUserType.StandingOnFurni);
        await _walker.WalkToStepAsync(goal: (8, 12), onto: (8, 12));
        await _walker.ShouldEndUpAsync((8, 12));
        await _walker.WalkToStepAsync(goal: (26, 12), onto: (11, 12));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,12>11,15 {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be("11,15>12,14");
        await _walker.ShouldEndUpAsync((26, 12));
    }

    // ctx84. A test furni is one tile high, so set to 0.50 its top is at 1.50.
    [Fact]
    public async Task A_furni_raised_under_a_user_stepping_onto_it_takes_the_step_with_it()
    {
        _walker.Room.AddFloorItem(FURNI, 11, 5);
        _walker.Room.AddBox<WiredActionSetAltitude>(2, 0, 0, "wf_act_set_altitude");
        (
            await _walker.Room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [50, (int)WiredOperatorType.Set],
                stuffIds: [FURNI],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        await _walker.StartAsync();
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>11,5 {SlideAvatarMoveType.Move}");
        ((double)_walker.User.Z).Should().Be(1.5);
        (await _walker.NextUpdateAsync()).Should().Be("11,5>12,5");
        await _walker.ShouldEndUpAsync((26, 5));
    }

    [Theory]
    // The part not written, and the one added to, are those of the tile being stepped onto.
    [InlineData(POSITION_Y, WiredVariableOperationType.Set, 7, 11, 7, "11,7>12,6")]
    [InlineData(POSITION_Y, WiredVariableOperationType.Add, 2, 11, 7, "11,7>12,6")]
    [InlineData(POSITION_X, WiredVariableOperationType.Set, 18, 18, 5, "18,5>19,5")]
    [InlineData(POSITION_X, WiredVariableOperationType.Add, 4, 15, 5, "15,5>16,5")]
    [InlineData(POSITION_X, WiredVariableOperationType.Set, 10, 10, 5, "10,5>11,5")]
    [InlineData(POSITION, WiredVariableOperationType.Set, (12 << 8) | 9, 12, 9, "12,9>13,8")]
    // Not closer: the walk ends there.
    [InlineData(POSITION, WiredVariableOperationType.Set, (9 << 8) | 5, 9, 5, "9,5")]
    [InlineData(POSITION, WiredVariableOperationType.Set, (8 << 8) | 8, 8, 8, "8,8")]
    [InlineData(POSITION, WiredVariableOperationType.Set, (10 << 8) | 12, 10, 12, "10,12")]
    public async Task A_position_written_while_the_user_walks_moves_them_as_a_walk(
        string variable,
        WiredVariableOperationType operation,
        int value,
        int x,
        int y,
        string next
    )
    {
        await BuildWriteAsync(variable, operation, value);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>{x},{y} {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be(next);
        await _walker.ShouldEndUpAsync(next.Contains('>') ? (26, 5) : (x, y));
    }

    [Fact]
    public async Task The_tile_being_stepped_onto_written_as_the_position_moves_nobody()
    {
        await BuildWriteAsync(POSITION_X, WiredVariableOperationType.Set, 11);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().BeEmpty();
        (await _walker.NextUpdateAsync()).Should().Be("11,5>12,5");
        await _walker.ShouldEndUpAsync((26, 5));
    }

    [Fact]
    public async Task A_position_written_on_the_last_step_ends_the_walk_there()
    {
        await BuildWriteAsync(POSITION_Y, WiredVariableOperationType.Set, 7);
        await _walker.WalkToStepAsync(goal: (11, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>11,7 {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be("11,7");
        await _walker.ShouldEndUpAsync((11, 7));
    }

    [Fact]
    public async Task A_position_written_while_the_user_stands_slides_them()
    {
        await BuildWriteAsync(POSITION_Y, WiredVariableOperationType.Set, 7);

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"6,5>6,7 {SlideAvatarMoveType.Slide}");
        (await _walker.NextUpdateAsync()).Should().Be("6,7");
    }

    // South-west leaves a way of 16.5, west one of 16.
    [Theory]
    [InlineData(Rotation.SouthWest, 10, 6, "10,6")]
    [InlineData(Rotation.West, 10, 5, "10,5>11,5")]
    public async Task Move_rotate_user_ends_a_walk_it_takes_further_from_its_goal(
        Rotation direction,
        int x,
        int y,
        string next
    )
    {
        await AddPushAsync(direction, WiredPlayerSourceType.TriggeredUser);
        await _walker.StartAsync();
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>{x},{y} {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be(next);
        await _walker.ShouldEndUpAsync(next.Contains('>') ? (26, 5) : (x, y));
    }

    // The one tile of an area, and the middle of a neighbourhood round the triggering user, push them
    // west when they pick them.
    [Theory]
    [InlineData(10, false)]
    [InlineData(11, true)]
    public async Task An_area_picks_a_user_on_the_tile_they_step_onto(int x, bool picked)
    {
        _walker.Room.AddBox<WiredSelectorEntitiesInArea>(3, 0, 0, "wf_slc_users_area");
        (
            await _walker.Room.SaveAsync<UpdateSelectorMessage>(
                3,
                intParams: [x, 5, 1, 1],
                definitionSpecifics: [false, false]
            )
        )
            .Should()
            .BeTrue();

        (await IsPickedAsync()).Should().Be(picked);
    }

    [Fact]
    public async Task A_neighbourhood_lies_round_the_tile_a_user_steps_onto()
    {
        _walker.Room.AddBox<WiredSelectorEntitiesInNeighborhood>(
            3,
            0,
            0,
            "wf_slc_users_neighborhood"
        );
        (
            await _walker.Room.SaveAsync<UpdateSelectorMessage>(
                3,
                intParams: [1, 0, 0, 1],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [false, false]
            )
        )
            .Should()
            .BeTrue();

        (await IsPickedAsync()).Should().BeTrue();
    }

    private async Task<bool> IsPickedAsync()
    {
        await AddPushAsync(Rotation.West, WiredPlayerSourceType.SelectorUsers);
        await _walker.StartAsync();
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        return _walker.Moves().Any();
    }

    private async Task AddPushAsync(Rotation direction, WiredPlayerSourceType users)
    {
        _walker.Room.AddBox<WiredActionMoveRotateUser>(2, 0, 0, "wf_act_move_rotate_user");
        (
            await _walker.Room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [(int)direction, -1],
                playerSources:
                [
                    [users],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
    }

    private async Task BuildMoveAsync(int dx, int dy, WiredCarryUserType? carry)
    {
        _walker.Room.AddBox<WiredActionRelativeMove>(2, 0, 0, "wf_act_rel_mov");
        (
            await _walker.Room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [dx, dy],
                stuffIds: [FURNI],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        if (carry is { } mode)
        {
            _walker.Room.AddBox<WiredAddonCarryUsers>(3, 0, 0, "wf_xtra_mov_carry_users");
            (
                await _walker.Room.SaveAsync<UpdateAddonMessage>(
                    3,
                    intParams: [(int)mode],
                    playerSources:
                    [
                        [WiredPlayerSourceType.AllRoomUsers],
                    ]
                )
            )
                .Should()
                .BeTrue();
        }

        await _walker.StartAsync();
    }

    private async Task BuildWriteAsync(
        string variable,
        WiredVariableOperationType operation,
        int value
    )
    {
        _walker.Room.AddBox<WiredActionChangeVariable>(2, 0, 0, "wf_act_change_var_val");
        (
            await _walker.Room.SaveAsync<UpdateActionMessage>(
                2,
                intParams:
                [
                    (int)WiredVariableTargetType.User,
                    (int)operation,
                    0,
                    0,
                    value,
                    (int)WiredVariableTargetType.Global,
                    0,
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                    [WiredPlayerSourceType.SelectorUsers],
                ],
                definitionSpecifics: [0],
                variableIds: [variable, "0"]
            )
        )
            .Should()
            .BeTrue();

        await _walker.StartAsync();
    }
}
