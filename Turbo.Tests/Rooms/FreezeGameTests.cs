using FluentAssertions;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Variables.Room;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Freeze (<c>docs/room-games.md</c>), on the room's game: snowballs, the blast, lives, frozen
/// and shielded players, ice blocks and their power-ups, the exit tiles, and what wired sees of
/// it. Only its gates and scoreboards were built; the rules are Arcturus Morningstar's.
/// </summary>
public sealed class FreezeGameTests
{
    private const int RED = 1;
    private const int GREEN = 2;
    private const int BLOCK = 300;
    private const int EXIT = 310;
    private const int COUNTER = 320;
    private const int BANZAI = 4;
    private const int BANZAI_TILE = 340;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private WiredRoom _room = null!;
    private long _avatarNow;
    private long _wiredNow = 10_000;

    private RoomGameSystem Game => _room.Harness.Module<RoomGameSystem>();

    private RoomFreezeSystem Freeze => _room.Harness.Module<RoomFreezeSystem>();

    public FreezeGameTests() => Build(new RoomConfig { FreezePowerUpChancePercent = 0 });

    /// <summary>A field on x 1 to 7, y 2 to 4, and an exit tile off it.</summary>
    private void Build(RoomConfig config)
    {
        _room = new WiredRoom(12, 10, roomConfig: config, avatarContexts: true);

        for (var x = 1; x <= 7; x++)
        {
            for (var y = 2; y <= 4; y++)
                _room.AddFloorItem(
                    TileId(x, y),
                    x,
                    y,
                    FurnitureFreezeTileLogic.LOGIC_NAME,
                    className: FurnitureFreezeTileLogic.CLASSNAME,
                    totalStates: 12,
                    createLogic: (s, c) => new FurnitureFreezeTileLogic(s, c)
                );
        }

        _room.AddFloorItem(
            EXIT,
            10,
            8,
            FurnitureFreezeExitLogic.LOGIC_NAME,
            className: FurnitureFreezeExitLogic.CLASSNAME,
            createLogic: (s, c) => new FurnitureFreezeExitLogic(s, c)
        );
    }

    [Fact]
    public async Task A_game_starts_each_Freeze_player_with_lives_and_a_snowball_the_room_is_told()
    {
        var red = await JoinAsync(RED, 2, 3, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 6, 3, GameTeamType.Green);

        await Game.StartGameAsync(Ct);

        (Freeze.LivesOf(red.ObjectId), Freeze.SnowballsOf(red.ObjectId)).Should().Be((3, 1));
        _room
            .Harness.Fakes.SentToRoom<GamePlayerValueMessageComposer>()
            .Select(x => (x.UserId, x.Value))
            .Should()
            .BeEquivalentTo([(RED, 3), (GREEN, 3)]);
        StateOf(EXIT).Should().Be("1");
        green.EffectId.Should().Be(41);
    }

