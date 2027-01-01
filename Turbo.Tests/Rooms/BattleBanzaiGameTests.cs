using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The room games' furni on the room's one set of teams: the team gates (<c>bb_gate_*</c>,
/// <c>es_gate_*</c>), the team scoreboards (<c>bb_score_*</c>) and the Battle Banzai tiles
/// (<c>bb_patch1</c>), reached as a player reaches them, by walking.
/// </summary>
public sealed class BattleBanzaiGameTests
{
    private const int PLAYER = 1;
    private const int SECOND = 2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);
    private long _now;

    private RoomGameSystem Game => _room.Harness.Module<RoomGameSystem>();

    // The Banzai green gate wears Habbo's furnidata's "2,34" (bb_gate_g: team 2, effect 34);
    // a player on the Freeze red gate wore 40 (official client capture 2026-10-18T09-00-17).
    [Theory]
    [InlineData("bb_gate_g", GameTeamType.Green, 34)]
    [InlineData("es_gate_r", GameTeamType.Red, 40)]
    public async Task Stepping_on_a_gate_puts_the_player_in_its_team_wearing_that_games_effect(
        string gate,
        GameTeamType team,
        int effect
    )
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        AddGate(10, 3, 1, gate);

        await WalkToAsync(avatar, 3, 1);

        Game.GetTeam((RoomObjectId)PLAYER).Should().Be(team);
        avatar.EffectId.Should().Be(effect);
    }

    // The Banzai and the Freeze gate of a colour showed the same count in four rooms, and a player
    // joining green moved both green gates from 3 to 4 in one ObjectsDataUpdate (official client
    // captures 2026-10-17T18-24-44, 22-42-57, 22-45-40, 22-46-19).
    [Fact]
    public async Task Both_gates_of_a_colour_count_the_team_and_change_together_in_one_update()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        AddGate(10, 3, 1, "bb_gate_g");
        AddGate(11, 6, 6, "es_gate_g");
        AddGate(12, 7, 7, "bb_gate_r");

        await WalkToAsync(avatar, 3, 1);

        StateOf(10).Should().Be("1");
        StateOf(11).Should().Be("1");
        StateOf(12).Should().Be("0");
        GateUpdates()
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo([(10, "1"), (11, "1")]);
    }

    [Fact]
    public async Task A_gate_counts_a_player_out_when_they_leave_the_room()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        AddGate(10, 3, 1, "bb_gate_y");
        await WalkToAsync(avatar, 3, 1);

        await Game.OnRoomEventAsync(
            new PlayerLeftEvent
            {
                RoomId = _room.Harness.Room.RoomId,
                CausedBy = _room.ContextFor(PLAYER),
                ObjectId = (RoomObjectId)PLAYER,
                PlayerId = avatar.PlayerId,
            },
            Ct
        );

        StateOf(10).Should().Be("0");
    }

    // "Displays the pink team's score" (furnidata bb_score_r); scoreboards were updated by
    // ObjectsDataUpdate (official client capture 2026-10-17T22-42-42, fball_score_y).
    [Fact]
    public async Task A_scoreboard_shows_its_teams_score_and_a_new_game_puts_it_back_at_0()
    {
        _room.AddFloorItem(
            20,
            8,
            8,
            FurnitureTeamScoreLogic.LOGIC_NAME,
            className: "bb_score_r",
            totalStates: 1,
            createLogic: (s, c) => new FurnitureTeamScoreLogic(s, c)
        );

        await Game.StartGameAsync(Ct);
        await Game.GiveScoreAsync(GameTeamType.Red, 3, default, default, 0, Ct);
        await Game.GiveScoreAsync(GameTeamType.Green, 5, default, default, 0, Ct);

        StateOf(20).Should().Be("3");
        await BeatAsync();

        await Game.StartGameAsync(Ct);
        await BeatAsync();

        StateOf(20).Should().Be("0");
        Updates().Select(x => x.Single()).Should().Equal((20, "3"), (20, "0"));
    }

    [Fact]
    public void Every_game_furni_class_has_the_logic_of_its_class()
    {
        string[] offenders =
        [
            .. new (string Name, string Logic)[]
            {
                ("bb_patch1", FurnitureBattleBanzaiTileLogic.LOGIC_NAME),
                ("bb_gate_r", FurnitureTeamGateLogic.LOGIC_NAME),
                ("bb_gate_y", FurnitureTeamGateLogic.LOGIC_NAME),
                ("es_gate_b", FurnitureTeamGateLogic.LOGIC_NAME),
                ("bb_score_g", FurnitureTeamScoreLogic.LOGIC_NAME),
                ("es_score_y", FurnitureTeamScoreLogic.LOGIC_NAME),
                ("bb_counter", FurnitureGameTimerLogic.LOGIC_NAME),
                ("bb_gate_x", "none"),
            }
                .Where(x => (StockFurnitureLogics.LogicOf(x.Name) ?? "none") != x.Logic)
                .Select(x => x.Name),
        ];

        offenders.Should().BeEmpty();
    }

    // The red player on 6,4 four times: 3, 4, 5 = locked with SCORE_R=1 in the same
    // ObjectsDataUpdate, then nothing; a locked tile of another team never changed (official
    // client capture 2026-10-26, session 012541 t 947.5-975.5, 2/2 teams; t 1069.0-1104.0, 4/4).
    [Fact]
    public async Task Three_steps_of_one_team_lock_a_tile_for_a_point_and_another_team_cannot_take_it()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        var other = _room.Enter(SECOND, 1, 5);
        AddTile(30, 2, 1);
        AddScore(20, "bb_score_b");
        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Blue,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.JoinTeamAsync(
            (RoomObjectId)SECOND,
            GameTeamType.Red,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.StartGameAsync(Ct);
        await BeatAsync();

        StateOf(30).Should().Be("1");

        List<string> states = [];

        for (var step = 0; step < 3; step++)
        {
            await WalkToAsync(avatar, 2, 1);
            states.Add(StateOf(30));
            await WalkToAsync(avatar, 1, 1);
        }

        await WalkToAsync(other, 2, 1);

        states.Should().Equal("9", "10", "11");
        StateOf(30).Should().Be("11");
        Game.GetScore(GameTeamType.Blue).Should().Be(1);
        Game.GetScore(GameTeamType.Red).Should().Be(0);
        UpdateLines().Skip(1).Should().Equal("30=9", "30=10", "30=11 20=1");
        GameFacts().Should().BeEmpty("the achievements come when the game ends");
    }

    // Unlocked tiles closed in on their four sides by one team's locked tiles locked for it in
    // the update of the closing lock, a point each: [T8,4=8 SCORE_G=10 T7,4=8], 8 -> 10; 7,5
    // filled while the corner 8,6 was still unlocked (official client capture 2026-10-26,
    // session 012541 t 1130.0, 1860.5; 2/2).
    [Fact]
    public async Task Tiles_closed_in_by_a_teams_locked_tiles_lock_for_it()
    {
        var avatar = _room.Enter(PLAYER, 4, 0);

        // A 3 x 3 field from (1,1); every tile but the middle one already locked green, bar (3,2).
        var id = 40;
        for (var x = 1; x <= 3; x++)
        for (var y = 1; y <= 3; y++)
            AddTile(id++, x, y);

        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Green,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.StartGameAsync(Ct);
        await BeatAsync();

        foreach (var tile in Tiles().Where(t => t.Item is not ((2, 2) or (3, 2))))
            await tile.Logic.SetStateAsync(
                FurnitureBattleBanzaiTileLogic.StateOf(GameTeamType.Green, 2)
            );

        var gap = Tiles().Single(t => t.Item == (3, 2)).Logic;
        await gap.SetStateAsync(FurnitureBattleBanzaiTileLogic.StateOf(GameTeamType.Green, 1));

        await WalkToAsync(avatar, 4, 2);
        await WalkToAsync(avatar, 3, 2);

        Tiles().Single(t => t.Item == (2, 2)).Logic.IsLocked.Should().BeTrue();
        Tiles().Single(t => t.Item == (2, 2)).Logic.Colour.Should().Be(GameTeamType.Green);
        Game.GetScore(GameTeamType.Green).Should().Be(2);
        Updates().Last().Should().BeEquivalentTo([(44, "8"), (47, "8")]);

        await Game.EndGameAsync(Ct);
        await RunFinishAsync();

        GameFacts()
            .Should()
            .Contain(
                (
                    100 + PLAYER,
                    AchievementSources.BATTLEBALL_TILE_LOCKED,
                    "battleballtileslocked",
                    2L
                )
            );
    }

    // A game with every tile locked ran on until its counter did, with nothing left to play for.
    // Arcturus Morningstar ends it too (BattleBanzaiGame.run).
    [Fact]
    public async Task Locking_the_last_tile_scores_it_and_ends_the_game()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        AddTile(30, 2, 1);
        AddTile(31, 2, 2);
        AddScore(20, "bb_score_b");
        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Blue,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.StartGameAsync(Ct);

        await LockAsync(avatar, 2, 1);

        (StateOf(30), StateOf(20), Game.IsGameRunning)
            .Should()
            .Be(("11", "1", true), "a tile is still free");

        await LockAsync(avatar, 2, 2);

        (StateOf(31), StateOf(20), Game.IsGameRunning).Should().Be(("11", "2", false));

        await RunFinishAsync();

        Game.WinningTeam.Should().Be(GameTeamType.Blue);
        _room
            .Harness.Fakes.SentToRoom<ExpressionMessageComposer>()
            .Select(x => ((int)x.ObjectId, x.ExpressionType))
            .Should()
            .Equal((PLAYER, AvatarExpressionType.Wave));
        GameFacts()
            .Should()
            .Contain(
                (
                    100 + PLAYER,
                    AchievementSources.BATTLEBALL_TILE_LOCKED,
                    "battleballtileslocked",
                    2L
                )
            );
    }

    // The counter held at what was left, and the next game had only that long.
    [Fact]
    public async Task A_counter_whose_game_the_last_tile_ended_counts_on_for_no_game_until_it_is_reset()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        AddTile(30, 2, 1);
        var counter = (FurnitureGameTimerLogic)
            _room
                .AddFloorItem(
                    50,
                    8,
                    1,
                    FurnitureGameTimerLogic.LOGIC_NAME,
                    customParams: "30,60,120,180,300,600",
                    className: "bb_counter",
                    createLogic: (s, c) => new FurnitureGameTimerLogic(s, c)
                )
                .Logic;
        await counter.SetStateAsync(60);
        await counter.OnAttachAsync(Ct);
        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Blue,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await counter.OnUseAsync(Owner, 0, Ct);
        _room.Clock.AdvanceMs(1_000);
        await _room
            .Harness.Module<RoomTimerSystem>()
            .ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);

        await LockAsync(avatar, 2, 1);

        (Game.IsGameRunning, counter.ClockState, StateOf(50))
            .Should()
            .Be((false, WiredClockState.Paused, "59"));

        await counter.OnUseAsync(Owner, 0, Ct);

        (Game.IsGameRunning, counter.ClockState, StateOf(50))
            .Should()
            .Be((false, WiredClockState.Running, "59"));

        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnUseAsync(Owner, 2, Ct);
        await counter.OnUseAsync(Owner, 0, Ct);

        (Game.IsGameRunning, StateOf(50), StateOf(30)).Should().Be((true, "60", "1"));
    }

    // The red player on the green gate: GATE_R 1 -> 0, effect 0, not counted green; the next gate
    // step joined (official client capture 2026-10-26, session 012541 t 1369.6-1409.0: 2/2
    // leave only, 2/2 join).
    [Fact]
    public async Task A_player_in_a_team_stepping_on_another_colours_gate_only_leaves()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        AddGate(10, 3, 1, "bb_gate_r");
        AddGate(11, 3, 3, "bb_gate_g");
        await WalkToAsync(avatar, 3, 1);

        await WalkToAsync(avatar, 3, 3);

        Game.GetTeam((RoomObjectId)PLAYER).Should().Be(GameTeamType.None);
        avatar.EffectId.Should().Be(0);
        (StateOf(10), StateOf(11)).Should().Be(("0", "0"));

        await WalkToAsync(avatar, 3, 2);
        await WalkToAsync(avatar, 3, 3);

        Game.GetTeam((RoomObjectId)PLAYER).Should().Be(GameTeamType.Green);
        avatar.EffectId.Should().Be(34);
    }

    // While a game ran, a player sent onto either gate from next to it did not move at all (official
    // client capture 2026-10-26, session 012541 t 1147-1196; 4/4).
    [Fact]
    public async Task Nobody_can_step_on_a_gate_while_a_game_runs()
    {
        var avatar = _room.Enter(PLAYER, 2, 1);
        AddGate(10, 3, 1, "bb_gate_g");
        await Game.StartGameAsync(Ct);

        await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), 3, 1, Ct);
        await TickAvatarsAsync(avatar);

        (avatar.X, avatar.Y).Should().Be((2, 1));
        Game.GetTeam((RoomObjectId)PLAYER).Should().Be(GameTeamType.None);

        await Game.EndGameAsync(Ct);
        await WalkToAsync(avatar, 3, 1);

        Game.GetTeam((RoomObjectId)PLAYER).Should().Be(GameTeamType.Green);
    }

    // G3 (60 s, green 9 : red 0): the green player waved ~0.5 s after the 0, the grey tiles went
    // dark a beat later, the green locked tiles flashed 0 / 8 ten times ending lit, red's and the
    // unlocked shades kept, no AvatarEffect, scoreboards kept; achievements at the end: the
    // player record +seconds (+60), tiles locked, GameAuthorExperience to the owner and
    // BattleBallWinner + GamePlayerExperience to the winner +players x seconds (+120) (official
    // client capture 2026-10-26, session 012541 t 1892.5-1898.5, 01-57-01-wait; finish 3/3,
    // achievements 2/2, winner 1/1).
    [Fact]
    public async Task A_game_that_ends_waves_its_winners_darkens_the_grey_tiles_and_flashes_the_winners_tiles()
    {
        var green = _room.Enter(PLAYER, 1, 1);
        var red = _room.Enter(SECOND, 1, 4);
        AddTile(30, 2, 1);
        AddTile(31, 2, 4);
        AddTile(32, 3, 4);
        AddTile(33, 6, 6);
        AddScore(20, "bb_score_g");
        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Green,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.JoinTeamAsync(
            (RoomObjectId)SECOND,
            GameTeamType.Red,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.StartGameAsync(Ct);
        await BeatAsync();

        for (var step = 0; step < 3; step++)
        {
            await WalkToAsync(green, 2, 1);
            await WalkToAsync(green, 1, 1);
        }

        await WalkToAsync(red, 2, 4);
        await WalkToAsync(red, 3, 4);
        _room.Clock.AdvanceMs(60_000);
        var before = Updates().Count;

        await Game.EndGameAsync(Ct);
        await RunFinishAsync();

        _room
            .Harness.Fakes.SentToRoom<ExpressionMessageComposer>()
            .Select(x => ((int)x.ObjectId, x.ExpressionType))
            .Should()
            .Equal(((int)PLAYER, AvatarExpressionType.Wave));
        UpdateLines()
            .Skip(before)
            .Should()
            .Equal(
                "33=0",
                "30=0",
                "30=8",
                "30=0",
                "30=8",
                "30=0",
                "30=8",
                "30=0",
                "30=8",
                "30=0",
                "30=8"
            );
        (StateOf(31), StateOf(32), StateOf(20)).Should().Be(("3", "3", "1"));
        Game.GetTeam((RoomObjectId)SECOND).Should().Be(GameTeamType.Red);
        red.EffectId.Should().Be(33);
        GameFacts()
            .Should()
            .BeEquivalentTo([
                (100 + PLAYER, AchievementSources.ROOM_GAME_POINTS, "battleballplayer", 60L),
                (
                    100 + PLAYER,
                    AchievementSources.BATTLEBALL_TILE_LOCKED,
                    "battleballtileslocked",
                    1L
                ),
                (100 + PLAYER, AchievementSources.ROOM_GAME_POINTS, "battleballwinner", 120L),
                (100 + PLAYER, AchievementSources.ROOM_GAME_POINTS, "gameplayerexperience", 120L),
                (100 + SECOND, AchievementSources.ROOM_GAME_POINTS, "battleballplayer", 60L),
                (1, AchievementSources.ROOM_GAME_POINTS, "gameauthorexperience", 120L),
            ]);
    }

    // Kick 3: the red player stepped west onto the puck at 5,5 by the wall at 4,5; it came straight
    // back east 6,5 .. 10,5, an ObjectUpdate a tile, each field tile one red step (6,5 red-locked
    // kept), sent on the 500 ms beats, the puck's state never changed (official client capture
    // 2026-10-26, session 012541 t 1546.6-1547.6; 3/3 kicks bounced or went on the same way).
    // The puck is the one pushable logic, told from a football by its definition's extra data.
    [Fact]
    public async Task A_kicked_puck_goes_the_way_its_kicker_walks_back_off_a_wall_and_colours_the_tiles_it_passes()
    {
        var red = _room.Enter(PLAYER, 1, 2);
        var puck = _room.AddFloorItem(
            60,
            0,
            2,
            FurniturePushableLogic.LOGIC_NAME,
            customParams: "6,1,0.5,0.0,0.8",
            className: "bb_puck",
            totalStates: 5,
            createLogic: (s, c) => new FurniturePushableLogic(s, c),
            definitionExtraData: StockFurnitureLogics.ExtraDataOf("bb_puck")
        );
        AddTile(30, 2, 2);
        AddTile(31, 3, 2);
        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Red,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.StartGameAsync(Ct);
        await BeatAsync();
        var before = Updates().Count;

        await WalkToAsync(red, 0, 2);

        List<int> path = [];

        for (var move = 0; move < 10; move++)
        {
            await _room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(long.MaxValue / 2, Ct);
            path.Add(puck.X);
        }

        // Six tiles, the number its custom params start with.
        path.Distinct().Should().Equal(1, 2, 3, 4, 5, 6);
        (puck.X, puck.Y).Should().Be((6, 2));
        (StateOf(30), StateOf(31), StateOf(60)).Should().Be(("3", "3", "0"));
        UpdateLines()
            .Skip(before)
            .SelectMany(x => x.Split(' '))
            .Should()
            .BeEquivalentTo("30=3", "31=3");
    }

    // UseFurniture counter 2 while stopped: 30 -> 60 -> 120 -> 180 -> 300 -> 600 -> 30; after a
    // finished game (0) the first press showed the chosen 300 again, the next ones moved on
    // (official client capture 2026-10-26, session 012541 t 250.3-263.1, 1806.3-1821.0; 13/13
    // and 1/1).
    [Fact]
    public async Task The_counters_reset_goes_through_its_times_and_after_a_game_back_to_the_chosen_one()
    {
        var item = _room.AddFloorItem(
            50,
            8,
            1,
            FurnitureGameTimerLogic.LOGIC_NAME,
            customParams: "30,60,120,180,300,600",
            className: "bb_counter",
            createLogic: (s, c) => new FurnitureGameTimerLogic(s, c)
        );
        var counter = (FurnitureGameTimerLogic)item.Logic;
        await counter.AdjustAsync(WiredOperatorType.Set, 60, Ct);

        List<string> shown = [];

        for (var press = 0; press < 10; press++)
        {
            await counter.OnUseAsync(Owner, 2, Ct);
            shown.Add(StateOf(50));
        }

        shown.Should().Equal("60", "120", "180", "300", "600", "30", "60", "120", "180", "300");

        await counter.AdjustAsync(WiredOperatorType.Set, 0, Ct);

        await counter.OnUseAsync(Owner, 2, Ct);
        StateOf(50).Should().Be("300");
        await counter.OnUseAsync(Owner, 2, Ct);
        StateOf(50).Should().Be("600");
    }

    private IEnumerable<((int X, int Y) Item, FurnitureBattleBanzaiTileLogic Logic)> Tiles() =>
        _room
            .Harness.State.ItemsById.Values.OfType<IRoomFloorItem>()
            .Where(x => x.Logic is FurnitureBattleBanzaiTileLogic)
            .Select(x => ((x.X, x.Y), (FurnitureBattleBanzaiTileLogic)x.Logic))
            .ToList();

    private List<(int Player, string Source, string Value, long Amount)> GameFacts() =>
        [
            .. _room
                .Harness.Fakes.Log.Of("Record")
                .Select(x =>
                    (Player: ((PlayerId)x.Args[1]!).Value, Fact: (AchievementFact)x.Args[2]!)
                )
                .Where(x => x.Fact.Source.StartsWith("games.", StringComparison.Ordinal))
                .Select(x => (x.Player, x.Fact.Source, x.Fact.Value, (long)x.Fact.Amount)),
        ];

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    // Locked whole, the field of a game begun 2 and 4 s after the last one's end went to 0 with
    // the point and stayed so; one begun 8.5 s after an end showed 5 and flashed from the second
    // beat on (official client capture 2026-12-25, qlab-ctx50 y2 and y3, qlab-ctx49).
    [Theory]
    [InlineData(3, "30=1,30=6,30=7,30=0")]
    [InlineData(17, "30=1,30=6,30=7,30=8,30=0,30=8,30=0,30=8,30=0,30=8,30=0,30=8,30=0,30=8")]
    public async Task A_field_locked_whole_stays_dark_in_a_game_begun_in_the_last_ones_finish(
        int beatsBetween,
        string shown
    )
    {
        var green = _room.Enter(PLAYER, 1, 1);
        AddTile(30, 2, 1);
        await Game.JoinTeamAsync(
            (RoomObjectId)PLAYER,
            GameTeamType.Green,
            WiredTeamType.BattleBanzai,
            Ct
        );
        await Game.StartGameAsync(Ct);
        await BeatAsync();
        await Game.EndGameAsync(Ct);

        for (var beat = 0; beat < beatsBetween; beat++)
            await BeatAsync();

        var before = Updates().Count;

        await Game.StartGameAsync(Ct);
        await BeatAsync();

        for (var step = 0; step < 3; step++)
        {
            await WalkToAsync(green, 2, 1);
            await WalkToAsync(green, 1, 1);
        }

        Game.IsGameRunning.Should().BeFalse("its last tile is locked");
        await RunFinishAsync();

        string.Join(",", UpdateLines().Skip(before)).Should().Be(shown);
        Game.WinningTeam.Should().Be(GameTeamType.Green);
    }

    /// <summary>The room's next 500 ms beat, on which it sends what the game changed.</summary>
    private Task BeatAsync()
    {
        _room.Clock.AdvanceMs(500);

        return _room
            .Harness.Module<RoomTimerSystem>()
            .ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
    }

    /// <summary>Runs the ended game's beats, one timer pass each.</summary>
    private async Task RunFinishAsync()
    {
        for (var beat = 0; beat < RoomGameSystem.END_BEATS + 2; beat++)
            await _room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(long.MaxValue / 2, Ct);
    }

    private void AddScore(int id, string className) =>
        _room.AddFloorItem(
            id,
            9,
            id - 19,
            FurnitureTeamScoreLogic.LOGIC_NAME,
            className: className,
            totalStates: 1,
            createLogic: (s, c) => new FurnitureTeamScoreLogic(s, c)
        );

    private void AddGate(int id, int x, int y, string className) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureTeamGateLogic.LOGIC_NAME,
            className: className,
            totalStates: 6,
            createLogic: (s, c) => new FurnitureTeamGateLogic(s, c)
        );

    private void AddTile(int id, int x, int y) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureBattleBanzaiTileLogic.LOGIC_NAME,
            definitionId: 3633,
            className: "bb_patch1",
            totalStates: 16,
            createLogic: (s, c) => new FurnitureBattleBanzaiTileLogic(s, c)
        );

    private string StateOf(int id) => _room.FloorItem(id).Logic.StuffData.GetLegacyString();

    private List<List<(int, string)>> Updates() =>
        [
            .. _room
                .Harness.Fakes.SentToRoom<ObjectsDataUpdateMessageComposer>()
                .Select(x =>
                    x.StuffDatas.Select(s => ((int)s.Item1, ((LegacyStuffSnapshot)s.Item2).Data))
                        .ToList()
                ),
        ];

    /// <summary>Each update as "id=state id=state".</summary>
    private List<string> UpdateLines() =>
        [.. Updates().Select(x => string.Join(" ", x.Select(s => $"{s.Item1}={s.Item2}")))];

    private List<List<(int, string)>> GateUpdates() =>
        [.. Updates().Where(x => x.Any(s => s.Item1 is >= 10 and < 20))];

    private async Task WalkToAsync(RoomPlayerAvatar avatar, int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct))
            .Should()
            .BeTrue();

        await TickAvatarsAsync(avatar);
    }

    /// <summary>The three steps that lock a tile for the avatar's team, stepping off it after each.</summary>
    private async Task LockAsync(RoomPlayerAvatar avatar, int x, int y)
    {
        for (var step = 0; step < 3; step++)
        {
            await WalkToAsync(avatar, x, y);
            await WalkToAsync(avatar, x - 1, y);
        }
    }

    private async Task TickAvatarsAsync(RoomPlayerAvatar avatar)
    {
        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }
    }
}
