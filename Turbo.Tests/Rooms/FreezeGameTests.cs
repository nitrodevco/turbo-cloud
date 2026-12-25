using FluentAssertions;
using Turbo.Database.Furniture;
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
/// it. The rules are Habbo's, played through wired there (official client captures 2026-12-24,
/// qlab-ctx31 to qlab-ctx46).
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

    /// <summary>Blocks that leave nothing, so that no test hangs on what one does.</summary>
    private static readonly int[] NO_POWER_UPS = [1];

    public FreezeGameTests() => Build(new RoomConfig { FreezePowerUpWeights = NO_POWER_UPS });

    /// <summary>A field on x 1 to 7, y 2 to 4, and an exit tile off it.</summary>
    private void Build(RoomConfig config, bool withExit = true)
    {
        _room = new WiredRoom(12, 10, roomConfig: config);

        for (var x = 1; x <= 7; x++)
        {
            for (var y = 2; y <= 4; y++)
                _room.AddFloorItem(
                    TileId(x, y),
                    x,
                    y,
                    FurnitureFreezeTileLogic.LOGIC_NAME,
                    className: "es_tile",
                    totalStates: 12,
                    createLogic: (s, c) => new FurnitureFreezeTileLogic(s, c)
                );
        }

        if (!withExit)
            return;

        _room.AddFloorItem(
            EXIT,
            10,
            8,
            FurnitureFreezeExitLogic.LOGIC_NAME,
            className: "es_exit",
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
        (Game.GetScore(GameTeamType.Red), Game.GetScore(GameTeamType.Green)).Should().Be((40, 40));
        StateOf(EXIT).Should().Be("1");
        green.EffectId.Should().Be(41);
    }

    [Fact]
    public async Task A_snowball_lies_from_the_beat_and_blasts_two_tiles_each_way_after_the_fuse()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);

        (StateOf(TileId(3, 3)), Freeze.SnowballsOf(red.ObjectId)).Should().Be(("0", 0));

        await RunAsync(500);
        await UseTileAsync(red, 2, 3);
        await RunAsync(500);

        (StateOf(TileId(3, 3)), StateOf(TileId(2, 3)))
            .Should()
            .Be(("1000", "0"), "they have no second snowball to throw");

        await RunAsync(1_500);

        StatesOf((3, 3), (2, 3), (1, 3), (4, 3), (5, 3), (6, 3), (3, 2), (3, 4), (2, 2))
            .Should()
            .Equal("11100", "11100", "11200", "11100", "11200", "0", "11100", "11100", "0");
        Freeze.SnowballsOf(red.ObjectId).Should().Be(1);

        await RunAsync(3_000);
        await UseTileAsync(red, 3, 3);
        await RunAsync(500);

        (StateOf(TileId(1, 3)), StateOf(TileId(3, 3)))
            .Should()
            .Be(("11200", "1000"), "a blast shows until the next one, and is in no throw's way");
    }

    [Fact]
    public async Task A_start_takes_the_blasts_off_the_tiles_and_leaves_their_delays()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);
        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        await Game.StartGameAsync(Ct);

        StatesOf((3, 3), (5, 3), (6, 3)).Should().Equal("100", "200", "0");
    }

    [Fact]
    public async Task A_blast_sets_off_the_snowballs_it_reaches()
    {
        var red = await JoinAsync(RED, 3, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);
        await TakeAsync(red, FreezePowerUpType.Snowball);
        await UseTileAsync(red, 3, 3);
        await RunAsync(500);
        await UseTileAsync(red, 4, 3);
        await RunAsync(500);

        StatesOf((3, 3), (4, 3)).Should().Equal("1000", "1000");

        await RunAsync(1_500);

        StatesOf((3, 3), (4, 3), (4, 2), (5, 3), (6, 3))
            .Should()
            .Equal("11100", "11100", "11200", "11200", "11300");
        Freeze.SnowballsOf(red.ObjectId).Should().Be(2);
    }

    [Fact]
    public async Task A_blast_that_goes_far_gets_there_on_the_beats_after()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);

        for (var i = 0; i < 4; i++)
            await TakeAsync(red, FreezePowerUpType.Range);

        await UseTileAsync(red, 1, 3);
        await RunAsync(2_500);

        StatesOf((2, 3), (6, 3), (7, 3)).Should().Equal("11100", "11500", "0");

        await RunAsync(500);

        StatesOf((2, 3), (6, 3), (7, 3)).Should().Equal("11100", "11500", "11100");
    }

    [Fact]
    public async Task The_diagonal_power_up_blasts_the_next_snowball_diagonally_alone()
    {
        var red = await JoinAsync(RED, 3, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);
        await TakeAsync(red, FreezePowerUpType.Diagonal);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        StatesOf((3, 3), (2, 2), (4, 2), (2, 4), (4, 4), (2, 3), (3, 2))
            .Should()
            .Equal("11100", "11100", "11100", "11100", "11100", "0", "0");

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        StatesOf((2, 3), (3, 2)).Should().Equal("11100", "11100");
    }

    [Fact]
    public async Task A_mega_snowball_blasts_six_tiles_every_way_and_is_the_next_one_only()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);
        await TakeAsync(red, FreezePowerUpType.Mega);

        await UseTileAsync(red, 1, 3);
        await RunAsync(500);

        StateOf(TileId(1, 3)).Should().Be("6000");

        await RunAsync(2_000);

        StatesOf((2, 2), (2, 3), (2, 4), (6, 3), (7, 3))
            .Should()
            .Equal("11100", "11100", "11100", "11500", "0");

        await RunAsync(500);

        StateOf(TileId(7, 3)).Should().Be("11100", "the sixth tile");

        await RunAsync(5_000);
        await UseTileAsync(red, 1, 3);
        await RunAsync(500);

        StateOf(TileId(1, 3)).Should().Be("1000");
    }

    [Theory]
    [InlineData(1, "1000")]
    [InlineData(2, "2000")]
    [InlineData(5, "3000")]
    [InlineData(6, "4000")]
    [InlineData(8, "4000")]
    public async Task A_snowball_shows_how_far_its_thrower_throws(int ranges, string state)
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await Game.StartGameAsync(Ct);

        for (var i = 0; i < ranges; i++)
            await TakeAsync(red, FreezePowerUpType.Range);

        await UseTileAsync(red, 1, 3);
        await RunAsync(500);

        (StateOf(TileId(1, 3)), Freeze.ExtraRangeOf(red.ObjectId))
            .Should()
            .Be((state, ranges), "every range counts, however many there are");
    }

    [Fact]
    public async Task Without_an_Exit_Tile_there_are_no_lives_and_no_points()
    {
        Build(new RoomConfig { FreezePowerUpWeights = NO_POWER_UPS }, withExit: false);
        var red = await JoinAsync(RED, 2, 3, GameTeamType.Red);
        await Game.StartGameAsync(Ct);

        for (var hit = 0; hit < 5; hit++)
        {
            await UseTileAsync(red, 3, 3);
            await RunAsync(2_500);

            red.EffectId.Should().Be(12);

            await RunAsync(10_000);

            red.EffectId.Should().Be(40);
        }

        (Game.IsGameRunning, Game.GetTeam(red.ObjectId), Game.GetScore(GameTeamType.Red))
            .Should()
            .Be((true, GameTeamType.Red, 0));
        _room.Harness.Fakes.SentToRoom<GamePlayerValueMessageComposer>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_Freeze_player_off_the_field_at_the_start_is_out_of_their_team()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var off = await JoinAsync(GREEN, 9, 6, GameTeamType.Green);

        await Game.StartGameAsync(Ct);

        (Game.GetTeam(red.ObjectId), Game.GetTeam(off.ObjectId), off.EffectId)
            .Should()
            .Be((GameTeamType.Red, GameTeamType.None, 0));
        Game.GetScore(GameTeamType.Green).Should().Be(0);
    }

    [Fact]
    public async Task Leaving_the_team_takes_the_lives_left_off_its_score()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(3, 7, 4, GameTeamType.Red);
        await Game.StartGameAsync(Ct);
        await UseTileAsync(red, 2, 2);
        await RunAsync(2_500);

        Game.GetScore(GameTeamType.Red).Should().Be(70);

        await Game.LeaveTeamAsync(red.ObjectId, Ct);

        (Game.GetScore(GameTeamType.Red), red.EffectId, Game.IsGameRunning)
            .Should()
            .Be((40, 0, true));
    }

    [Fact]
    public async Task A_throw_from_further_than_one_tile_or_before_the_game_is_refused()
    {
        var red = await JoinAsync(RED, 1, 2, GameTeamType.Red);

        await UseTileAsync(red, 2, 2);
        await RunAsync(500);
        StateOf(TileId(2, 2)).Should().Be("0", "no game runs");

        await Game.StartGameAsync(Ct);
        await UseTileAsync(red, 3, 2);
        await RunAsync(500);

        StateOf(TileId(3, 2)).Should().Be("0");
    }

    [Fact]
    public async Task A_hit_enemy_loses_a_life_stands_frozen_then_thaws_shielded()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        (Freeze.LivesOf(green.ObjectId), Freeze.IsFrozen(green.ObjectId), green.EffectId)
            .Should()
            .Be((2, true, 12));
        green.IsFrozen.Should().BeFalse("wired's Freeze did not do it, nor does Unfreeze undo it");
        (Game.GetScore(GameTeamType.Red), Game.GetScore(GameTeamType.Green)).Should().Be((50, 30));
        Facts().Should().Contain((100 + RED, AchievementSources.ROOM_GAME_ACTION, "esa", 1L));
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(green), 5, 3, Ct))
            .Should()
            .BeFalse("a frozen player does not walk");

        // A second blast does nothing to a frozen player, nor a third to a shielded one.
        await UseTileAsync(red, 3, 3);
        await RunAsync(5_000);

        (Freeze.IsFrozen(green.ObjectId), green.EffectId, Freeze.IsShielded(green.ObjectId))
            .Should()
            .Be((false, 50, true));

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);
        Freeze.LivesOf(green.ObjectId).Should().Be(2);

        await RunAsync(2_500);

        (green.EffectId, Freeze.IsShielded(green.ObjectId)).Should().Be((41, false));
    }

    [Fact]
    public async Task Freezing_yourself_costs_your_team_points_and_counts_for_no_achievement()
    {
        var red = await JoinAsync(RED, 2, 3, GameTeamType.Red);
        await JoinAsync(GREEN, 7, 4, GameTeamType.Green);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        (Freeze.LivesOf(red.ObjectId), Game.GetScore(GameTeamType.Red)).Should().Be((2, 30));
        Facts().Select(x => x.Value).Should().NotContain("esa");
    }

    [Fact]
    public async Task A_hit_leaves_a_player_the_power_ups_they_gathered()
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
        await RunAsync(2_500);

        (Freeze.ExtraRangeOf(green.ObjectId), Freeze.SnowballsOf(green.ObjectId))
            .Should()
            .Be((1, 2));
    }

    [Fact]
    public async Task Out_of_lives_a_player_goes_to_an_exit_and_the_last_team_left_ends_the_game()
    {
        Build(new RoomConfig { FreezePowerUpWeights = NO_POWER_UPS, FreezeStartingLives = 1 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        (green.EffectId, Freeze.LivesOf(green.ObjectId), Game.GetTeam(green.ObjectId))
            .Should()
            .Be((12, 0, GameTeamType.Green), "they stand frozen as after any hit");

        await RunAsync(5_000);

        (Game.GetTeam(green.ObjectId), Freeze.IsPlaying(green.ObjectId), green.EffectId)
            .Should()
            .Be((GameTeamType.None, false, 4), "the teleport's effect");
        Game.IsGameRunning.Should().BeFalse("one team is left");
        StateOf(EXIT).Should().Be("0");

        await RunAsync(4_000);

        (green.X, green.Y, green.EffectId).Should().Be((10, 8, 0));

        Facts()
            .Select(x => (x.Player, x.Value))
            .Should()
            .Contain([(100 + RED, "freezeplayer"), (100 + RED, "freezewinner")])
            .And.Contain((100 + GREEN, "freezeplayer"), "a player put out still played the game")
            .And.NotContain((100 + GREEN, "freezewinner"));
    }

    [Fact]
    public async Task A_whole_block_stops_the_blast_and_breaks_for_no_points()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 5, 3, GameTeamType.Green);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        Freeze.LivesOf(green.ObjectId).Should().Be(3, "the block was in the blast's way");
        (block.IsWhole, block.CanWalk(), StateOf(BLOCK)).Should().Be((false, true, "1100"));
        Game.GetScore(GameTeamType.Red).Should().Be(40);
        StateOf(TileId(5, 3)).Should().Be("0");
    }

    [Fact]
    public async Task A_broken_block_can_leave_a_power_up_a_player_takes_by_stepping_on_it()
    {
        Build(new RoomConfig { FreezePowerUpWeights = [0, 1] });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        (StateOf(BLOCK), block.PowerUp).Should().Be(("2100", FreezePowerUpType.Range));

        await WalkToAsync(red, 4, 3);

        Freeze.ExtraRangeOf(red.ObjectId).Should().Be(1);
        (StateOf(BLOCK), block.PowerUp).Should().Be(("12000", FreezePowerUpType.None));
        Game.GetScore(GameTeamType.Red).Should().Be(40);
        Facts()
            .Should()
            .Contain((100 + RED, AchievementSources.ROOM_GAME_ACTION, "freezepowerup", 1L));
    }

    [Fact]
    public async Task A_life_past_the_most_a_player_holds_is_taken_for_nothing()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);
        await block.BreakAsync(FreezePowerUpType.Life, 100);

        await WalkToAsync(red, 4, 3);

        (StateOf(BLOCK), Freeze.LivesOf(red.ObjectId), Game.GetScore(GameTeamType.Red))
            .Should()
            .Be(("16000", 3, 40));
    }

    [Fact]
    public async Task Anyone_who_steps_on_a_power_up_takes_it_away()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var block = AddBlock(BLOCK, 4, 3);
        await Game.StartGameAsync(Ct);
        await block.BreakAsync(FreezePowerUpType.Range, 100);

        await WalkToAsync(_room.Enter(9, 9, 6), 4, 3);

        StateOf(BLOCK).Should().Be("12000");
    }

    [Fact]
    public async Task The_end_of_the_game_takes_what_lies_on_the_blocks()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var left = AddBlock(BLOCK, 4, 3);
        var nothing = AddBlock(BLOCK + 1, 5, 3);
        AddBlock(BLOCK + 2, 6, 3);
        await Game.StartGameAsync(Ct);
        await left.BreakAsync(FreezePowerUpType.Shield, 200);
        await nothing.BreakAsync(FreezePowerUpType.None, 100);

        await Game.EndGameAsync(Ct);

        (StateOf(BLOCK), StateOf(BLOCK + 1), StateOf(BLOCK + 2))
            .Should()
            .Be(("17000", "11000", "0"));
    }

    [Fact]
    public async Task A_start_makes_the_blocks_whole_and_teleports_bystanders_off_the_field()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var bystander = _room.Enter(9, 6, 4);
        var wired = _room.Enter(8, 5, 4);
        await Game.JoinTeamAsync(wired.ObjectId, GameTeamType.Blue, WiredTeamType.Wired, Ct);
        var block = AddBlock(BLOCK, 4, 3);
        var stoodOn = AddBlock(BLOCK + 1, 6, 4);
        await block.BreakAsync(FreezePowerUpType.None, 0);
        await stoodOn.BreakAsync(FreezePowerUpType.Range, 0);

        await Game.StartGameAsync(Ct);

        block.IsWhole.Should().BeTrue();
        StateOf(BLOCK + 1).Should().Be("1000", "someone stands on it");
        bystander.EffectId.Should().Be(4);

        await RunAsync(4_000);

        (bystander.X, bystander.Y, bystander.EffectId).Should().Be((10, 8, 0));
        (wired.X, wired.Y, Game.GetScore(GameTeamType.Blue))
            .Should()
            .Be((5, 4, 40), "who is in a team stays, whatever it plays");
    }

    [Fact]
    public async Task A_held_game_takes_no_throw_and_no_points_while_the_snowball_that_lies_blasts()
    {
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var green = await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var counter = AddCounter();
        var achieved = await BuildTriggerAsync<WiredTriggerScoreAchieved>(
            "wf_trg_score_achieved",
            7,
            60,
            [50, 0]
        );
        await counter.OnUseAsync(Owner, 0, Ct);

        await UseTileAsync(red, 3, 3);
        await counter.OnUseAsync(Owner, 0, Ct);
        await UseTileAsync(red, 2, 2);
        await RunAsync(4_000);
        await WiredTickAsync();

        StateOf(TileId(2, 2)).Should().Be("0", "a held game takes no throw");
        (Freeze.LivesOf(green.ObjectId), Game.GetScore(GameTeamType.Red), achieved.Logic.GetState())
            .Should()
            .Be((2, 40, 0), "it freezes as ever, and a held game gives nobody points");

        await counter.OnUseAsync(Owner, 0, Ct);
        await RunAsync(6_000);
        await UseTileAsync(red, 3, 3);
        await RunAsync(4_000);
        await WiredTickAsync();

        (Freeze.LivesOf(green.ObjectId), Game.GetScore(GameTeamType.Red), achieved.Logic.GetState())
            .Should()
            .Be((1, 50, 1), "freezing an enemy is a score like any other");
    }

    [Fact]
    public async Task The_points_of_the_start_make_no_leader_on_the_sphere()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var sphere = _room.AddFloorItem(
            61,
            8,
            8,
            FurnitureBattleBanzaiSphereLogic.LOGIC_NAME,
            className: "bb_apparatus",
            createLogic: (s, c) => new FurnitureBattleBanzaiSphereLogic(s, c)
        );

        await Game.StartGameAsync(Ct);
        (Game.GetScore(GameTeamType.Red), sphere.Logic.GetState()).Should().Be((40, 1));

        await Game.SetScoreAsync(GameTeamType.Red, 43, Ct);
        sphere.Logic.GetState().Should().Be(10, "red leads once anything scores");
    }

    [Fact]
    public async Task The_points_of_the_start_fire_Score_Achieved()
    {
        await JoinAsync(RED, 2, 2, GameTeamType.Red);
        var achieved = await BuildTriggerAsync<WiredTriggerScoreAchieved>(
            "wf_trg_score_achieved",
            7,
            60,
            [1, 0]
        );

        await Game.StartGameAsync(Ct);
        await WiredTickAsync();

        (Game.GetScore(GameTeamType.Red), achieved.Logic.GetState()).Should().Be((40, 1));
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

        // One blast reaches an enemy (+10) and a teammate (-10).
        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        (Freeze.LivesOf(green.ObjectId), Freeze.LivesOf(mate.ObjectId)).Should().Be((2, 2));
        score.TryGetValue(key, out var value).Should().BeTrue();
        value.Value.Should().Be(80);

        // The frozen two thaw and their shields run out; then the teammate alone is hit.
        await RunAsync(16_000);
        await WalkToAsync(green, 7, 4);
        await UseTileAsync(red, 3, 3);
        await RunAsync(2_500);

        score.TryGetValue(key, out value).Should().BeTrue();
        value.Value.Should().Be(70);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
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
        await RunAsync(2_500);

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

        await counter.OnUseAsync(Owner, 0, Ct);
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
        await RunAsync(2_500);

        (StateOf(330), StateOf(331), StateOf(332)).Should().Be(("50", "50", "30"));
    }

    // Banzai and Freeze on the room's one game: it ends when neither has anything left to play for.
    [Fact]
    public async Task A_game_whose_Banzai_tiles_are_all_locked_goes_on_until_Freeze_is_decided()
    {
        Build(new RoomConfig { FreezePowerUpWeights = NO_POWER_UPS, FreezeStartingLives = 1 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var banzai = await JoinBanzaiAsync();
        await Game.StartGameAsync(Ct);

        await LockTileAsync(banzai);

        (StateOf(BANZAI_TILE), Game.IsGameRunning)
            .Should()
            .Be(("11", true), "two Freeze teams still play");

        await UseTileAsync(red, 3, 3);
        await RunAsync(7_500);

        Game.IsGameRunning.Should().BeFalse("one Freeze team is left and no Banzai tile is free");
    }

    [Fact]
    public async Task A_game_whose_Freeze_is_decided_goes_on_until_every_Banzai_tile_is_locked()
    {
        Build(new RoomConfig { FreezePowerUpWeights = NO_POWER_UPS, FreezeStartingLives = 1 });
        var red = await JoinAsync(RED, 2, 2, GameTeamType.Red);
        await JoinAsync(GREEN, 4, 3, GameTeamType.Green);
        var banzai = await JoinBanzaiAsync();
        await Game.StartGameAsync(Ct);

        await UseTileAsync(red, 3, 3);
        await RunAsync(7_500);

        Game.IsGameRunning.Should().BeTrue("a Banzai tile is still free");

        await LockTileAsync(banzai);

        Game.IsGameRunning.Should().BeFalse();
    }

    [Theory]
    [InlineData("es_tile", FurnitureFreezeTileLogic.LOGIC_NAME)]
    [InlineData("es_box", FurnitureFreezeBlockLogic.LOGIC_NAME)]
    [InlineData("es_exit", FurnitureFreezeExitLogic.LOGIC_NAME)]
    public void Freeze_furni_have_the_logic_of_their_class(string className, string logic) =>
        StockFurnitureLogics.LogicOf(className).Should().Be(logic);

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
            className: "bb_patch1",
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
    private Task TakeAsync(RoomPlayerAvatar avatar, FreezePowerUpType powerUp) =>
        Freeze.TakePowerUpAsync(avatar.ObjectId, powerUp, Ct);

    private FurnitureFreezeBlockLogic AddBlock(int id, int x, int y) =>
        (FurnitureFreezeBlockLogic)
            _room
                .AddFloorItem(
                    id,
                    x,
                    y,
                    FurnitureFreezeBlockLogic.LOGIC_NAME,
                    className: "es_box",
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

    private IEnumerable<string> StatesOf(params (int X, int Y)[] tiles) =>
        tiles.Select(t => StateOf(TileId(t.X, t.Y)));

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

    /// <summary>The room's time goes on, its timers and its wired run every 250 ms as it does.</summary>
    private async Task RunAsync(int ms)
    {
        var timers = _room.Harness.Module<RoomTimerSystem>();

        for (var at = 0; at < ms; at += 250)
        {
            _room.Clock.AdvanceMs(250);
            await timers.ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
            _wiredNow += 250;
            await _room
                .Harness.Module<RoomWiredSystem>()
                .ProcessWiredAsync(_wiredNow, dormant: false, Ct);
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
