using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Furniture;
using Turbo.Database.Migrations;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Football (<c>docs/room-games.md</c>): the ball a walk kicks, dribbles or a use rolls, the goals
/// it comes into by the front, and the scoreboards, which are counters of their own that no game
/// counter touches. The moves are Arcturus Morningstar's; nothing of it was built.
/// </summary>
public sealed class FootballTests
{
    private const int PLAYER = 1;
    private const int BALL = 20;
    private const int GOAL = 21;
    private const int BOARD = 22;

    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurniturePushableLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(12, 10, avatarContexts: true);
    private long _avatarNow;

    private IRoomFloorItem Ball => _room.FloorItem(BALL);

    [Fact]
    public async Task A_walk_that_ends_on_the_ball_kicks_it_six_tiles_four_of_them_fast()
    {
        var avatar = _room.Enter(PLAYER, 1, 3);
        AddBall(2, 3);

        await WalkToAsync(avatar, 2, 3);
        await RunAsync(400);

        // Steps at 0, 125, 250 and 375 ms: four tiles on, showing speed 4 and frame 3.
        (Ball.X, Ball.Y, StateOf(BALL)).Should().Be((6, 3, "43"));

        await RunAsync(2_000);

        (Ball.X, Ball.Y, StateOf(BALL)).Should().Be((8, 3, "0"), "six tiles, then it lies still");
    }