    [Fact]
    public async Task A_snowball_lies_for_the_fuse_then_blasts_one_tile_each_way_and_is_theirs_again()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);

        (StateOf(TileId(3, 3)), Freeze.SnowballsOf(red.ObjectId)).Should().Be(("1000", 0));

        await UseTileAsync(red, 2, 3);

        StateOf(TileId(2, 3)).Should().Be("0", "they have no snowball to throw");

        await RunAsync(2_000);

        new[] { (3, 3), (2, 3), (4, 3), (3, 2), (3, 4), (5, 3), (2, 2) }
            .Select(t => StateOf(TileId(t.Item1, t.Item2)))
            .Should()
            .Equal("11000", "11100", "11100", "11100", "11100", "0", "0");
        Freeze.SnowballsOf(red.ObjectId).Should().Be(1);

        await RunAsync(1_000);

        StateOf(TileId(3, 3)).Should().Be("0");
    }

    [Fact]
    public async Task A_throw_from_further_than_one_tile_or_before_the_game_is_refused()
    {
        var red = await JoinAsync(RED, 1, 2, GameTeamType.Red);

        await UseTileAsync(red, 2, 2);
        StateOf(TileId(2, 2)).Should().Be("0", "no game runs");

        await Game.StartGameAsync(Ct);
        await UseTileAsync(red, 3, 2);

        StateOf(TileId(3, 2)).Should().Be("0");
    }

    [Fact]
    public async Task A_hit_enemy_loses_a_life_stands_frozen_then_thaws_shielded()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        (Freeze.LivesOf(green.ObjectId), green.IsFrozen, green.EffectId).Should().Be((2, true, 12));
        Game.GetScore(GameTeamType.Red).Should().Be(10);
        Facts().Should().Contain((100 + RED, AchievementSources.ROOM_GAME_ACTION, "esa", 1L));
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(green), 5, 3, Ct))
            .Should()
            .BeFalse("a frozen player does not walk");

        // A second blast does nothing to a frozen player.
        await UseTileAsync(red, 3, 3);
        await RunAsync(3_000);
        Freeze.LivesOf(green.ObjectId).Should().Be(2);

        await RunAsync(2_000);

        (green.IsFrozen, green.EffectId, Freeze.IsShielded(green.ObjectId))
            .Should()
            .Be((false, 50, true));

        // Nor to a shielded one.
        await UseTileAsync(red, 3, 3);
        await RunAsync(3_000);
        Freeze.LivesOf(green.ObjectId).Should().Be(2);

        await RunAsync(10_000);

        (green.EffectId, Freeze.IsShielded(green.ObjectId)).Should().Be((41, false));
    }

    [Fact]
    public async Task Freezing_yourself_costs_your_team_points_and_counts_for_no_achievement()
    {
        var red = await JoinAsync(RED, 2, 3, GameTeamType.Red);
        await JoinAsync(GREEN, 7, 4, GameTeamType.Green);
        await Game.StartGameAsync(Ct);
        await Game.SetScoreAsync(GameTeamType.Red, 25, Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        (Freeze.LivesOf(red.ObjectId), Game.GetScore(GameTeamType.Red)).Should().Be((2, 15));
        Facts().Select(x => x.Value).Should().NotContain("esa");
    }

    [Fact]
    public async Task A_hit_takes_the_power_ups_a_player_gathered()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        await Game.StartGameAsync(Ct);
        await TakeAsync(green, FreezePowerUpType.Range);
        await TakeAsync(green, FreezePowerUpType.Snowball);

        (Freeze.ExtraRangeOf(green.ObjectId), Freeze.SnowballsOf(green.ObjectId))
            .Should()
            .Be((1, 2));

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        (Freeze.ExtraRangeOf(green.ObjectId), Freeze.SnowballsOf(green.ObjectId))
            .Should()
            .Be((0, 1));
    }

    [Fact]
    public async Task Out_of_lives_a_player_goes_to_an_exit_and_the_last_team_left_ends_the_game()
    {
        Build(new RoomConfig { FreezePowerUpChancePercent = 0, FreezeStartingLives = 1 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        (green.X, green.Y, green.EffectId).Should().Be((10, 8, 0));
        (Game.GetTeam(green.ObjectId), Freeze.IsPlaying(green.ObjectId))
            .Should()
            .Be((GameTeamType.None, false));
        Game.IsGameRunning.Should().BeFalse("one team is left");
        StateOf(EXIT).Should().Be("0");

        await RunAsync(500);

        Facts()
            .Select(x => (x.Player, x.Value))
            .Should()
            .Contain([(100 + RED, "freezeplayer"), (100 + RED, "freezewinner")])
            .And.Contain((100 + GREEN, "freezeplayer"), "a player put out still played the game")
            .And.NotContain((100 + GREEN, "freezewinner"));
    }

    [Fact]
    public async Task A_whole_block_stops_the_blast_and_breaks_for_a_point()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 5, 3, GameTeamType.Green);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);
        await TakeAsync(red, FreezePowerUpType.Range);
        var before = Game.GetScore(GameTeamType.Red);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        Freeze.LivesOf(green.ObjectId).Should().Be(3, "the block was in the blast's way");
        (block.IsWhole, block.CanWalk(), StateOf(BLOCK)).Should().Be((false, true, "1100"));
        Game.GetScore(GameTeamType.Red).Should().Be(before + 1);
        StateOf(TileId(5, 3)).Should().Be("0");
    }

    [Fact]
    public async Task A_broken_block_can_leave_a_power_up_a_player_takes_by_stepping_on_it()
    {
        Build(new RoomConfig { FreezePowerUpChancePercent = 100 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        block.PowerUp.Should().NotBe(FreezePowerUpType.None);

        await block.BreakAsync(FreezePowerUpType.Range, 0);
        await WalkToAsync(red, 4, 3);

        Freeze.ExtraRangeOf(red.ObjectId).Should().Be(1);
        (StateOf(BLOCK), block.PowerUp).Should().Be(("12000", FreezePowerUpType.None));
        Game.GetScore(GameTeamType.Red).Should().Be(1 + 3, "a point for the block, three for it");
        Facts()
            .Should()
            .Contain((100 + RED, AchievementSources.ROOM_GAME_ACTION, "freezepowerup", 1L));
    }

    [Fact]
    public async Task A_life_past_the_most_a_player_holds_stays_lying()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);
        await block.BreakAsync(FreezePowerUpType.Life, 0);

        await WalkToAsync(red, 4, 3);

        (StateOf(BLOCK), Freeze.LivesOf(red.ObjectId)).Should().Be(("6000", 3));
    }

    [Fact]
    public async Task A_start_makes_the_blocks_whole_and_sends_bystanders_off_the_field()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var bystander = _room.Enter(9, 6, 4);
        var block = AddBlock(BLOCK, 4, 3);
        await block.BreakAsync(FreezePowerUpType.None, 0);

        await Game.StartGameAsync(Ct);

        block.IsWhole.Should().BeTrue();
        (bystander.X, bystander.Y).Should().Be((10, 8));
    }

    [Fact]
    public async Task A_held_game_takes_no_throw_and_holds_the_snowball_that_lies()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var counter = AddCounter();
        var achieved = await BuildTriggerAsync<WiredTriggerScoreAchieved>(
            "wf_trg_score_achieved",
            7,
            60,
            [10, 0]
        );
        await counter.OnUseAsync(Owner, 0, Ct);

        await UseTileAsync(red, 3, 3);
        await counter.OnUseAsync(Owner, 0, Ct);
        await UseTileAsync(red, 2, 3);
        await RunAsync(4_000);
        await WiredTickAsync();

        StateOf(TileId(2, 3)).Should().Be("0", "a held game takes no throw");
        (Freeze.LivesOf(green.ObjectId), Game.GetScore(GameTeamType.Red), achieved.Logic.GetState())
            .Should()
            .Be((3, 0, 0), "the snowball waits with the game");

        await counter.OnUseAsync(Owner, 0, Ct);
        await RunAsync(500);
        await WiredTickAsync();

        (Freeze.LivesOf(green.ObjectId), Game.GetScore(GameTeamType.Red), achieved.Logic.GetState())
            .Should()
            .Be((2, 10, 1), "freezing an enemy is a score like any other");
    }

    [Fact]
    public async Task Breaking_a_block_fires_Score_Achieved()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        AddBlock(BLOCK, 4, 3);
        var achieved = await BuildTriggerAsync<WiredTriggerScoreAchieved>(
            "wf_trg_score_achieved",
            7,
            60,
            [1, 0]
        );
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);
        await WiredTickAsync();

        (Game.GetScore(GameTeamType.Red), achieved.Logic.GetState()).Should().Be((1, 1));
    }

    [Fact]
    public async Task The_wired_team_score_follows_a_Freeze_score_up_and_down()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var mate = await JoinAsync(3, 4, 3, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 3, 4, GameTeamType.Green);
        var score = new RoomTeamRedScoreVariable(_room.Harness.Room);
        var key = new WiredVariableKey(
            score.GetVarSnapshot().VariableId,
            WiredVariableTargetType.Global,
            0
        );
        await Game.StartGameAsync(Ct);
        await Game.SetScoreAsync(GameTeamType.Red, 25, Ct);

        // One blast reaches an enemy (+10) and a teammate (-10).
        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        (Freeze.LivesOf(green.ObjectId), Freeze.LivesOf(mate.ObjectId)).Should().Be((2, 2));
        score.TryGetValue(key, out var value).Should().BeTrue();
        value.Value.Should().Be(25);

        // The frozen two thaw and their shields run out; then the teammate alone is hit.
        await RunAsync(16_000);
        await WalkToAsync(green, 7, 4);
        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        score.TryGetValue(key, out value).Should().BeTrue();
        value.Value.Should().Be(15);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public async Task The_team_score_condition_reads_the_points_of_a_Freeze_hit(
        int points,
        bool passes
    )
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var condition = _room.AddBox<WiredConditionTeamHasScore>(60, 9, 7, "wf_cnd_team_has_score");
        // The triggerer's team has exactly that many points.
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                60,
                intParams: [0, points, 1],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ]
            )
        )
            .Should()
            .BeTrue();
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Owner,
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
            Selected = new WiredSelectionSet { SelectedAvatarIds = { RED } },
            SelectorPool = new WiredSelectionSet(),
        };

        condition.Evaluate(ctx).Should().Be(passes);
    }

    [Fact]
    public async Task Game_Starts_and_Game_Ends_follow_the_Freeze_counter_that_owns_the_game()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var counter = AddCounter();
        var starts = await BuildTriggerAsync<WiredTriggerGameStarts>("wf_trg_game_starts", 7, 60);
        var ends = await BuildTriggerAsync<WiredTriggerGameEnds>("wf_trg_game_ends", 8, 70);

        await counter.OnUseAsync(Owner, 0, Ct);
        await WiredTickAsync();

        (starts.Logic.GetState(), ends.Logic.GetState()).Should().Be((1, 0));

        await counter.OnUseAsync(Owner, 2, Ct);
        await WiredTickAsync();

        ends.Logic.GetState().Should().Be(1);
    }

    [Fact]
    public async Task A_Freeze_point_shows_on_the_Banzai_scoreboard_of_the_team_too()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        AddScore(330, "es_score_r");
        AddScore(331, "bb_score_r");
        AddScore(332, "bb_score_g");
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        (StateOf(330), StateOf(331), StateOf(332)).Should().Be(("10", "10", "0"));
    }

    // Banzai and Freeze on the room's one game: it ends when neither has anything left to play for.
    [Fact]
    public async Task A_game_whose_Banzai_tiles_are_all_locked_goes_on_until_Freeze_is_decided()
    {
        Build(new RoomConfig { FreezePowerUpChancePercent = 0, FreezeStartingLives = 1 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var banzai = await JoinBanzaiAsync();
        await Game.StartGameAsync(Ct);

        await LockTileAsync(banzai);

        (StateOf(BANZAI_TILE), Game.IsGameRunning)
            .Should()
            .Be(("11", true), "two Freeze teams still play");

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        Game.IsGameRunning.Should().BeFalse("one Freeze team is left and no Banzai tile is free");
    }

    [Fact]
    public async Task A_game_whose_Freeze_is_decided_goes_on_until_every_Banzai_tile_is_locked()
    {
        Build(new RoomConfig { FreezePowerUpChancePercent = 0, FreezeStartingLives = 1 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var banzai = await JoinBanzaiAsync();
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_000);

        Game.IsGameRunning.Should().BeTrue("a Banzai tile is still free");

        await LockTileAsync(banzai);

        Game.IsGameRunning.Should().BeFalse();
    }

    [Theory]
    [InlineData("es_tile", FurnitureFreezeTileLogic.LOGIC_NAME)]
    [InlineData("es_box", FurnitureFreezeBlockLogic.LOGIC_NAME)]
    [InlineData("es_exit", FurnitureFreezeExitLogic.LOGIC_NAME)]
    public void Freeze_furni_have_the_logic_of_their_class(string className, string logic) =>
        GameFurniture.LogicOf(className).Should().Be(logic);

    private static int TileId(int x, int y) => 100 + x * 10 + y;

    private async Task<RoomPlayerAvatar> JoinAsync(int id, int x, int y, GameTeamType team)
    {
        var avatar = _room.Enter(id, x, y);

        (await Game.JoinTeamAsync(avatar.ObjectId, team, WiredTeamType.Freeze, Ct))
            .Should()
            .BeTrue();

        return avatar;
    }

    /// <summary>A Banzai tile off the ice, and a blue Banzai player beside it.</summary>
    private async Task<RoomPlayerAvatar> JoinBanzaiAsync()
    {
        _room.AddFloorItem(
            BANZAI_TILE,
            6,
            7,
            FurnitureBattleBanzaiTileLogic.LOGIC_NAME,
            className: FurnitureBattleBanzaiTileLogic.CLASSNAME,
            totalStates: 16,
            createLogic: (s, c) => new FurnitureBattleBanzaiTileLogic(s, c)
        );

        var avatar = _room.Enter(BANZAI, 5, 7);

        await Game.JoinTeamAsync(
            avatar.ObjectId,
            GameTeamType.Blue,
            WiredTeamType.BattleBanzai,
            Ct
        );

        return avatar;
    }

    /// <summary>The three steps that lock the Banzai tile.</summary>
    private async Task LockTileAsync(RoomPlayerAvatar avatar)
    {
        for (var step = 0; step < 3; step++)
        {
            await WalkToAsync(avatar, 6, 7);
            await WalkToAsync(avatar, 5, 7);
        }
    }

    private Task UseTileAsync(RoomPlayerAvatar avatar, int x, int y) =>
        _room.FloorItem(TileId(x, y)).Logic.OnUseAsync(_room.ContextFor(avatar), 0, Ct);

    /// <summary>The player takes a power-up as from a block they stepped onto.</summary>
    private async Task TakeAsync(RoomPlayerAvatar avatar, FreezePowerUpType powerUp) =>
        (await Freeze.TakePowerUpAsync(avatar.ObjectId, powerUp, BLOCK, Ct)).Should().BeTrue();

    private FurnitureFreezeBlockLogic AddBlock(int id, int x, int y) =>
        (FurnitureFreezeBlockLogic)
            _room
                .AddFloorItem(
                    id,
                    x,
                    y,
                    FurnitureFreezeBlockLogic.LOGIC_NAME,
                    className: FurnitureFreezeBlockLogic.CLASSNAME,
                    totalStates: 18,
                    createLogic: (s, c) => new FurnitureFreezeBlockLogic(s, c)
                )
                .Logic;

    private void AddScore(int id, string className) =>
        _room.AddFloorItem(
            id,
            11,
            id - 330,
            FurnitureTeamScoreLogic.LOGIC_NAME,
            canWalk: false,
            className: className,
            totalStates: 100,
            createLogic: (s, c) => new FurnitureTeamScoreLogic(s, c)
        );

    private FurnitureGameTimerLogic AddCounter()
    {
        var timer = (FurnitureGameTimerLogic)
            _room
                .AddFloorItem(
                    COUNTER,
                    9,
                    1,
                    FurnitureGameTimerLogic.LOGIC_NAME,
                    className: "es_counter",
                    createLogic: (s, c) => new FurnitureGameTimerLogic(s, c)
                )
                .Logic;

        timer.AdjustAsync(WiredOperatorType.Set, 240, Ct).GetAwaiter().GetResult();

        return timer;
    }

    private string StateOf(int id) => _room.FloorItem(id).Logic.StuffData.GetLegacyString();

    private List<(int Player, string Source, string Value, long Amount)> Facts() =>
        [
            .. _room
                .Harness.Fakes.Log.Of("Record")
                .Select(x =>
                    (Player: ((PlayerId)x.Args[1]!).Value, Fact: (AchievementFact)x.Args[2]!)
                )
                .Select(x => (x.Player, x.Fact.Source, x.Fact.Value, x.Fact.Amount)),
        ];

    /// <summary>The room's time goes on, its timers run every 250 ms as it does.</summary>
    private async Task RunAsync(int ms)
    {
        var timers = _room.Harness.Module<RoomTimerSystem>();

        for (var at = 0; at < ms; at += 250)
        {
            _room.Clock.AdvanceMs(250);
            await timers.ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
        }
    }

    private async Task WiredTickAsync()
    {
        var wired = _room.Harness.Module<RoomWiredSystem>();

        for (var i = 0; i < 2; i++)
        {
            _wiredNow += 1_000;
            await wired.ProcessWiredAsync(_wiredNow, dormant: false, Ct);
        }
    }

    private async Task WalkToAsync(RoomPlayerAvatar avatar, int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct))
            .Should()
            .BeTrue();

        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _avatarNow += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_avatarNow, Ct);
        }
    }

    /// <summary>A trigger box with a pad it toggles when it fires.</summary>
    private async Task<IRoomFloorItem> BuildTriggerAsync<T>(
        string name,
        int y,
        int boxId,
        int[]? intParams = null
    )
        where T : FurnitureWiredLogic
    {
        var pad = _room.AddFloorItem(boxId + 1, 10, y);

        _room.AddBox<T>(boxId, 9, y, name);
        _room.AddBox<WiredActionToggleItemState>(boxId + 2, 9, y, "wf_act_toggle_state");
        (await _room.SaveAsync<UpdateTriggerMessage>(boxId, intParams: intParams ?? []))
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                boxId + 2,
                intParams: [0],
                stuffIds: [boxId + 1],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        await WiredTickAsync();

        return pad;
    }
}
