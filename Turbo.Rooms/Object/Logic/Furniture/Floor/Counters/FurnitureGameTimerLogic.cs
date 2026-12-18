using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;

/// <summary>
/// The game timers (the Battle Banzai, Football and Freeze counters: bb_counter, fball_counter,
/// es_counter, and the standless fball_c26_standlesscounter). Its state is the remaining seconds. A use by someone with rights starts a game
/// with the room wired: scores reset, the "game starts" trigger fires, the timer counts down and
/// "game ends" fires at zero. The official client shows a Banzai counter with
/// <c>~clock.is_game_aware</c>, <c>~clock.state</c> Running while it counts and Paused once the
/// game is over, and <c>~clock.pulse_count</c> as the time left in pulses.
/// The counter that started the game last owns it (<c>docs/room-games.md</c>, checked on Habbo by
/// hand 2026-12-11). Using the owner while it runs holds the game, and using it again goes on;
/// the game ends, and is scored, only when the owner runs out, is reset or is picked up. A
/// counter that does not own the game holds, runs out and resets for itself alone, and starting
/// it takes the game over.
/// Its reset ("2", the counter's reset sprite) picks the game's time: each one the next of the
/// times its definition's custom params list, in seconds, and round again (Habbo's furnidata
/// gives <c>bb_counter</c>, <c>es_counter</c> and <c>fball_counter</c> "30,60,120,180,300,600";
/// a definition that lists none has the one time <c>GameDefaultDurationSeconds</c>); once a
/// game ran down, the first reset
/// shows the chosen time again without moving on, and a start from 0 starts it (official client
/// capture 2026-10-26, session 012541 t 250.3-263.1, 315-318, 1806.3-1821.0: 13/13 moves on,
/// 1/1 back to the chosen time; start from 0, t 1444.7). A game that ends before its time (every
/// Banzai tile locked, one Freeze team left) leaves the timer holding what was left, and the next
/// start is a new game with the chosen time, as in Arcturus Morningstar
/// (<c>InteractionGameTimer.onClick</c>); an inference, with no official capture.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureGameTimerLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx),
        IWiredClock
{
    public const string LOGIC_NAME = "game_timer";

    private const int TICK_MS = 1000;

    /// <summary>The times a reset goes through, in seconds, shortest first; read once.</summary>
    private int[]? _durations;

    private int _remainingSeconds;

    /// <summary>The time a reset last chose; none (0) until one did or a game started.</summary>
    private int _chosenSeconds;
    private bool _isRunning;
    private bool _started;

    /// <summary>Its game ended before its time, so the seconds it shows are left over from that one.</summary>
    private bool _endedEarly;

    public int HalfSeconds => CurrentSeconds * 2;

    /// <summary>The seconds it shows: what is left of a run, or what it is set to.</summary>
    private int CurrentSeconds => _isRunning || _started ? _remainingSeconds : GetState();

    public WiredClockState ClockState =>
        _isRunning ? WiredClockState.Running
        : _started ? WiredClockState.Paused
        : WiredClockState.Initial;

    public bool IsGameAware => true;

    public async Task ControlAsync(WiredClockControlType control, CancellationToken ct)
    {
        switch (control)
        {
            // Inference: a start on the owner holding its game goes on with it, as a use does.
            case WiredClockControlType.Start:
            case WiredClockControlType.Resume:
                if (!_isRunning)
                    await RunAsync(ct);
                break;
            case WiredClockControlType.Pause:
                await HoldAsync(ct);
                break;
            case WiredClockControlType.Stop:
                await StopAsync(ct);
                break;
            case WiredClockControlType.Reset:
                await ResetAsync(ct);
                break;
        }
    }

    public async Task AdjustAsync(WiredOperatorType op, int halfSeconds, CancellationToken ct)
    {
        var current = CurrentSeconds;
        var seconds = halfSeconds / 2;
        var next = op switch
        {
            WiredOperatorType.Add => current + seconds,
            WiredOperatorType.Subtract => current - seconds,
            _ => seconds,
        };

        _remainingSeconds = Math.Max(0, next);
        _endedEarly = false;
        await SetStateAsync(_remainingSeconds);
    }

    /// <summary>The game this timer owned ended: it holds where it is.</summary>
    public Task OnGameEndedAsync(CancellationToken ct)
    {
        _endedEarly = true;

        if (_isRunning)
        {
            _isRunning = false;
            TimerSystem.Cancel(_ctx.ObjectId);
        }

        return Task.CompletedTask;
    }

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!await HasRightsAsync(ctx))
            return;

        if (param == CounterClockUses.RESET)
        {
            await ResetAsync(ct);

            return;
        }

        if (_isRunning)
        {
            await HoldAsync(ct);

            return;
        }

        await RunAsync(ct);
    }

    /// <summary>Stops counting where it is. The game is held with it when this timer owns it.</summary>
    private async Task HoldAsync(CancellationToken ct)
    {
        if (!_isRunning)
            return;

        _isRunning = false;

        TimerSystem.Cancel(_ctx.ObjectId);

        await GameSystem.PauseGameAsync(_ctx.ObjectId, ct);
    }

    /// <summary>Goes on with the game this timer holds, or starts one with the time it shows.</summary>
    private async Task RunAsync(CancellationToken ct)
    {
        if (!await GameSystem.ResumeGameAsync(_ctx.ObjectId, ct))
        {
            await StartAsync(ct);

            return;
        }

        _isRunning = true;

        Schedule();
    }

    private async Task ResetAsync(CancellationToken ct)
    {
        await StopAsync(ct);

        _started = false;

        var chosen = ChosenSeconds();

        // Inference: a time other than the chosen one (a game stopped early, wired) goes back to
        // it as the 0 a game ran down to did.
        _chosenSeconds = GetState() == chosen ? NextDuration(chosen) : chosen;

        await SetStateAsync(_chosenSeconds);
    }

    /// <summary>The time a reset chose; before any, what the counter shows, or the default.</summary>
    private int ChosenSeconds() =>
        _chosenSeconds > 0 ? _chosenSeconds
        : GetState() > 0 ? GetState()
        : RoomConfig.GameDefaultDurationSeconds;

    private int NextDuration(int seconds)
    {
        var durations = Durations();

        return durations.FirstOrDefault(x => x > seconds) is var next && next > 0
            ? next
            : durations[0];
    }

    /// <summary>
    /// The times the definition's custom params list ("30,60,120"), whatever is no whole number
    /// above 0 left out; with none, the hotel's default time alone.
    /// </summary>
    private int[] Durations() =>
        _durations ??= (_ctx.Definition.CustomParams ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x =>
                int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 0
            )
            .Where(x => x > 0)
            .Distinct()
            .Order()
            .ToArray()
            is { Length: > 0 } listed
            ? listed
            : [RoomConfig.GameDefaultDurationSeconds];

    private async Task StartAsync(CancellationToken ct)
    {
        var duration = GetState() > 0 && !_endedEarly ? GetState() : ChosenSeconds();

        if (_chosenSeconds == 0)
            _chosenSeconds = duration;

        // From 0 the counter shows the time first (t 1444.7: "300", then the start).
        if (GetState() != duration)
            await SetStateAsync(duration);

        _endedEarly = false;
        _remainingSeconds = duration;
        _isRunning = true;
        _started = true;

        await GameSystem.StartGameAsync(_ctx.ObjectId, ct);

        Schedule();
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        await StopAsync(ct);

        await base.OnPickupAsync(ctx, ct);
    }

    /// <summary>
    /// Stops counting, running or held, and ends the game when this timer owns it; any other
    /// timer ends nothing.
    /// </summary>
    private async Task StopAsync(CancellationToken ct)
    {
        _isRunning = false;

        TimerSystem.Cancel(_ctx.ObjectId);

        await GameSystem.EndGameAsync(_ctx.ObjectId, ct);

        // It ended the game itself: what it shows is where it was stopped, not left over.
        _endedEarly = false;
    }

    private void Schedule() => TimerSystem.Schedule(_ctx.ObjectId, TICK_MS, TickAsync);

    private async Task TickAsync(CancellationToken ct)
    {
        if (!_isRunning)
            return;

        _remainingSeconds = Math.Max(0, _remainingSeconds - 1);

        await SetStateAsync(_remainingSeconds);

        if (_remainingSeconds == 0)
        {
            await StopAsync(ct);

            return;
        }

        Schedule();
    }
}