    [Fact]
    public async Task A_walk_through_the_ball_rolls_it_one_tile_on()
    {
        var avatar = _room.Enter(PLAYER, 1, 3);
        AddBall(2, 3);

        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), 5, 3, Ct))
            .Should()
            .BeTrue();
        await TickAsync();

        (Ball.X, Ball.Y).Should().Be((3, 3));
        Ball.Logic.Should().BeOfType<FurniturePushableLogic>().Which.IsRolling.Should().BeFalse();
    }

    [Fact]
    public async Task A_use_from_beside_the_ball_rolls_it_four_tiles_the_way_the_user_faces()
    {
        _room.Enter(PLAYER, 1, 3, rotation: Rotation.East);
        _room.Enter(2, 1, 7, rotation: Rotation.East);
        AddBall(2, 3);

        await Ball.Logic.OnUseAsync(_room.ContextFor(2), 0, Ct);
        await RunAsync(3_000);

        (Ball.X, Ball.Y).Should().Be((2, 3), "a user who is not beside it rolls nothing");

        await Ball.Logic.OnUseAsync(_room.ContextFor(PLAYER), 0, Ct);
        await RunAsync(3_000);

        (Ball.X, Ball.Y).Should().Be((6, 3));
    }

    [Fact]
    public async Task A_rolling_ball_comes_straight_back_off_a_wall()
    {
        _room.Enter(PLAYER, 8, 3, rotation: Rotation.East);
        AddBall(9, 3);

        await Ball.Logic.OnUseAsync(_room.ContextFor(PLAYER), 0, Ct);
        await RunAsync(3_000);

        // Four tiles: 10, 11, and off the wall back to 10 and 9.
        (Ball.X, Ball.Y).Should().Be((9, 3));
    }

    [Fact]
    public async Task A_ball_into_the_front_of_a_goal_adds_one_to_the_boards_of_its_colour_only()
    {
        var avatar = _room.Enter(PLAYER, 7, 2);
        AddBall(7, 3);
        AddGoal(GOAL, 6, 5, "fball_goal_r");
        AddBoard(BOARD, "fball_score_r");
        AddBoard(BOARD + 1, "fball_score_g");

        await WalkToAsync(avatar, 7, 3);
        await RunAsync(3_000);

        (StateOf(BOARD), StateOf(BOARD + 1)).Should().Be(("1", "0"));
        GoalFacts()
            .Should()
            .BeEquivalentTo(
                [(100 + PLAYER, "footballgoalscored"), (1, "footballgoalscoredinroom")],
                "the room's owner is player 1"
            );

        (Ball.X, Ball.Y).Should().Be((7, 9), "it rolls on through the goal");
    }

    [Fact]
    public async Task The_rooms_owner_scoring_in_their_own_room_counts_once()
    {
        var owner = _room.Enter(PLAYER, 7, 2, playerId: 1);
        AddBall(7, 3);
        AddGoal(GOAL, 6, 5, "fball_goal_r");

        await WalkToAsync(owner, 7, 3);
        await RunAsync(3_000);

        GoalFacts().Should().Equal((1, "footballgoalscored"));
    }

    [Fact]
    public async Task A_player_standing_on_the_ball_kicks_it_away_behind_them_as_they_walk_off()
    {
        var avatar = _room.Enter(PLAYER, 5, 3);
        AddBall(5, 3);

        // One step off, the walk's last: a kick, the way they came from.
        await WalkToAsync(avatar, 4, 3);
        await RunAsync(3_000);

        (avatar.X, Ball.X, Ball.Y).Should().Be((4, 11, 3), "six tiles east of 5");
    }

    // Moved off the ball without a step (a wired teleport, a bot picked up) there is no tile
    // the avatar steps to; the ball read "no tile" as the room's corner and was kicked away
    // from it.
    [Fact]
    public async Task A_player_moved_off_the_ball_without_a_step_leaves_it_where_it_is()
    {
        var avatar = _room.Enter(PLAYER, 5, 3);
        AddBall(5, 3);
        var map = _room.Harness.Module<RoomMapModule>();

        await _room
            .Harness.Module<RoomAvatarModule>()
            .RelocateAvatarAsync(avatar, map.ToIdx(2, 7), Ct);
        await RunAsync(3_000);

        (avatar.X, avatar.Y, Ball.X, Ball.Y).Should().Be((2, 7, 5, 3));
    }

    // Seven rolls in ten stop at an avatar in the way (Arcturus's 70%); the rest go on.
    [Theory]
    [InlineData(6, true)]
    [InlineData(7, false)]
    public async Task An_avatar_in_the_way_stops_the_ball_seven_times_in_ten(int roll, bool stops)
    {
        _room.Enter(PLAYER, 1, 3, rotation: Rotation.East);
        _room.Enter(2, 4, 3);
        AddBall(2, 3);
        ((FurniturePushableLogic)Ball.Logic).UseRandom(new Scripted(roll));

        await Ball.Logic.OnUseAsync(_room.ContextFor(PLAYER), 0, Ct);
        await RunAsync(3_000);

        (Ball.X == 3).Should().Be(stops, "the avatar stands on 4");
    }

    [Fact]
    public async Task A_ball_at_the_back_of_a_goal_turns_and_scores_nothing()
    {
        _room.Enter(PLAYER, 7, 7, rotation: Rotation.North);
        AddBall(7, 6);
        AddGoal(GOAL, 6, 5, "fball_goal_r");
        AddBoard(BOARD, "fball_score_r");

        await Ball.Logic.OnUseAsync(_room.ContextFor(PLAYER), 0, Ct);
        await RunAsync(3_000);

        StateOf(BOARD).Should().Be("0");
        Ball.Y.Should()
            .BeGreaterThanOrEqualTo(6, "a goal turned north is shut to a ball going north");
    }

    [Fact]
    public async Task A_scoreboard_goes_up_down_and_back_to_0_by_the_clients_clicks()
    {
        _room.Enter(PLAYER, 1, 3);
        var board = AddBoard(BOARD, "fball_score_y");
        List<string> shown = [];

        foreach (var click in new[] { 2, 2, 1, 3, 1, 2 })
        {
            await board.OnUseAsync(_room.ContextFor(PLAYER), click, Ct);
            shown.Add(StateOf(BOARD));
        }

        shown.Should().Equal("1", "2", "1", "0", "99", "0");
    }

    [Fact]
    public async Task A_game_counter_leaves_the_football_scoreboards_as_they_are()
    {
        var board = AddBoard(BOARD, "fball_score_b");
        var counter = (FurnitureGameTimerLogic)
            _room
                .AddFloorItem(
                    30,
                    1,
                    8,
                    FurnitureGameTimerLogic.LOGIC_NAME,
                    className: "fball_counter",
                    createLogic: (s, c) => new FurnitureGameTimerLogic(s, c)
                )
                .Logic;
        await counter.AdjustAsync(WiredOperatorType.Set, 6, Ct);
        await board.AddGoalAsync();
        await board.AddGoalAsync();

        await counter.OnUseAsync(ActionContext.CreateForSystem(1), 0, Ct);
        await RunAsync(5_000);

        _room.Harness.Module<RoomGameSystem>().IsGameRunning.Should().BeFalse("it ran out");
        StateOf(BOARD).Should().Be("2", "football has no part in the room's game");
    }

    // The ice hockey puck is the football to the client (furniture_pushable); only its kick is
    // longer, the 9 its definition's custom params start with.
    [Fact]
    public async Task A_kicked_hockey_puck_goes_nine_tiles_and_a_use_rolls_it_four()
    {
        var avatar = _room.Enter(PLAYER, 1, 3);
        AddBall(2, 3, "es_puck", "9,0,0.2,0.8");

        await WalkToAsync(avatar, 2, 3);
        await RunAsync(400);

        (Ball.X, Ball.Y, StateOf(BALL)).Should().Be((6, 3, "46"), "four fast steps of nine");

        await RunAsync(4_000);

        (Ball.X, Ball.Y, StateOf(BALL)).Should().Be((11, 3, "0"), "nine tiles, then it lies still");

        _room.Enter(2, 11, 4, rotation: Rotation.North);
        await Ball.Logic.OnUseAsync(_room.ContextFor(2), 0, Ct);
        await RunAsync(3_000);

        (Ball.X, Ball.Y).Should().Be((11, 1), "four tiles: three to the wall and one back");
    }

    // How far a kick goes is the definition's: the beach ball's 4 was a football's 6 written in
    // the server, and a definition that names nothing has the football's.
    [Theory]
    [InlineData("bw_bball", "4,1,0.5,0.1", 6)]
    [InlineData("fball_ball", "6,1,0.5,0.5", 8)]
    [InlineData("yarn", null, 8)]
    [InlineData("yarn", "x,1", 8)]
    [InlineData("yarn", " 3 ", 5)]
    public async Task A_kick_goes_the_tiles_its_definitions_custom_params_start_with(
        string className,
        string? customParams,
        int endsAtX
    )
    {
        var avatar = _room.Enter(PLAYER, 1, 3);
        AddBall(2, 3, className, customParams);

        await WalkToAsync(avatar, 2, 3);
        await RunAsync(5_000);

        (Ball.X, Ball.Y).Should().Be((endsAtX, 3));
    }

    // Every furniture_pushable of Habbo's is the one logic, by its definition's logic column:
    // named for one still on the default, and for one the import makes.
    [Theory]
    [InlineData("fball_ball")]
    [InlineData("fball_ball6")]
    [InlineData("es_puck")]
    [InlineData("bb_puck")]
    [InlineData("bw_bball")]
    [InlineData("yarn")]
    [InlineData("wildwest_weed")]
    [InlineData("xmas_c18_snowfootball")]
    [InlineData("wisp_c23_lilwisp")]
    [InlineData("disco_c26_glitterball")]
    public void A_pushable_of_plain_furniture_runs_the_one_logic(string className)
    {
        var definition = _room.AddFloorItem(40, 5, 5, className: className).Definition;

        RoomObjectLogics
            .Resolve(
                DefaultFurnitureLogic.FLOOR,
                definition,
                REGISTERED.Contains,
                new Dictionary<string, string>()
            )
            .Should()
            .Be(FurniturePushableLogic.LOGIC_NAME);
    }

    [Theory]
    [InlineData("fball_ball7")]
    [InlineData("fball_ballx")]
    [InlineData("yarn2")]
    [InlineData("bb_pucks")]
    public void A_furni_named_like_a_pushable_is_none(string className) =>
        StockFurnitureLogics.LogicOf(className).Should().BeNull();

    // Up: a definition on the default logic or an old one becomes a pushable, a hotel's own ball
    // too; one staff put on something else is left. A stock one with no custom params gets
    // Sulake's, and the Banzai puck the extra data that tells it from a football.
    [Fact]
    public void The_migration_gives_each_pushable_the_one_logic_its_params_and_the_puck_its_play()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT, custom_params TEXT, extra_data TEXT);"
                + "INSERT INTO furniture_definitions VALUES "
                + "('fball_ball', 'default_floor', NULL, NULL), "
                + "('fball_ball2', 'football', '7,1', NULL), "
                + "('fball_ball3', 'dice', NULL, NULL), "
                + "('es_puck', 'hockey_puck', '', NULL), "
                + "('bb_puck', 'default_floor', NULL, NULL), "
                + "('my_puck', 'battlebanzai_puck', NULL, ''), "
                + "('my_ball', 'football', NULL, NULL), "
                + "('bw_bball', 'default_floor', NULL, NULL), "
                + "('yarn*2', 'default_floor', NULL, NULL), "
                + "('yarnX', 'default_floor', NULL, NULL), "
                + "('fballXball', 'default_floor', NULL, NULL);"
        );

        DataMigrations.Run(connection, new ConsolidatePushableLogics(), up: true);

        const string puck = StockFurnitureLogics.BANZAI_PUCK;

        PushableRows(connection)
            .Should()
            .Equal(
                $"bb_puck=pushable|6,1,0.5,0.0,0.8|{puck}",
                "bw_bball=pushable|4,1,0.5,0.1|",
                "es_puck=pushable|9,0,0.2,0.8|",
                "fballXball=default_floor||",
                "fball_ball=pushable|6,1,0.5,0.5|",
                "fball_ball2=pushable|7,1|",
                "fball_ball3=dice||",
                "my_ball=pushable||",
                $"my_puck=pushable||{puck}",
                "yarn*2=pushable|6,1,0.5,0.5|",
                "yarnX=default_floor||"
            );

        DataMigrations.Run(connection, new ConsolidatePushableLogics(), up: true);

        PushableRows(connection).Should().Contain("fball_ball2=pushable|7,1|", "run again");

        DataMigrations.Run(connection, new ConsolidatePushableLogics(), up: false);

        PushableRows(connection)
            .Select(x => x.Split('|')[0])
            .Should()
            .Equal(
                "bb_puck=battlebanzai_puck",
                "bw_bball=default_floor",
                "es_puck=hockey_puck",
                "fballXball=default_floor",
                "fball_ball=football",
                "fball_ball2=football",
                "fball_ball3=dice",
                "my_ball=football",
                "my_puck=football",
                "yarn*2=default_floor",
                "yarnX=default_floor"
            );
    }

    private static List<string> PushableRows(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic || '|' || COALESCE(custom_params, '') || '|' "
                + "|| COALESCE(extra_data, '') FROM furniture_definitions ORDER BY name;"
        );

    [Theory]
    [InlineData("es_puck", null)]
    [InlineData("bb_puck", null)]
    [InlineData("fball_ball", null)]
    [InlineData("es_geysir", FurnitureBattleBanzaiPyramidLogic.LOGIC_NAME)]
    [InlineData("fball_goal_g", FurnitureFootballGoalLogic.LOGIC_NAME)]
    [InlineData("fball_score_y", FurnitureFootballScoreLogic.LOGIC_NAME)]
    [InlineData("fball_bench", null)]
    [InlineData("fball_gate", null)]
    public void Football_furni_have_the_logic_of_their_class(string className, string? logic) =>
        GameFurniture.LogicOf(className).Should().Be(logic);

    private void AddBall(
        int x,
        int y,
        string className = "fball_ball",
        string? customParams = "6,1,0.5,0.5"
    ) =>
        _room.AddFloorItem(
            BALL,
            x,
            y,
            FurniturePushableLogic.LOGIC_NAME,
            customParams: customParams,
            className: className,
            totalStates: 7,
            createLogic: (s, c) => new FurniturePushableLogic(s, c)
        );

    private void AddGoal(int id, int x, int y, string className) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureFootballGoalLogic.LOGIC_NAME,
            canWalk: false,
            className: className,
            totalStates: 1,
            width: 3,
            createLogic: (s, c) => new FurnitureFootballGoalLogic(s, c)
        );

    private FurnitureFootballScoreLogic AddBoard(int id, string className) =>
        (FurnitureFootballScoreLogic)
            _room
                .AddFloorItem(
                    id,
                    11,
                    id - BOARD,
                    FurnitureFootballScoreLogic.LOGIC_NAME,
                    canWalk: false,
                    className: className,
                    totalStates: 100,
                    createLogic: (s, c) => new FurnitureFootballScoreLogic(s, c)
                )
                .Logic;

    private sealed class Scripted(int roll) : Random
    {
        public override int Next(int maxValue) => roll;
    }

    private string StateOf(int id) => _room.FloorItem(id).Logic.StuffData.GetLegacyString();

    private List<(int Player, string Value)> GoalFacts() =>
        [
            .. _room
                .Harness.Fakes.Log.Of("Record")
                .Select(x =>
                    (Player: ((PlayerId)x.Args[1]!).Value, Fact: (AchievementFact)x.Args[2]!)
                )
                .Where(x => x.Fact.Source == AchievementSources.ROOM_GAME_ACTION)
                .Select(x => (x.Player, x.Fact.Value)),
        ];

    /// <summary>The room's time goes on, its timers run every 25 ms as it does.</summary>
    private async Task RunAsync(int ms)
    {
        var timers = _room.Harness.Module<RoomTimerSystem>();

        for (var at = 0; at < ms; at += 25)
        {
            _room.Clock.AdvanceMs(25);
            await timers.ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
        }
    }

    /// <summary>One step of every walk, then the timers that step set off.</summary>
    private async Task TickAsync()
    {
        _avatarNow += 10_000;
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_avatarNow, Ct);
        await _room
            .Harness.Module<RoomTimerSystem>()
            .ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
    }

    private async Task WalkToAsync(RoomPlayerAvatar avatar, int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct))
            .Should()
            .BeTrue();

        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
            await TickAsync();
    }
}
