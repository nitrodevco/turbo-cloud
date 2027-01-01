using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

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
) : FurnitureClockLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "up_counter";

    private const string RUNNING_SECTION = "clockRunning";

    public override bool IsGameAware => false;

    protected override int HalfSecondsPerBeat => 1;

    protected override int RestHalfSeconds => 0;

    public override Task OnAttachAsync(CancellationToken ct)
    {
        HalfSeconds = Math.Max(0, GetState()) * 2;

        // Habbo brings a counter that was running when its room unloaded back stopped at 0: one
        // running at 10 s was "0" in the reload's objects and did not tick, and Control Clock
        // started it from 0 (official client capture 2026-10-24, WIN63-202610201032, wired matrix
        // action.28.R6). One stopped before the unload is assumed to keep its time.
        if (WasRunning())
        {
            _ctx.RoomObject.ExtraData.DeleteSection(RUNNING_SECTION);

            if (HalfSeconds > 0)
            {
                HalfSeconds = 0;
                StuffData.SetState("0");
                PersistStuffData(false);
            }
        }

        IsStarted = HalfSeconds > 0;

        return base.OnAttachAsync(ct);
    }

    /// <summary>
    /// Keeps in the furni's extra data whether the counter runs, so the room's next load can tell
    /// a counter left running from one stopped at the same time.
    /// </summary>
    protected override void Run()
    {
        _ctx.RoomObject.ExtraData.UpdateSection(RUNNING_SECTION, true);

        base.Run();
    }

    protected override void Halt()
    {
        if (WasRunning())
            _ctx.RoomObject.ExtraData.DeleteSection(RUNNING_SECTION);

        base.Halt();
    }

    private bool WasRunning() => _ctx.RoomObject.ExtraData.TryGetSection(RUNNING_SECTION, out _);
}
