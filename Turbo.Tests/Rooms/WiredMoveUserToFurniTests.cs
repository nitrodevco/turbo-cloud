using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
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
    private const int CLICK_ME = 23;
    private const int TARGET = 24;
    private const int USER = 5;
    private const int CYCLE_MS = 500;

    private readonly WiredRoom _room = new(30, 24);
    private readonly RoomPlayerAvatar _user;
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WiredMoveUserToFurniTests()
    {
        _user = _room.Enter(USER, 6, 5);
        _room.AddFloorItem(CLICK_ME, 29, 23);
        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        _room.AddBox<WiredActionUserToFurni>(2, 0, 0, "wf_act_user_to_furni");
    }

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
        await WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await ClickAsync();

        Moves().Should().Equal($"10,5>{x},{y} {SlideAvatarMoveType.Move}");
        (await NextUpdateAsync()).Should().Be(next);
        await ShouldEndUpAsync(next.Contains('>') ? (26, 5) : (x, y));
    }

    // Moved onto the tile they step onto, nothing is sent and the walk goes on, also with "stop".
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task A_user_stepping_onto_the_furni_is_not_moved(int mode)
    {
        await BuildAsync(mode, 11, 5);
        await WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await ClickAsync();

        Moves().Should().BeEmpty();
        (await NextUpdateAsync()).Should().Be("11,5>12,5");
        await ShouldEndUpAsync((26, 5));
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
            _room.AddFloorItem(100 + i, wallX, wallY + i, canWalk: false);

        await BuildAsync(mode: 0, x, y);
        await WalkToStepAsync(goal: (26, 5), onto: (11, 5));

        await ClickAsync();

        (await NextUpdateAsync()).Should().Be(next);
    }

    // A diagonal walk, moved on the step from (10,9) to (11,10): 13.5 steps are left after it.
    [Theory]
    [InlineData(20, 4, "20,4")]
    [InlineData(19, 5, "19,5>20,6")]
    public async Task Closer_is_measured_from_the_tile_being_stepped_onto(int x, int y, string next)
    {
        await BuildAsync(mode: 0, x, y);
        await WalkToStepAsync(goal: (20, 19), onto: (11, 10));

        await ClickAsync();

        (await NextUpdateAsync()).Should().Be(next);
    }

    [Fact]
    public async Task Moved_on_the_last_step_the_walk_ends_also_with_keep_walking()
    {
        await BuildAsync(mode: 1, 12, 9);
        await WalkToStepAsync(goal: (11, 5), onto: (11, 5));

        await ClickAsync();

        Moves().Should().Equal($"10,5>12,9 {SlideAvatarMoveType.Move}");
        (await NextUpdateAsync()).Should().Be("12,9");
        await ShouldEndUpAsync((12, 9));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_standing_user_slides(int mode)
    {
        await BuildAsync(mode, 12, 10);

        await ClickAsync();

        Moves().Should().Equal($"6,5>12,10 {SlideAvatarMoveType.Slide}");
        (await NextUpdateAsync()).Should().Be("12,10");
    }

    private async Task BuildAsync(int mode, int x, int y)
    {
        _room.AddFloorItem(TARGET, x, y);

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

        await _room
            .Harness.Module<RoomWiredSystem>()
            .OnRoomEventAsync(
                new RoomWiredStackChangedEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForSystem(1),
                    StackIds = [_room.Map.ToIdx(0, 0)],
                },
                Ct
            );
        await CycleAsync();
    }

    private async Task WalkToStepAsync((int X, int Y) goal, (int X, int Y) onto)
    {
        (
            await _room
                .Harness.Module<RoomAvatarModule>()
                .WalkAvatarToAsync(_user, goal.X, goal.Y, Ct)
        )
            .Should()
            .BeTrue();

        for (var i = 0; i < 30 && _user.NextTileId != _room.Map.ToIdx(onto.X, onto.Y); i++)
            await CycleAsync();

        _user.NextTileId.Should().Be(_room.Map.ToIdx(onto.X, onto.Y));
    }

    /// <summary>Clicks a part of a cycle into the step, and runs what the click fires.</summary>
    private async Task ClickAsync()
    {
        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);
        await _room
            .Harness.Module<RoomWiredSystem>()
            .ProcessWiredAsync(_now + 150, dormant: false, Ct);
    }

    /// <summary>One cycle of the avatars, and wired after it.</summary>
    private async Task CycleAsync()
    {
        _now += CYCLE_MS;
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        await _room.Harness.Module<RoomWiredSystem>().ProcessWiredAsync(_now, dormant: false, Ct);
    }

    /// <summary>What the next cycle tells of the user: their tile, and the one they step onto.</summary>
    private async Task<string> NextUpdateAsync()
    {
        var before = _room.Harness.Fakes.AvatarUpdates().Count;

        await CycleAsync();

        var update = _room
            .Harness.Fakes.AvatarUpdates()
            .Skip(before)
            .SelectMany(x => x)
            .Single(x => x.ObjectId == USER);
        var step = update.Status.Split('/').FirstOrDefault(x => x.StartsWith("mv "));

        return $"{update.X},{update.Y}"
            + (step is null ? "" : ">" + string.Join(',', step[3..].Split(',').Take(2)));
    }

    private async Task ShouldEndUpAsync((int X, int Y) tile)
    {
        for (var i = 0; i < 30; i++)
            await CycleAsync();

        (_user.X, _user.Y).Should().Be(tile);
        _user.IsWalking.Should().BeFalse();
    }

    private IEnumerable<string> Moves() =>
        _room
            .Harness.Fakes.SentToRoom<WiredMovementsMessageComposer>()
            .SelectMany(x => x.Users)
            .Select(x => $"{x.SourceX},{x.SourceY}>{x.TargetX},{x.TargetY} {x.MoveType}");
}
