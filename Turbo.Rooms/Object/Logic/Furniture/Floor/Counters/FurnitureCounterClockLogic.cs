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
/// The counter that counts up and runs no game (wf_upcounter1), and the base of the ones that
/// run it (<see cref="FurnitureGameCounterLogic"/>) and of the hourglass
/// (<see cref="FurnitureHourglassCounterLogic"/>). To the client every counter with digits
/// is one thing, <c>furniture_counter_clock</c>; which of the server's logics a furni runs
/// is its definition's <c>logic</c> column (<c>StockFurnitureLogics</c> names them by class). The
/// official client shows a Wired Game Counter going 00:00, 00:01, 00:10 just as a Small Wired
/// Counter does. The item state is the elapsed time in seconds, which the client renders as
/// MM:SS. A use runs and holds it in turn (Initial, Running, Paused); the client "reset" tag
/// sends state 2. Wired controls it through the clock actions and reads it through the clock
/// trigger, condition and <c>~clock.*</c> variables, which receive a tick every half second.
/// A game counter that started the room's game last owns it, as a game timer does
/// (<see cref="FurnitureGameTimerLogic"/>, <c>docs/room-games.md</c>): holding it holds the game,
/// and only its stop, reset or pickup ends the game.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureCounterClockLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IWiredClock
{
    public const string LOGIC_NAME = "up_counter";

    private const string RUNNING_SECTION = "clockRunning";

    private int _halfSeconds;
    private bool _isRunning;
    private bool _started;

    // Stopped by Control Clock "stop" rather than held by "pause": the next start counts afresh.
    private bool _stopped;

    // When the next half second is due. Each tick is scheduled from this, not from when the room
    // tick got round to running the last one, so that lateness does not add up: rescheduling
    // 500 ms after each late run made a counter's second last ~1.1 s on a local server.
    private long _nextHalfSecondAtMs;

    public bool IsRunning => _isRunning;

    public WiredClockState ClockState =>
        _isRunning ? WiredClockState.Running
        : _started ? WiredClockState.Paused
        : WiredClockState.Initial;

    public virtual bool IsGameAware => false;

    /// <summary>What the furni's state shows: the whole seconds counted, which the client draws as MM:SS.</summary>
    protected virtual int ShownState => _halfSeconds / 2;

    public Task OnGameEndedAsync(CancellationToken ct) =>
        IsGameAware && _isRunning ? StopAsync() : Task.CompletedTask;

    /// <summary>Elapsed time in half seconds, the unit the wired clock boxes compare in.</summary>
    public int HalfSeconds => _halfSeconds;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    public override Task OnAttachAsync(CancellationToken ct)
    {
        _halfSeconds = Math.Max(0, GetState()) * 2;

        // Habbo brings a counter that was running when its room unloaded back stopped at 0: one
        // running at 10 s was "0" in the reload's objects and did not tick, and Control Clock
        // started it from 0 (official client capture 2026-10-24, WIN63-202610201032, wired matrix
        // action.28.R6). One stopped before the unload is assumed to keep its time.
        if (WasRunning())
        {
            _ctx.RoomObject.ExtraData.DeleteSection(RUNNING_SECTION);

            if (_halfSeconds > 0)
            {
                _halfSeconds = 0;
                StuffData.SetState("0");
                PersistStuffData(false);
            }
        }

        _started = _halfSeconds > 0;

        return base.OnAttachAsync(ct);
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!await HasRightsAsync(ctx))
            return;

        switch (param)
        {
            case CounterClockUses.RESET:
                await ControlAsync(WiredClockControlType.Reset, ct);
                break;
            default:
                await (_isRunning ? PauseAsync(ct) : StartAsync(ct));
                break;
        }
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        await StopAsync();

        if (IsGameAware)
            await GameSystem.EndGameAsync(_ctx.ObjectId, ct);

        await base.OnPickupAsync(ctx, ct);
    }

    public Task ControlAsync(WiredClockControlType control, CancellationToken ct) =>
        control switch
        {
            WiredClockControlType.Start => StartAfreshAsync(ct),
            WiredClockControlType.Stop => StopForGoodAsync(ct),
            WiredClockControlType.Reset => ResetAsync(ct),
            // Pause holds the time and Resume runs on from it.
            WiredClockControlType.Pause => PauseAsync(ct),
            WiredClockControlType.Resume => StartAsync(ct),
            _ => Task.CompletedTask,
        };

    /// <summary>
    /// Sets, adds or subtracts time; the display follows on the next second. The time jumps
    /// there: Clock Reaches Time does not fire for it (see <see cref="PublishAsync"/>). It goes
    /// past 99:59 and stops at 0: adding 5 s at 5999 showed 6004 and subtracting 5 s at 0 showed
    /// 0 (official client capture 2026-10-25T05-13-28, wired matrix action.38.B2).
    /// </summary>
    public Task AdjustAsync(WiredOperatorType op, int halfSeconds, CancellationToken ct)
    {
        long next = op switch
        {
            WiredOperatorType.Add => (long)_halfSeconds + halfSeconds,
            WiredOperatorType.Subtract => (long)_halfSeconds - halfSeconds,
            _ => halfSeconds,
        };

        _halfSeconds = (int)Math.Clamp(next, 0, int.MaxValue);

        return PublishAsync(ct, reached: false);
    }

    /// <summary>
    /// Control Clock "start". A counter stopped before counts afresh from 0 (13, 26 and 33 went
    /// to 0, 3/3); one never started counts on from the time Adjust Clock gave it (30 went 31,
    /// 32, 1/1) (official client capture 2026-10-24, action.28.R8).
    /// </summary>
    private async Task StartAfreshAsync(CancellationToken ct)
    {
        // A start on a running counter starts it again from 0: at 3 the firing carried "0" and
        // the count went 1, 2, 3 from there (official client capture 2026-10-24T11-08-31, wired
        // matrix action.28.R2).
        if (_isRunning)
        {
            await StopAsync();

            _stopped = true;

            // A game counter's game ends and starts again: Game Ends and Game Starts both fired
            // in the start's firing and the team score went back to 0 (official client capture
            // 2026-10-25T01-06/01-10, wired matrix action.28.R2b/R2c, 2/2 each).
            if (IsGameAware)
                await GameSystem.EndGameAsync(_ctx.ObjectId, ct);
        }

        if (_stopped)
        {
            _halfSeconds = 0;

            await PublishAsync(ct, reached: false);
        }

        await StartAsync(ct);
    }

    /// <summary>
    /// Control Clock "stop". Stopping the running Wired Game Counter ends the game: Game Ends
    /// fired in the stop's firing (4/4); a stop on a counter already stopped fired nothing (2/2)
    /// (official client capture 2026-10-24 13-03-35 and 2026-10-25T05-15-20, wired matrix
    /// trigger.9.R1 / trigger.9.B1).
    /// </summary>
    private async Task StopForGoodAsync(CancellationToken ct)
    {
        _stopped = true;

        await StopAsync();

        Show();

        // Running or held: a stopped counter owns no game, so its next stop ends none.
        if (IsGameAware)
            await GameSystem.EndGameAsync(_ctx.ObjectId, ct);
    }

    private async Task StartAsync(CancellationToken ct)
    {
        if (_isRunning)
            return;

        _isRunning = true;
        _started = true;
        _stopped = false;
        MarkRunning(true);
        Show();

        // The count runs on the room's 500 ms cycle: the first cycle after the start is half a
        // second, the second shows "1", 500..1000 ms after the start (official client capture
        // 2026-10-16, five Control Clock starts: 597, 600, 849, 864 and 876 ms, each on the cycle
        // the walking avatar's status updates kept).
        _nextHalfSecondAtMs = _roomGrain.AlignToNextBoundary(NowMs() + 1, RoomConfig.AvatarTickMs);

        Schedule();

        // Starting the Wired Game Counter fired Game Starts (official client capture 2026-10-24,
        // action.6.R1). It goes on with the game it held, and takes over any other.
        if (IsGameAware && !await GameSystem.ResumeGameAsync(_ctx.ObjectId, ct))
            await GameSystem.StartGameAsync(_ctx.ObjectId, ct);
    }

    /// <summary>Holds the time, and with it the game this counter owns.</summary>
    private async Task PauseAsync(CancellationToken ct)
    {
        if (IsGameAware)
            await GameSystem.PauseGameAsync(_ctx.ObjectId, ct);

        await StopAsync();

        Show();
    }

    private Task StopAsync()
    {
        _isRunning = false;
        MarkRunning(false);

        TimerSystem.Cancel(_ctx.ObjectId);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Control Clock "reset". On a counter never started it does nothing, even one Adjust Clock
    /// set to 30 (4/4; started and stopped first, the same 30 reset to 0, 1/1; official client
    /// capture 2026-10-24, action.28.R7b).
    /// </summary>
    private async Task ResetAsync(CancellationToken ct)
    {
        if (!_started)
            return;

        await StopAsync();

        if (IsGameAware)
            await GameSystem.EndGameAsync(_ctx.ObjectId, ct);

        _halfSeconds = 0;
        _started = false;
        _stopped = false;

        await PublishAsync(ct, reached: false);
    }

    /// <summary>
    /// Keeps in the furni's extra data whether the counter runs, so the room's next load can tell
    /// a counter left running from one stopped at the same time.
    /// </summary>
    private void MarkRunning(bool running)
    {
        if (running)
            _ctx.RoomObject.ExtraData.UpdateSection(RUNNING_SECTION, true);
        else if (WasRunning())
            _ctx.RoomObject.ExtraData.DeleteSection(RUNNING_SECTION);
    }

    private bool WasRunning() => _ctx.RoomObject.ExtraData.TryGetSection(RUNNING_SECTION, out _);

    // Due at the boundary itself: a delay computed from a second clock read could land 1 ms late.
    private void Schedule() =>
        TimerSystem.ScheduleAt(_ctx.ObjectId, _nextHalfSecondAtMs, TickAsync);

    private async Task TickAsync(CancellationToken ct)
    {
        // A running counter counts on past 99:59: 5999, 6000 .. 6005 (official client capture
        // 2026-10-25T05-14-14, wired matrix action.28.B2).
        if (!_isRunning || _halfSeconds == int.MaxValue)
            return;

        _halfSeconds++;

        await PublishAsync(ct, reached: true);

        _nextHalfSecondAtMs += WiredPulses.MS;

        Schedule();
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
    /// <summary>Writes what the state shows, when that changed, without the state-change event.</summary>
    private void Show()
    {
        var shown = ShownState;

        if (shown == GetState())
            return;

        StuffData.SetState(shown.ToString(CultureInfo.InvariantCulture));
        // A tick goes out on its own; a change wired makes joins the tick's batch.
        PersistStuffData(!WiredSystem.QueueFloorState(_ctx.ObjectId));
    }

    private async Task PublishAsync(CancellationToken ct, bool reached)
    {
        Show();

        await _ctx.PublishRoomEventAsync(
            new WiredClockTickEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.CreateForSystem(_ctx.RoomId),
                ObjectId = _ctx.ObjectId,
                HalfSeconds = _halfSeconds,
                IsCounted = reached,
            },
            ct
        );
    }
}
