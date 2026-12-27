using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Move user to furni" and a walk the user is on, as Habbo answered it (official client capture
/// 2026-12-27, <c>scripts/wired-stack-lab</c> ctx71 and ctx75 to ctx77, two runs of each). Its option
/// (<c>wiredfurni.params.user_move.walkmode.0</c> to <c>.2</c>) is 0 keep walking if moved closer, 1
/// keep walking, 2 stop. The tiles are those of the recordings: the user walks from (6,5) to
/// (26,5) and is moved on the step from (10,5) to (11,5).
/// </summary>
public sealed class WiredMoveUserToFurniTests
{
    private const int TARGET = 24;

    private readonly WiredWalkingUser _walker = new();

    public WiredMoveUserToFurniTests() =>
        _walker.Room.AddBox<WiredActionUserToFurni>(2, 0, 0, "wf_act_user_to_furni");

    [Theory]
    // Nearer and further, by option.
    [InlineData(0, 18, 7, "18,7>19,6")]
    [InlineData(0, 5, 7, "5,7")]
    [InlineData(1, 18, 7, "18,7>19,6")]
    [InlineData(1, 5, 7, "5,7>6,6")]
    [InlineData(2, 18, 7, "18,7")]
    [InlineData(2, 5, 7, "5,7")]
    // "Closer" is a way at most one step longer than the 15 left after the step under way, a
    // diagonal step counting one and a half.
    [InlineData(0, 11, 7, "11,7>12,6")]
    [InlineData(0, 12, 9, "12,9>13,8")]
    [InlineData(0, 26, 21, "26,21>26,20")]
    [InlineData(0, 10, 7, "10,7")]
    [InlineData(0, 12, 10, "12,10")]
    [InlineData(0, 13, 12, "13,12")]
    [InlineData(0, 14, 14, "14,14")]
    // Back onto the tile the step began on, and onto the goal.
    [InlineData(0, 10, 5, "10,5>11,5")]
    [InlineData(1, 10, 5, "10,5>11,5")]
    [InlineData(2, 10, 5, "10,5")]
    [InlineData(0, 26, 5, "26,5")]
    [InlineData(1, 26, 5, "26,5")]
    public async Task A_walking_user_is_moved_as_a_walk_that_goes_on_or_ends(
        int mode,
        int x,
        int y,
        string next
    )
    {
        await BuildAsync(mode, x, y);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>{x},{y} {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be(next);
        await _walker.ShouldEndUpAsync(next.Contains('>') ? (26, 5) : (x, y));
    }

    // Moved onto the tile they step onto, nothing is sent and the walk goes on, also with "stop".
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task A_user_stepping_onto_the_furni_is_not_moved(int mode)
    {
        await BuildAsync(mode, 11, 5);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().BeEmpty();
        (await _walker.NextUpdateAsync()).Should().Be("11,5>12,5");
        await _walker.ShouldEndUpAsync((26, 5));
    }

    // Both ways are measured as they are walked. A wall beside (11,7), which goes on in the theory
    // above, makes the way from there longer; one across the row leaves 17 steps to walk from
    // (11,5), and (10,7), which ends the walk above, is 17 off as well.
    [Theory]
    [InlineData(11, 7, 12, 6, "11,7")]
    [InlineData(10, 7, 22, 4, "10,7>11,7")]
    public async Task Closer_is_measured_along_the_way(
        int x,
        int y,
        int wallX,
        int wallY,
        string next
    )
    {
        for (var i = 0; i < 3; i++)
            _walker.Room.AddFloorItem(100 + i, wallX, wallY + i, canWalk: false);

        await BuildAsync(mode: 0, x, y);
        await _walker.WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await _walker.ClickAsync();

        (await _walker.NextUpdateAsync()).Should().Be(next);
    }

    // A diagonal walk, moved on the step from (10,9) to (11,10): 13.5 steps are left after it.
    [Theory]
    [InlineData(20, 4, "20,4")]
    [InlineData(19, 5, "19,5>20,6")]
    public async Task Closer_is_measured_from_the_tile_being_stepped_onto(int x, int y, string next)
    {
        await BuildAsync(mode: 0, x, y);
        await _walker.WalkToStepAsync(goal: (20, 19), onto: (11, 10));

        await _walker.ClickAsync();

        (await _walker.NextUpdateAsync()).Should().Be(next);
    }

    [Fact]
    public async Task Moved_on_the_last_step_the_walk_ends_also_with_keep_walking()
    {
        await BuildAsync(mode: 1, 12, 9);
        await _walker.WalkToStepAsync(goal: (11, 5), onto: (11, 5));

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"10,5>12,9 {SlideAvatarMoveType.Move}");
        (await _walker.NextUpdateAsync()).Should().Be("12,9");
        await _walker.ShouldEndUpAsync((12, 9));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_standing_user_slides(int mode)
    {
        await BuildAsync(mode, 12, 10);

        await _walker.ClickAsync();

        _walker.Moves().Should().Equal($"6,5>12,10 {SlideAvatarMoveType.Slide}");
        (await _walker.NextUpdateAsync()).Should().Be("12,10");
    }

    private async Task BuildAsync(int mode, int x, int y)
    {
        _walker.Room.AddFloorItem(TARGET, x, y);

        (
            await _walker.Room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [mode],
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

        await _walker.StartAsync();
    }
}
