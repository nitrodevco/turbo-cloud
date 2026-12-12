using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A furni that rolls when it is kicked, the client's <c>furniture_pushable</c>: the footballs
/// (<c>fball_ball</c> and its numbered kinds), the ice hockey puck (<c>es_puck</c>), the Battle
/// Banzai puck (<c>bb_puck</c>), the beach ball (<c>bw_bball</c>) and the furni that are a
/// football under another look (<c>yarn</c>, <c>wildwest_weed</c>, <c>xmas_c18_snowfootball</c>,
/// <c>wisp_c23_lilwisp</c>, <c>disco_c26_glitterball</c>). It goes one tile at a time on the
/// room's timers, turns when its way is shut and stops when no way is open.
/// <para>
/// What differs between them is their definition's. A kick sends it the tiles its custom params
/// start with ("6,1,0.5,0.5" a football, "9,0,0.2,0.8" the hockey puck, "4,1,0.5,0.1" the beach
/// ball: an inference, the 6 being Arcturus Morningstar's football kick; what the other numbers
/// mean is not known and they are not read), <see cref="DEFAULT_KICK_TILES"/> with none. The
/// Banzai puck is told by its extra data (<see cref="PushableData"/>).
/// </para>
/// <para>
/// A football is played with no game and no counter (checked on Habbo by hand 2026-12-11,
/// <c>docs/room-games.md</c>). How it moves is Arcturus Morningstar's
/// (<c>InteractionFootball</c>, <c>InteractionPushable</c>, <c>KickBallAction</c>), an inference
/// throughout, with no official capture:
/// </para>
/// <list type="bullet">
/// <item>A walk that ends on the ball kicks it the way the walker goes; a walk through it rolls
/// it one tile on, a dribble.</item>
/// <item>Stepping off a ball one stands on sends it the other way: a kick for a single step, one
/// tile for a longer walk.</item>
/// <item>A use from a tile beside it rolls it <see cref="USE_STEPS"/> tiles the way the user
/// faces.</item>
/// <item>The first four steps of a roll longer than four tiles come <see cref="FAST_STEP_MS"/>
/// apart, every other step <see cref="SLOW_STEP_MS"/>.</item>
/// <item>A wall, furni nothing stacks on, a surface more than <see cref="MAX_RISE"/> above it and
/// the back or side of a goal turn it: straight back from a straight roll, to a mirrored
/// diagonal from a diagonal one. A dribble does not turn; it stops. An avatar in its way stops
/// it 7 times in 10.</item>
/// </list>
/// Unlike Arcturus, a walk of any length that ends on the ball kicks it (there only a walk of one
/// tile does), and a ball closed in stops (there it turns without end).
/// Its state is the client's (<c>FurniturePushableLogic.as</c>, WIN63-202407091256): the tens
/// are how many times faster than 500 ms a tile it slides, the ones the frame it shows. Arcturus
/// sends 6 down to 1, which that client reads as speed 0; a step's state here is the speed that
/// matches its delay and Arcturus's count as the frame.
/// <para>
/// The Banzai puck as Habbo plays it (official client capture 2026-10-26, session 012541
/// t 1465.6-1466.8, 1500.1-1500.6, 1546.6-1547.6; 3/3 kicks): a player walking onto it kicks it
/// on in the way they walk, one tile at a time (an ObjectUpdate each, ~100-170 ms apart); off a
/// wall, the void or a player it comes straight back the way it came; it may leave the field and
/// stop on other furni. Each Banzai tile it lands on is one step of the kicker's team, sent on
/// the room's next 500 ms beat, and so is the tile it was kicked from. Its own state stays 0.
/// Inference: it goes the 6 tiles its custom params start with, as every pushable does (the
/// captured kicks went 5, 5 and 4), at an even 150 ms, its extra data's, and a diagonal kick
/// that meets a wall comes back diagonally (the one capture slid along it instead).
/// </para>
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurniturePushableLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    // The client's logic name without its "furniture_", so the gamedata import gives it to
    // every furniture_pushable it makes.
    public const string LOGIC_NAME = "pushable";

    /// <summary>The tiles of a kick for a definition whose custom params name none.</summary>
    public const int DEFAULT_KICK_TILES = 6;

    public const int USE_STEPS = 4;
    public const int DRIBBLE_STEPS = 1;
    public const int FAST_STEP_MS = 125;
    public const int SLOW_STEP_MS = 500;
    public const double MAX_RISE = 1.65;

    /// <summary>The steps of a roll that come fast, when it has more than these.</summary>
    private const int FAST_STEPS = 4;

    /// <summary>Out of ten, how often an avatar in a football's way stops it.</summary>
    private const int STOPPED_BY_AVATAR_IN_TEN = 7;

    private const string GOAL_SCORED = "footballgoalscored";
    private const string GOAL_SCORED_IN_ROOM = "footballgoalscoredinroom";

    // A field, so a test can script the roll (RoomSetup.UseRandom).
    private readonly Random _random = Random.Shared;

    /// <summary>How its definition says it is played; read once.</summary>
    private PushableData? _data;

    /// <summary>The tiles of a kick; read once.</summary>
    private int? _kickTiles;

    private (int X, int Y) _direction;
    private int _steps;
    private int _stepsLeft;

    /// <summary>The roll under way is more than a dribble: it turns where a dribble stops.</summary>
    private bool _isKick;

    /// <summary>The avatar whose kick it rolls from.</summary>
    private RoomObjectId _kickerId;

    /// <summary>It has steps of a kick still to take.</summary>
    public bool IsRolling => _stepsLeft > 0;

    private PushableData Data =>
        _data ??= FurnitureExtraDataSections.Read<PushableData>(
            _ctx.RoomObject.ExtraData,
            _ctx.Definition.ExtraData,
            PushableData.SECTION,
            Logger
        ) ?? new PushableData();

    /// <summary>
    /// The tiles a kick sends it: the first number of its definition's custom params, else
    /// <see cref="DEFAULT_KICK_TILES"/>.
    /// </summary>
    private int KickTiles =>
        _kickTiles ??=
            int.TryParse(
                (_ctx.Definition.CustomParams ?? string.Empty).Split(',')[0].Trim(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var listed
            )
            && listed > 0
                ? listed
                : DEFAULT_KICK_TILES;

    public override FurnitureUsageType GetUsagePolicy() =>
        Data.PlaysBanzai ? FurnitureUsageType.Nobody : FurnitureUsageType.Everybody;

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (!AvatarModule.TryGetAvatar(ctx.ObjectId, out var avatar))
            return;

        // The step onto it is starting: the avatar still stands on the tile it comes from.
        var direction = (
            Math.Sign(_ctx.RoomObject.X - avatar.X),
            Math.Sign(_ctx.RoomObject.Y - avatar.Y)
        );

        if (Data.PlaysBanzai)
        {
            if (direction == (0, 0))
                direction = MapModule.GetDirectionOffset(avatar.Rotation);

            if (direction == (0, 0))
                return;

            Roll(ctx.ObjectId, direction, KickTiles);

            // The tile it was kicked from went with the kicker's step (t 1466.06, 1500.05).
            await StepBanzaiTileAsync(ct);
            await GameSystem.SendGameFurniAsync(ct);

            return;
        }

        if (direction == (0, 0))
            return;

        var endsHere = avatar.GoalTileId == _ctx.GetTileIdx();

        Roll(ctx.ObjectId, direction, endsHere ? KickTiles : DRIBBLE_STEPS);
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        if (
            Data.PlaysBanzai
            || IsRolling
            || !AvatarModule.TryGetAvatar(ctx.ObjectId, out var avatar)
        )
            return;

        var next = avatar.NextTileId;

        // Moved off without a step (a wired teleport, a bot picked up): nothing kicks the ball.
        if (next < 0)
            return;

        var direction = (
            Math.Sign(_ctx.RoomObject.X - MapModule.GetX(next)),
            Math.Sign(_ctx.RoomObject.Y - MapModule.GetY(next))
        );

        Roll(ctx.ObjectId, direction, avatar.GoalTileId == next ? KickTiles : DRIBBLE_STEPS);
    }

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (Data.PlaysBanzai || !AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            return Task.CompletedTask;

        if (
            Math.Abs(player.X - _ctx.RoomObject.X) > 1
            || Math.Abs(player.Y - _ctx.RoomObject.Y) > 1
        )
            return Task.CompletedTask;

        Roll(player.ObjectId, MapModule.GetDirectionOffset(player.Rotation), USE_STEPS);

        return Task.CompletedTask;
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        _stepsLeft = 0;

        return base.OnPickupAsync(ctx, ct);
    }

    /// <summary>
    /// Sets it rolling <paramref name="steps"/> tiles; a roll under way is replaced. The first
    /// step comes at once, or after the step time of its own when it has one.
    /// </summary>
    private void Roll(RoomObjectId kickerId, (int X, int Y) direction, int steps)
    {
        if (steps <= 0 || direction == (0, 0))
            return;

        _kickerId = kickerId;
        _direction = direction;
        _steps = steps;
        _stepsLeft = steps;
        _isKick = steps > DRIBBLE_STEPS;

        TimerSystem.Schedule(_ctx.ObjectId, Data.StepMs ?? 0, MoveAsync);
    }

    /// <summary>Whether it may roll onto a tile, going <paramref name="direction"/>.</summary>
    private bool CanRollTo(int x, int y, (int X, int Y) direction)
    {
        var ball = _ctx.RoomObject;

        // The puck rolls over the field, whose tiles take nothing stacked on them (bb_patch1 is
        // not stackable), and an avatar is a wall to it.
        if (Data.PlaysBanzai)
            return FurniModule.CanPlaceFloorItem(ball, x, y, ball.Rotation, item =>
                    item.Logic is FurnitureBattleBanzaiTileLogic
                ) && !AvatarModule.GetAvatarsOnTile(MapModule.ToIdx(x, y)).Any();

        if (!FurniModule.CanPlaceFloorItem(ball, x, y, ball.Rotation))
            return false;

        if (MapModule.GetTileHeight(MapModule.ToIdx(x, y)) - ball.Z > MAX_RISE)
            return false;

        return GoalAt(x, y) is not { } goal
            || goal.Covers(ball.X, ball.Y)
            || goal.Admits(direction);
    }

    /// <summary>The ways it tries, in order, when <paramref name="direction"/> is shut.</summary>
    private IEnumerable<(int X, int Y)> TurnsFrom((int X, int Y) direction)
    {
        // A dribble stops at what it meets.
        if (!_isKick)
            return [];

        // Straight back the way it came: every roll of the puck, a straight one of a football.
        if (Data.PlaysBanzai || direction.X == 0 || direction.Y == 0)
            return [(-direction.X, -direction.Y)];

        return
        [
            (-direction.X, direction.Y),
            (direction.X, -direction.Y),
            (-direction.X, -direction.Y),
        ];
    }

    /// <summary>How long after step <paramref name="step"/> of <paramref name="steps"/> the next comes.</summary>
    private int DelayAfterStepMs(int step, int steps) =>
        Data.StepMs ?? (steps > FAST_STEPS && step <= FAST_STEPS ? FAST_STEP_MS : SLOW_STEP_MS);

    /// <summary>Whether an avatar on the tile ahead ends the roll where it is.</summary>
    private bool IsStoppedBy(int x, int y) =>
        AvatarModule.GetAvatarsOnTile(MapModule.ToIdx(x, y)).Any()
        && _random.Next(10) < STOPPED_BY_AVATAR_IN_TEN;

    private bool CanGo((int X, int Y) direction) =>
        CanRollTo(_ctx.RoomObject.X + direction.X, _ctx.RoomObject.Y + direction.Y, direction);

    private async Task MoveAsync(CancellationToken ct)
    {
        if (_stepsLeft <= 0)
            return;

        if (!CanGo(_direction))
        {
            var turns = TurnsFrom(_direction).Where(CanGo).ToList();

            if (turns.Count == 0)
            {
                await StopAsync(ct);

                return;
            }

            _direction = turns[0];
        }

        var from = (_ctx.RoomObject.X, _ctx.RoomObject.Y);
        var (x, y) = (from.X + _direction.X, from.Y + _direction.Y);

        if (IsStoppedBy(x, y))
        {
            await StopAsync(ct);

            return;
        }

        var step = _steps - _stepsLeft + 1;
        var delay = DelayAfterStepMs(step, _steps);

        _stepsLeft--;

        // At the football's speeds it shows how fast it slides and its frame, sent with the
        // move: the ObjectUpdate carries the item's data.
        if (Data.StepMs is null)
            await SetStateAsync(SLOW_STEP_MS / delay * 10 + _steps + 1 - step, refresh: false);

        if (
            !await FurniModule.MoveFloorItemAsync(
                ActionContext.System,
                _ctx.RoomObject,
                MapModule.ToIdx(x, y),
                null,
                null,
                announce: true,
                ct
            )
        )
        {
            await StopAsync(ct);

            return;
        }

        await OnRolledAsync(from, ct);

        TimerSystem.Schedule(_ctx.ObjectId, delay, _stepsLeft > 0 ? MoveAsync : StopAsync);
    }

    /// <summary>The roll is over: its last step is done, or no way was open.</summary>
    private Task StopAsync(CancellationToken ct)
    {
        _stepsLeft = 0;

        return GetState() == 0 ? Task.CompletedTask : SetStateAsync(0);
    }

    /// <summary>It moved a tile, from <paramref name="from"/>.</summary>
    private async Task OnRolledAsync((int X, int Y) from, CancellationToken ct)
    {
        if (Data.PlaysBanzai)
        {
            await StepBanzaiTileAsync(ct);

            GameSystem.SendGameFurniOnBeat();

            return;
        }

        var ball = _ctx.RoomObject;

        if (GoalAt(ball.X, ball.Y) is not { } goal || goal.Covers(from.X, from.Y))
            return;

        foreach (
            var board in FurniModule
                .Items.Select(item => item.Logic)
                .OfType<FurnitureFootballScoreLogic>()
                .Where(board => board.Team == goal.Team)
                .ToList()
        )
            await board.AddGoalAsync();

        await AvatarModule.SetAvatarExpressionAsync(_kickerId, AvatarExpressionType.Wave, ct);

        // "For scoring %limit% goals" for the kicker, and "for goals scored in your room" for
        // the room's owner when someone else scored (Arcturus's FootballGame.onScore).
        if (
            !AvatarModule.TryGetAvatar(_kickerId, out var kicker)
            || kicker is not IRoomPlayer player
        )
            return;

        var ownerId = State.RoomSnapshot?.OwnerId ?? default;

        GameSystem.RecordFacts(
            (player.PlayerId, AchievementSources.ROOM_GAME_ACTION, GOAL_SCORED, 1),
            (
                ownerId,
                AchievementSources.ROOM_GAME_ACTION,
                GOAL_SCORED_IN_ROOM,
                ownerId == player.PlayerId ? 0 : 1
            )
        );
    }

    /// <summary>The kicker's step on the Banzai tile under the puck, if there is one.</summary>
    private async Task StepBanzaiTileAsync(CancellationToken ct)
    {
        var tile = FurniModule
            .Items.OfType<IRoomFloorItem>()
            .Where(item => item.X == _ctx.RoomObject.X && item.Y == _ctx.RoomObject.Y)
            .Select(item => item.Logic)
            .OfType<FurnitureBattleBanzaiTileLogic>()
            .FirstOrDefault();

        if (tile is null)
            return;

        await tile.StepAsync(_kickerId, ct);
    }

    private FurnitureFootballGoalLogic? GoalAt(int x, int y) =>
        FurniModule
            .Items.Select(item => item.Logic)
            .OfType<FurnitureFootballGoalLogic>()
            .FirstOrDefault(goal => goal.Covers(x, y));
}
