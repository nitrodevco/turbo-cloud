using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;

/// <summary>
/// The Hourglass Counter (wf_upcounter2): a counter with no digits. It counts as the Small Wired
/// Counter does, and the wired clock boxes take it and read its time, but to the client it is a
/// <c>furniture_multistate</c> whose state is where the clock is: 0 at rest, 1 running (the sand
/// falls), 2 held. Control Clock's start and resume showed 1, pause and stop 2 and reset 0;
/// Clock Reaches Time 0:03 fired three seconds after a start, and Clock Time Matches read the
/// time of a held and of a stopped one (official client capture 2026-12-13).
/// <para>
/// A click starts it, or runs it on from the time it holds (clicked while held or stopped, it
/// was over two seconds 1.3 s later). A click while it runs puts it back to rest at 0, where the
/// other counters hold: it had run five seconds and was not over two after the click, and the
/// next click counted from 0. Which part was clicked does not matter (uses 0, 1 and 2 did the
/// same, two each).
/// </para>
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public sealed class FurnitureHourglassCounterLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureCounterClockLogic(stuffDataFactory, ctx)
{
    public new const string LOGIC_NAME = "hourglass_counter";

    protected override int ShownState => (int)ClockState;

    /// <summary>
    /// The state says where the clock was, not its time, which is not kept: it comes back at
    /// rest. On Habbo one left running and one held both showed 0 after the room loaded again
    /// (official client capture 2026-12-21, a Room Initialized stack proving the reload).
    /// </summary>
    public override Task OnAttachAsync(CancellationToken ct)
    {
        if (GetState() != 0)
        {
            StuffData.SetState("0");
            PersistStuffData(false);
        }

        return base.OnAttachAsync(ct);
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!await HasRightsAsync(ctx))
            return;

        await ControlAsync(
            IsRunning ? WiredClockControlType.Reset : WiredClockControlType.Resume,
            ct
        );
    }
}
