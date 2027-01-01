using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The counter that started the room's game last owns it (<c>docs/room-games.md</c>, checked on
/// Habbo by hand 2026-12-11): using the owner holds the game and using it again goes on; only the
/// owner running out, being reset or being picked up ends the game; starting another counter puts
/// the game back at its start under that one, and the first counts on for nothing. Before, every
/// counter ended the game, a use of a running one ended it, and a game's end held them all.
/// </summary>
public sealed class GameCounterOwnershipTests
{
    private const int PLAYER = 1;
    private const int FIRST = 50;
    private const int SECOND = 51;
    private const int TILE = 30;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForSystem(1);

    private readonly WiredRoom _room = new(10, 10);
    private long _avatarNow;
    private long _wiredNow = 10_000;

    private RoomGameSystem Game => _room.Harness.Module<RoomGameSystem>();

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    [Fact]
    public async Task Using_the_owning_counter_holds_the_game_and_using_it_again_goes_on()
    {
        var counter = AddTimer(FIRST, seconds: 30);

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(2);
        counter.GetState().Should().Be(28);

        await counter.OnUseAsync(Owner, 0, Ct);

        (Game.IsGameRunning, Game.IsGamePaused).Should().Be((true, true), "held, not ended");
        counter.ClockState.Should().Be(WiredClockState.Paused);
        (await Game.GiveScoreAsync(GameTeamType.Red, 5, default, default, 0, Ct))
            .Should()
            .BeFalse("a held game scores nothing");

        await TickSecondsAsync(2);
        counter.GetState().Should().Be(28, "a held counter does not count");

        await counter.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(1);

        (Game.IsGameRunning, Game.IsGamePaused).Should().Be((true, false));
        counter.GetState().Should().Be(27, "it goes on from where it was held");
        (await Game.GiveScoreAsync(GameTeamType.Red, 5, default, default, 0, Ct)).Should().BeTrue();
        Game.GetScore(GameTeamType.Red).Should().Be(5, "the game went on, it did not start again");
    }

    [Fact]
    public async Task A_Banzai_tile_takes_no_step_while_the_game_is_held()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        var counter = AddTimer(FIRST, seconds: 30);
        AddTile(TILE, 2, 1);
        await JoinBlueAsync();

        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnUseAsync(Owner, 0, Ct);
        await WalkToAsync(avatar, 2, 1);
        await WalkToAsync(avatar, 1, 1);

        StateOf(TILE).Should().Be("1", "no step is taken in a held game");

        await counter.OnUseAsync(Owner, 0, Ct);
        await WalkToAsync(avatar, 2, 1);

