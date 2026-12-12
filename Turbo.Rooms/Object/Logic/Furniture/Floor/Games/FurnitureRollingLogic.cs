using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A furni that rolls when it is kicked: the Battle Banzai puck and the football. It goes one
/// tile at a time on the room's timers, turns when its way is shut and stops when no way is
/// open. What it may roll onto, how it turns, how long a step takes and what a step does are the
/// kind's own. The puck's and the ball's moves were going to be two copies of one loop.
/// </summary>
public abstract class FurnitureRollingLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    private (int X, int Y) _direction;
    private int _steps;
    private int _stepsLeft;

    /// <summary>The avatar whose kick it rolls from.</summary>
    protected RoomObjectId KickerId { get; private set; }

    /// <summary>It has steps of a kick still to take.</summary>
    public bool IsRolling => _stepsLeft > 0;

    /// <summary>
    /// Sets it rolling <paramref name="steps"/> tiles, the first after
    /// <paramref name="delayMs"/>. A roll under way is replaced.
    /// </summary>
    protected void Roll(RoomObjectId kickerId, (int X, int Y) direction, int steps, int delayMs)
    {
        if (steps <= 0 || direction == (0, 0))
            return;

        KickerId = kickerId;
        _direction = direction;
        _steps = steps;
        _stepsLeft = steps;

        TimerSystem.Schedule(_ctx.ObjectId, delayMs, MoveAsync);
    }

    /// <summary>Whether it may roll onto a tile, going <paramref name="direction"/>.</summary>
    protected abstract bool CanRollTo(int x, int y, (int X, int Y) direction);

    /// <summary>The ways it tries, in order, when <paramref name="direction"/> is shut.</summary>
    protected abstract IEnumerable<(int X, int Y)> TurnsFrom((int X, int Y) direction);

    /// <summary>How long after step <paramref name="step"/> of <paramref name="steps"/> the next comes.</summary>
    protected abstract int DelayAfterStepMs(int step, int steps);

    /// <summary>Whether something on the tile ahead ends the roll where it is.</summary>
    protected virtual bool IsStoppedBy(int x, int y) => false;

    /// <summary>A step is about to be taken: what it shows as it moves.</summary>
    protected virtual Task OnStepAsync(int step, int steps, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>It moved a tile, from <paramref name="from"/>.</summary>
    protected virtual Task OnRolledAsync((int X, int Y) from, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>The roll is over: its last step is done, or no way was open.</summary>
    protected virtual Task OnStoppedAsync(CancellationToken ct) => Task.CompletedTask;

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        _stepsLeft = 0;

        return base.OnPickupAsync(ctx, ct);
    }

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

        _stepsLeft--;

        await OnStepAsync(step, _steps, ct);

        if (
            !await FurniModule.MoveFloorItemAsync(
                ActionContext.System,
                (IRoomFloorItem)_ctx.RoomObject,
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

        TimerSystem.Schedule(
            _ctx.ObjectId,
            DelayAfterStepMs(step, _steps),
            _stepsLeft > 0 ? MoveAsync : StopAsync
        );
    }

    private Task StopAsync(CancellationToken ct)
    {
        _stepsLeft = 0;

        return OnStoppedAsync(ct);
    }
}
