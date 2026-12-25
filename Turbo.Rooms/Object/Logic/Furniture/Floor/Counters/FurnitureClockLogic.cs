using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;

/// <summary>
/// What every counter does alike, counting up (<see cref="FurnitureCounterClockLogic"/>) or down
/// (<see cref="FurnitureGameTimerLogic"/>): it holds its time in half seconds, counts one on each
/// 500 ms beat of the room, shows the whole seconds and tells wired of each one it counted. The
/// first beat after a start is half a second already: a counter that counts up showed "1" 597 to
/// 876 ms after five Control Clock starts, each on the beat the walking avatar's status updates
/// kept (official client capture 2026-10-16), and a Banzai counter started at 600 showed 599 on
/// the next beat, 126 to 456 ms after the start, and 598 a second later (2026-12-24,
/// qlab-ctx32 s0 to s8).
/// <para>
/// Control Clock and a hand do the same to both (official client capture 2026-12-24, qlab-ctx30,
/// ctx32, ctx33 and ctx36, a Battle Banzai counter and a Wired Game Counter; for the counter that
/// counts up also 2026-10-24 and 25, wired matrix action.28.R2 to R8, trigger.9.R1 and B1):
/// <list type="bullet">
/// <item>Start is a new game: a counter running, held or stopped goes back to the time it rests
/// at, and one at rest starts from what it shows. A game it owns ends first, Game Ends and Game
/// Starts both firing.</item>
/// <item>Pause holds the time and the game, and resume goes on with both.</item>
/// <item>Stop ends the game, running or held, and keeps the time. A resume or a use then counts on
/// from there for no game: no Game Starts, no lit tile. So does one whose game its last tile
/// ended.</item>
/// <item>Reset ends the game and puts the counter to rest.</item>
/// <item>At rest, stop, pause, resume and reset do nothing.</item>
/// <item>By hand a use starts, holds and goes on in turn, and a reset does nothing while the
/// counter runs.</item>
/// <item>Toggle Furni State starts a counter that does not run, as Control Clock's Start does, and
/// leaves one that runs alone; a write to <c>@state</c> does nothing (2026-12-25, qlab-ctx35 and
/// ctx44).</item>
/// </list>
/// </para>
/// </summary>
public abstract class FurnitureClockLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IWiredClock
{
    // When the next half second is due. Each tick is scheduled from this, not from when the room
    // tick got round to running the last one, so that lateness does not add up: rescheduling
    // 500 ms after each late run made a counter's second last ~1.1 s on a local server.
    private long _nextHalfSecondAtMs;

    public int HalfSeconds { get; protected set; }

    public bool IsRunning { get; private set; }

    /// <summary>Whether it was started since it was last at rest.</summary>
    protected bool IsStarted { get; set; }

    public WiredClockState ClockState =>
        IsRunning ? WiredClockState.Running
        : IsStarted ? WiredClockState.Paused
        : WiredClockState.Initial;

    public abstract bool IsGameAware { get; }

    /// <summary>What a beat adds to the time: 1 counting up, -1 counting down.</summary>
    protected abstract int HalfSecondsPerBeat { get; }

    /// <summary>The time it rests at: 0 counting up, the time chosen for the game counting down.</summary>
    protected abstract int RestHalfSeconds { get; }

    /// <summary>Whether there is time to count: a counter that ran down to 0 has none.</summary>
    protected virtual bool HasTimeLeft => true;

    /// <summary>What the furni's state shows: the whole seconds, which the client draws as MM:SS.</summary>
    protected virtual int ShownState => HalfSeconds / 2;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    // Its state is its time, which only counting, Control Clock and Adjust Clock change.
    public override bool CanChangeState() => false;

    public Task ControlAsync(WiredClockControlType control, CancellationToken ct) =>
        control switch
        {
            WiredClockControlType.Start => StartAsync(ct),
            WiredClockControlType.Stop => StopAsync(ct),
            WiredClockControlType.Reset => IsStarted ? ResetAsync(ct) : Task.CompletedTask,
            WiredClockControlType.Pause => HoldAsync(ct),
            WiredClockControlType.Resume => IsStarted ? GoOnAsync(ct) : Task.CompletedTask,
            _ => Task.CompletedTask,
        };

    /// <summary>The game this counter owned ended: it holds where it is.</summary>
    public Task OnGameEndedAsync(CancellationToken ct)
    {
        Halt();

        return Task.CompletedTask;
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!await HasRightsAsync(ctx))
            return;

        if (param == CounterClockUses.RESET)
        {
            if (!IsRunning)
                await ResetByHandAsync(ct);
        }
        else if (IsRunning)
            await HoldAsync(ct);
        else
            await GoOnOrStartAsync(ct);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        await StopAsync(ct);

