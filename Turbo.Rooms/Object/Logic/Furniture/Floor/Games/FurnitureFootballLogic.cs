using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The football (<c>fball_ball</c> and its numbered kinds). It is played with no game and no
/// counter (checked on Habbo by hand 2026-12-11, <c>docs/room-games.md</c>). How it moves is
/// Arcturus Morningstar's (<c>InteractionFootball</c>, <c>InteractionPushable</c>,
/// <c>KickBallAction</c>), an inference throughout, with no official capture:
/// <list type="bullet">
/// <item>A walk that ends on the ball kicks it <see cref="KICK_STEPS"/> tiles the way the walker
/// goes; a walk through it rolls it one tile on, a dribble.</item>
/// <item>Stepping off a ball one stands on sends it the other way: <see cref="KICK_STEPS"/>
/// tiles for a single step, one for a longer walk.</item>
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
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureFootballLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureRollingLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "football";

    public const int KICK_STEPS = 6;
    public const int USE_STEPS = 4;
    public const int DRIBBLE_STEPS = 1;
    public const int FAST_STEP_MS = 125;
    public const int SLOW_STEP_MS = 500;
    public const double MAX_RISE = 1.65;

    /// <summary>The steps of a roll that come fast, when it has more than these.</summary>
    private const int FAST_STEPS = 4;

    /// <summary>Out of ten, how often an avatar in the ball's way stops it.</summary>
    private const int STOPPED_BY_AVATAR_IN_TEN = 7;

    private const string GOAL_SCORED = "footballgoalscored";
    private const string GOAL_SCORED_IN_ROOM = "footballgoalscoredinroom";

    private readonly Random _random = Random.Shared;

    /// <summary>The roll under way is more than a dribble: it turns where a dribble stops.</summary>
    private bool _isKick;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override bool CanToggle() => false;

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (!AvatarModule.TryGetAvatar(ctx.ObjectId, out var avatar))
            return;

        // The step onto the ball is starting: the avatar still stands on the tile it comes from.
        var direction = (
            Math.Sign(_ctx.RoomObject.X - avatar.X),
            Math.Sign(_ctx.RoomObject.Y - avatar.Y)
        );

        if (direction == (0, 0))
            return;

        var endsHere = avatar.GoalTileId == MapModule.ToIdx(_ctx.RoomObject.X, _ctx.RoomObject.Y);

        Kick(ctx.ObjectId, direction, endsHere ? KICK_STEPS : DRIBBLE_STEPS);
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        if (IsRolling || !AvatarModule.TryGetAvatar(ctx.ObjectId, out var avatar))
            return;

        var next = avatar.NextTileId;
        var direction = (
            Math.Sign(_ctx.RoomObject.X - MapModule.GetX(next)),
            Math.Sign(_ctx.RoomObject.Y - MapModule.GetY(next))
        );

        Kick(ctx.ObjectId, direction, avatar.GoalTileId == next ? KICK_STEPS : DRIBBLE_STEPS);
    }

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            return Task.CompletedTask;

        if (
            Math.Abs(player.X - _ctx.RoomObject.X) > 1
            || Math.Abs(player.Y - _ctx.RoomObject.Y) > 1
        )
            return Task.CompletedTask;

        Kick(player.ObjectId, MapModule.GetDirectionOffset(player.Rotation), USE_STEPS);

        return Task.CompletedTask;
    }

    private void Kick(RoomObjectId kickerId, (int X, int Y) direction, int steps)
    {
        _isKick = steps > DRIBBLE_STEPS;

        Roll(kickerId, direction, steps, 0);
    }

    protected override bool CanRollTo(int x, int y, (int X, int Y) direction)
    {
        var ball = (IRoomFloorItem)_ctx.RoomObject;

        if (!FurniModule.CanPlaceFloorItem(ball, x, y, ball.Rotation))
            return false;

        if (MapModule.GetTileHeight(MapModule.ToIdx(x, y)) - ball.Z > MAX_RISE)
            return false;

        return GoalAt(x, y) is not { } goal
            || goal.Covers(ball.X, ball.Y)
            || goal.Admits(direction);
    }

    protected override IEnumerable<(int X, int Y)> TurnsFrom((int X, int Y) direction)
    {
        // A dribble stops at what it meets.
        if (!_isKick)
            return [];

        if (direction.X == 0 || direction.Y == 0)
            return [(-direction.X, -direction.Y)];

        return
        [
            (-direction.X, direction.Y),
            (direction.X, -direction.Y),
            (-direction.X, -direction.Y),
        ];
    }

    protected override int DelayAfterStepMs(int step, int steps) =>
        steps > FAST_STEPS && step <= FAST_STEPS ? FAST_STEP_MS : SLOW_STEP_MS;

    protected override bool IsStoppedBy(int x, int y) =>
        AvatarModule.GetAvatarsOnTile(MapModule.ToIdx(x, y)).Any()
        && _random.Next(10) < STOPPED_BY_AVATAR_IN_TEN;

    protected override async Task OnStepAsync(int step, int steps, CancellationToken ct)
    {
        var speed = SLOW_STEP_MS / DelayAfterStepMs(step, steps);
        var frame = steps + 1 - step;

        // Sent with the move: the ObjectUpdate carries the item's data.
        await SetStateAsync(speed * 10 + frame, refresh: false);
    }

    protected override async Task OnRolledAsync((int X, int Y) from, CancellationToken ct)
    {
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

        await AvatarModule.SetAvatarExpressionAsync(KickerId, AvatarExpressionType.Wave, ct);

        if (AvatarModule.TryGetAvatar(KickerId, out var kicker) && kicker is IRoomPlayer player)
            RecordGoalAsync(player.PlayerId)
                .LogAndForget(
                    Logger,
                    "record player {PlayerId}'s football goal in room {RoomId}",
                    player.PlayerId,
                    _roomGrain.RoomId
                );
    }

    protected override Task OnStoppedAsync(CancellationToken ct) =>
        GetState() == 0 ? Task.CompletedTask : SetStateAsync(0);

    private FurnitureFootballGoalLogic? GoalAt(int x, int y) =>
        FurniModule
            .Items.Select(item => item.Logic)
            .OfType<FurnitureFootballGoalLogic>()
            .FirstOrDefault(goal => goal.Covers(x, y));

    /// <summary>
    /// "For scoring %limit% goals" for the kicker, and "for goals scored in your room" for the
    /// room's owner when someone else scored (Arcturus's <c>FootballGame.onScore</c>). The room
    /// does not wait for the write.
    /// </summary>
    private async Task RecordGoalAsync(PlayerId scorerId)
    {
        await using var db = await _roomGrain._dbCtxFactory.CreateDbContextAsync(
            CancellationToken.None
        );
        var now = UtcNow.UtcDateTime;

        Record(scorerId, GOAL_SCORED);

        if (State.RoomSnapshot?.OwnerId is { Value: > 0 } ownerId && ownerId != scorerId)
            Record(ownerId, GOAL_SCORED_IN_ROOM);

        await db.SaveChangesAsync(CancellationToken.None);

        void Record(PlayerId playerId, string achievement) =>
            _roomGrain._achievementFacts.Record(
                db,
                playerId,
                new()
                {
                    Source = AchievementSources.FOOTBALL_GOAL,
                    Value = achievement,
                    OperationId = Guid.NewGuid().ToString("N"),
                    OccurredAtUtc = now,
                }
            );
    }
}
