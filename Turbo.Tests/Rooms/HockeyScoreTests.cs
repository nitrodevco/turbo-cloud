using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The hockey scoreboard through the room's use path, as a click reaches it: a board counted by
/// hand, on (0 to 99) or off (-1), with the client's three clicks (2 adds, 1 takes away, 3 turns
/// it on or off), each done from a tile beside it and walked to from further away. It was plain
/// furniture before.
/// </summary>
public sealed class HockeyScoreTests
{
    private const int BOARD = 60;
    private const int AVATAR = 1;
    private const int PLAYER = 100 + AVATAR;

    private const int DEC = 1;
    private const int INC = 2;
    private const int TOGGLE = 3;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(12, 14);
    private long _now;

    [Fact]
    public async Task Beside_it_the_clicks_count_up_and_down_and_turn_it_off_and_on_at_0()
    {
        _room.Enter(AVATAR, 7, 8);
        var board = AddBoard(6, 9);

        await UseAsync(INC);
        await UseAsync(INC);
        await UseAsync(INC);
        await UseAsync(DEC);
        board.Logic.GetState().Should().Be(2);

        await UseAsync(TOGGLE);
        board.Logic.GetState().Should().Be(FurnitureHockeyScoreLogic.OFF_STATE);

        await UseAsync(INC);
        await UseAsync(DEC);
        board.Logic.GetState().Should().Be(FurnitureHockeyScoreLogic.OFF_STATE, "it is off");

        await UseAsync(TOGGLE);
        board.Logic.GetState().Should().Be(0, "turned on, it starts at 0");
    }

    [Fact]
    public async Task The_score_stays_within_0_and_99()
    {
        _room.Enter(AVATAR, 7, 8);
        var board = AddBoard(6, 9);

        await UseAsync(DEC);
        board.Logic.GetState().Should().Be(0);

        await board.Logic.SetStateAsync(FurnitureHockeyScoreLogic.MAX_SCORE);
        await UseAsync(INC);
        board.Logic.GetState().Should().Be(FurnitureHockeyScoreLogic.MAX_SCORE);
    }

    [Theory]
    [InlineData(INC, 1)]
    [InlineData(TOGGLE, FurnitureHockeyScoreLogic.OFF_STATE)]
    public async Task A_click_from_afar_walks_the_avatar_beside_it_and_counts_on_arrival(
        int click,
        int state
    )
    {
        var avatar = _room.Enter(AVATAR, 3, 9);
        var board = AddBoard(6, 9);

        await UseAsync(click);

        board.Logic.GetState().Should().Be(0, "nothing from afar");
        _room.Map.GetTileXY(avatar.GoalTileId).Should().Be((5, 9));

        await WalkUntilStoppedAsync(avatar);
        await RunFurniTimersAsync();

        (avatar.X, avatar.Y).Should().Be((5, 9));
        board.Logic.GetState().Should().Be(state);
    }

    [Fact]
    public async Task Walking_off_somewhere_else_on_the_way_drops_the_click()
    {
        var avatar = _room.Enter(AVATAR, 1, 1);
        var board = AddBoard(6, 9);

        await UseAsync(INC);
        await _room.Harness.Room.WalkAvatarToAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            1,
            12,
            Ct
        );
        await WalkUntilStoppedAsync(avatar);
        await RunFurniTimersAsync();

        (avatar.X, avatar.Y).Should().Be((1, 12), "the walk is the player's to change");
        board.Logic.GetState().Should().Be(0);
    }

    [Fact]
    public async Task It_is_no_part_of_the_rooms_game()
    {
        _room.Enter(AVATAR, 7, 8);
        var board = AddBoard(6, 9);
        var game = _room.Harness.Module<RoomGameSystem>();

        await UseAsync(INC);
        await game.StartGameAsync(Ct);
        await game.GiveScoreAsync(GameTeamType.Red, 5, default, default, 0, Ct);
        await game.EndGameAsync(Ct);

        board.Logic.GetState().Should().Be(1);
    }

    private Task UseAsync(int param) =>
        _room.Harness.Room.UseItemByIdAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            BOARD,
            param: param,
            Ct
        );

    private IRoomFloorItem AddBoard(int x, int y) =>
        _room.AddFloorItem(
            BOARD,
            x,
            y,
            FurnitureHockeyScoreLogic.LOGIC_NAME,
            canWalk: false,
            className: FurnitureHockeyScoreLogic.CLASSNAME,
            totalStates: 101,
            createLogic: (s, c) => new FurnitureHockeyScoreLogic(s, c)
        );

    private async Task WalkUntilStoppedAsync(RoomPlayerAvatar avatar)
    {
        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }
    }

    // One room tick ahead: far enough for the board's own tick.
    private Task RunFurniTimersAsync() =>
        _room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(_room.Harness.NowMs() + 500, Ct);
}