        StateOf(TILE).Should().Be("9", "blue's first step, once the game goes on");
    }

    [Fact]
    public async Task Starting_another_counter_puts_the_game_back_at_its_start_and_owns_it()
    {
        var first = AddTimer(FIRST, seconds: 30);
        var second = AddTimer(SECOND, seconds: 60);

        await first.OnUseAsync(Owner, 0, Ct);
        await Game.GiveScoreAsync(GameTeamType.Red, 4, default, default, 0, Ct);
        await second.OnUseAsync(Owner, 0, Ct);

        Game.GetScore(GameTeamType.Red).Should().Be(0, "the new counter's game starts at 0");
        (Game.IsOwnedBy(SECOND), Game.IsOwnedBy(FIRST)).Should().Be((true, false));

        await TickSecondsAsync(2);
        (first.GetState(), second.GetState()).Should().Be((28, 58), "the first counts on");

        // The first counter's hold and reset are its own. By hand a counter is reset held.
        await first.OnUseAsync(Owner, 0, Ct);
        (Game.IsGameRunning, Game.IsGamePaused).Should().Be((true, false));

        await first.OnUseAsync(Owner, 2, Ct);
        Game.IsGameRunning.Should().BeTrue("only the owner's reset ends the game");

        await second.OnUseAsync(Owner, 0, Ct);
        await second.OnUseAsync(Owner, 2, Ct);
        Game.IsGameRunning.Should().BeFalse();
    }

    [Fact]
    public async Task A_counter_that_does_not_own_the_game_runs_out_without_ending_it()
    {
        var first = AddTimer(FIRST, seconds: 3);
        var second = AddTimer(SECOND, seconds: 60);

        await first.OnUseAsync(Owner, 0, Ct);
        await second.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(4);

        first.GetState().Should().Be(0);
        Game.IsGameRunning.Should().BeTrue("the counter that ran out no longer owned the game");
        second.ClockState.Should().Be(WiredClockState.Running);
    }

    [Fact]
    public async Task The_owner_running_out_ends_the_game_and_leaves_another_counter_counting()
    {
        var first = AddTimer(FIRST, seconds: 60);
        var second = AddTimer(SECOND, seconds: 3);

        await first.OnUseAsync(Owner, 0, Ct);
        await second.OnUseAsync(Owner, 0, Ct);
        await TickSecondsAsync(4);

        Game.IsGameRunning.Should().BeFalse();
        second.ClockState.Should().Be(WiredClockState.Paused, "as the official counter shows");
        first.ClockState.Should().Be(WiredClockState.Running, "the game was no longer its own");
        first.GetState().Should().Be(56);
    }

    [Fact]
    public async Task Picking_up_the_owner_ends_the_game_even_while_it_holds_it()
    {
        var counter = AddTimer(FIRST, seconds: 30);

        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnPickupAsync(Owner, Ct);

        (Game.IsGameRunning, Game.IsGamePaused).Should().Be((false, false));
    }

    [Fact]
    public async Task A_wired_game_counter_holds_the_game_it_owns_and_goes_on_with_it()
    {
        var counter = (FurnitureCounterClockLogic)
            _room
                .AddFloorItem(FIRST, 8, 1, "wf_game_upcounter1", createLogic: (s, c) =>
                    new FurnitureGameCounterLogic(s, c)
                )
                .Logic;

        await counter.OnUseAsync(Owner, 0, Ct);
        await Game.GiveScoreAsync(GameTeamType.Green, 2, default, default, 0, Ct);
        await counter.OnUseAsync(Owner, 0, Ct);

        (Game.IsGameRunning, Game.IsGamePaused).Should().Be((true, true));

        await counter.OnUseAsync(Owner, 0, Ct);

        (Game.IsGameRunning, Game.IsGamePaused).Should().Be((true, false));
        Game.GetScore(GameTeamType.Green).Should().Be(2, "the same game goes on");

        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnUseAsync(Owner, 2, Ct);

        Game.IsGameRunning.Should().BeFalse("the owner's reset ends the game");
    }

    // Wired on a Banzai game: a locked tile's point is a score like any other.
    [Fact]
    public async Task Locking_a_Banzai_tile_fires_Score_Achieved_and_a_held_game_fires_nothing()
    {
        var avatar = _room.Enter(PLAYER, 1, 1);
        var counter = AddTimer(FIRST, seconds: 30);
        AddTile(TILE, 2, 1);
        await JoinBlueAsync();
        var achieved = await BuildTriggerAsync<WiredTriggerScoreAchieved>(
            "wf_trg_score_achieved",
            4,
            60,
            [1, 0]
        );

        await counter.OnUseAsync(Owner, 0, Ct);
        await counter.OnUseAsync(Owner, 0, Ct);
        await StepOnTileAsync(avatar, times: 3);

        (Game.GetScore(GameTeamType.Blue), achieved.Logic.GetState())
            .Should()
            .Be((0, 0), "the game is held");

        await counter.OnUseAsync(Owner, 0, Ct);
        await StepOnTileAsync(avatar, times: 3);

        StateOf(TILE).Should().Be("11", "locked for blue");
        (Game.GetScore(GameTeamType.Blue), achieved.Logic.GetState()).Should().Be((1, 1));
    }

    [Fact]
    public async Task Game_Starts_and_Game_Ends_follow_the_counter_that_owns_the_game()
    {
        var first = AddTimer(FIRST, seconds: 30);
        var second = AddTimer(SECOND, seconds: 60);
        var starts = await BuildTriggerAsync<WiredTriggerGameStarts>("wf_trg_game_starts", 4, 60);
        var ends = await BuildTriggerAsync<WiredTriggerGameEnds>("wf_trg_game_ends", 5, 70);

        await first.OnUseAsync(Owner, 0, Ct);
        await WiredTickAsync();
        (starts.Logic.GetState(), ends.Logic.GetState()).Should().Be((1, 0));

        // Held and gone on with: the same game, neither trigger.
        await first.OnUseAsync(Owner, 0, Ct);
        await first.OnUseAsync(Owner, 0, Ct);
        await WiredTickAsync();
        (starts.Logic.GetState(), ends.Logic.GetState()).Should().Be((1, 0));

        // Taken over: it starts again and nothing ended.
        await second.OnUseAsync(Owner, 0, Ct);
        await WiredTickAsync();
        (starts.Logic.GetState(), ends.Logic.GetState()).Should().Be((0, 0));

        await first.OnUseAsync(Owner, 0, Ct);
        await first.OnUseAsync(Owner, 2, Ct);
        await WiredTickAsync();
        ends.Logic.GetState().Should().Be(0, "the first counter owns no game");

        await second.OnUseAsync(Owner, 0, Ct);
        await second.OnUseAsync(Owner, 2, Ct);
        await WiredTickAsync();
        ends.Logic.GetState().Should().Be(1);
    }

    private FurnitureGameTimerLogic AddTimer(int id, int seconds)
    {
        var item = _room.AddFloorItem(
            id,
            8,
            id - FIRST + 2,
            FurnitureGameTimerLogic.LOGIC_NAME,
            className: "bb_counter",
            createLogic: (s, c) => new FurnitureGameTimerLogic(s, c)
        );
        var timer = (FurnitureGameTimerLogic)item.Logic;

        timer.AdjustAsync(WiredOperatorType.Set, seconds * 2, Ct).GetAwaiter().GetResult();

        return timer;
    }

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

    private Task<bool> JoinBlueAsync() =>
        Game.JoinTeamAsync((RoomObjectId)PLAYER, GameTeamType.Blue, WiredTeamType.BattleBanzai, Ct);

    // A lone stack on (x, 0): the trigger toggles a pad of its own.
    private async Task<IRoomFloorItem> BuildTriggerAsync<T>(
        string name,
        int x,
        int boxId,
        int[]? intParams = null
    )
        where T : FurnitureWiredLogic
    {
        var pad = _room.AddFloorItem(boxId + 1, 6, x);

        _room.AddBox<T>(boxId, x, 0, name);
        _room.AddBox<WiredActionToggleItemState>(boxId + 2, x, 0, "wf_act_toggle_state");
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
                StackIds = [_room.Map.ToIdx(x, 0)],
            },
            Ct
        );
        await WiredTickAsync();

        return pad;
    }

    private string StateOf(int id) => _room.FloorItem(id).Logic.StuffData.GetLegacyString();

    /// <summary>The room's time goes on, its timers run every 250 ms as it does.</summary>
    private async Task TickSecondsAsync(int seconds)
    {
        var timers = _room.Harness.Module<RoomTimerSystem>();

        for (var i = 0; i < seconds * 4; i++)
        {
            _room.Clock.AdvanceMs(250);
            await timers.ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
        }
    }

    private async Task WiredTickAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            _wiredNow += 1_000;
            await Wired.ProcessWiredAsync(_wiredNow, dormant: false, Ct);
        }
    }

    private async Task StepOnTileAsync(RoomPlayerAvatar avatar, int times)
    {
        for (var step = 0; step < times; step++)
        {
            await WalkToAsync(avatar, 2, 1);
            await WalkToAsync(avatar, 1, 1);
        }

        await WiredTickAsync();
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
}