        await base.OnPickupAsync(ctx, ct);
    }

    protected virtual Task ResetByHandAsync(CancellationToken ct) =>
        ControlAsync(WiredClockControlType.Reset, ct);

    /// <summary>A use of a counter that does not run: it goes on from its time, or starts.</summary>
    protected Task GoOnOrStartAsync(CancellationToken ct) =>
        IsStarted && HasTimeLeft ? GoOnAsync(ct) : StartAsync(ct);

    /// <summary>Starts counting, and a game when this counter runs one.</summary>
    private async Task StartAsync(CancellationToken ct)
    {
        await StopAsync(ct);

        if (IsStarted || !HasTimeLeft)
        {
            // From 0 a timer shows its time first (session 012541 t 1444.7: "300", then the start).
            HalfSeconds = RestHalfSeconds;

            await PublishAsync(ct, reached: false);
        }

        Run();
        Show();

        if (IsGameAware)
            await GameSystem.StartGameAsync(_ctx.ObjectId, ct);
    }

    /// <summary>Stops counting where it is. The game is held with it when this counter owns it.</summary>
    private async Task HoldAsync(CancellationToken ct)
    {
        if (!IsRunning)
            return;

        Halt();
        Show();

        await GameSystem.PauseGameAsync(_ctx.ObjectId, ct);
    }

    /// <summary>Counts on from where it is, with the game it holds or for none.</summary>
    private async Task GoOnAsync(CancellationToken ct)
    {
        if (IsRunning || !HasTimeLeft)
            return;

        Run();
        Show();

        await GameSystem.ResumeGameAsync(_ctx.ObjectId, ct);
    }

    /// <summary>
    /// Stops counting, running or held, and ends the game when this counter owns it; any other
    /// counter ends nothing.
    /// </summary>
    protected async Task StopAsync(CancellationToken ct)
    {
        Halt();
        Show();

        await GameSystem.EndGameAsync(_ctx.ObjectId, ct);
    }

    /// <summary>Puts the counter to rest at its time, and ends the game it owns.</summary>
    protected async Task ResetAsync(CancellationToken ct)
    {
        await StopAsync(ct);

        IsStarted = false;
        HalfSeconds = RestHalfSeconds;

        await PublishAsync(ct, reached: false);
    }

    /// <summary>
    /// Sets, adds or subtracts time. The time jumps there: Clock Reaches Time does not fire for it
    /// (see <see cref="PublishAsync"/>). It goes past 99:59 and stops at 0: adding 5 s at 5999
    /// showed 6004 and subtracting 5 s at 0 showed 0 (official client capture
    /// 2026-10-25T05-13-28, wired matrix action.38.B2).
    /// </summary>
    public Task AdjustAsync(WiredOperatorType op, int halfSeconds, CancellationToken ct)
    {
        long next = op switch
        {
            WiredOperatorType.Add => (long)HalfSeconds + halfSeconds,
            WiredOperatorType.Subtract => (long)HalfSeconds - halfSeconds,
            _ => halfSeconds,
        };

        HalfSeconds = (int)Math.Clamp(next, 0, int.MaxValue);

        return PublishAsync(ct, reached: false);
    }

    /// <summary>Counts from the next beat of the room on.</summary>
    protected virtual void Run()
    {
        IsRunning = true;
        IsStarted = true;
        _nextHalfSecondAtMs = _roomGrain.AlignToNextBoundary(NowMs() + 1, RoomConfig.AvatarTickMs);

        Schedule();
    }

    /// <summary>Counts no more, and keeps its time.</summary>
    protected virtual void Halt()
    {
        IsRunning = false;

        TimerSystem.Cancel(_ctx.ObjectId);
    }

    /// <summary>It counted down to 0.</summary>
    protected virtual Task OnRanOutAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>Writes what the state shows, when that changed, without the state-change event.</summary>
    protected void Show()
    {
        var shown = ShownState;

        if (shown == GetState())
            return;

        StuffData.SetState(shown.ToString(CultureInfo.InvariantCulture));
        // A tick goes out on its own; a change wired makes joins the tick's batch.
        PersistStuffData(!WiredSystem.QueueFloorState(_ctx.ObjectId));
    }

    /// <summary>
    /// Shows whole seconds on the item and tells wired the clock moved. The time is written
    /// without the state-change event: a counter set to 30 by Adjust Counter did not fire
    /// "Furni state changes" (official client capture; the tick is assumed to behave the same).
    /// Only a counted tick <paramref name="reached"/> its time: Clock Reaches Time 0:30 did not
    /// fire when Adjust Clock set the counter to 0:30 (4/4) or added 5 s at 0:29 (2/2), and fired
    /// on the counted 0:30 (1/1) (official client capture 2026-10-24, trigger.15.R5). Inference:
    /// a reset is no tick either.
    /// </summary>
    protected async Task PublishAsync(CancellationToken ct, bool reached)
    {
        Show();

        await _ctx.PublishRoomEventAsync(
            new WiredClockTickEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.CreateForSystem(_ctx.RoomId),
                ObjectId = _ctx.ObjectId,
                HalfSeconds = HalfSeconds,
                IsCounted = reached,
            },
            ct
        );
    }

    // Due at the boundary itself: a delay computed from a second clock read could land 1 ms late.
    private void Schedule() =>
        TimerSystem.ScheduleAt(_ctx.ObjectId, _nextHalfSecondAtMs, TickAsync);

    private async Task TickAsync(CancellationToken ct)
    {
        if (!IsRunning)
            return;

        // A running counter counts on past 99:59: 5999, 6000 .. 6005 (official client capture
        // 2026-10-25T05-14-14, wired matrix action.28.B2).
        HalfSeconds = (int)Math.Clamp((long)HalfSeconds + HalfSecondsPerBeat, 0, int.MaxValue);

        await PublishAsync(ct, reached: true);

        if (HalfSeconds == 0)
        {
            await OnRanOutAsync(ct);

            return;
        }

        _nextHalfSecondAtMs += WiredPulses.MS;

        Schedule();
    }
}
