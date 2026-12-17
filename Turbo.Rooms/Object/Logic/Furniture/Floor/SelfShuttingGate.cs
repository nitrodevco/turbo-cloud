using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic.Furniture;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// How a gate that decides avatar by avatar (<see cref="IRoomPassageLogic"/>: the HC gate, the
/// costume gate, the group gate) opens and shuts: open (<see cref="GateStates.OPEN"/>) as someone it admits steps
/// in, shut <see cref="GateStates.CLOSE_DELAY"/> after nobody stands in it. Its gate tells it
/// what happens to it. The group gate is group furni, so it has no base in common with the other
/// two (<see cref="FurniturePassageGateLogic"/>), and what all three share is here.
/// </summary>
internal sealed class SelfShuttingGate(IRoomFloorItemContext ctx)
    : RoomGrainComponent((RoomGrain)ctx.Room)
{
    private IFurnitureFloorLogic Gate => ctx.RoomObject.Logic;

    /// <summary>Nobody is passing through one that has just been placed or loaded.</summary>
    public Task StartShutAsync() =>
        Gate.GetState() != GateStates.CLOSED
            ? Gate.SetStateAsync(GateStates.CLOSED, refresh: false)
            : Task.CompletedTask;

    /// <summary>
    /// Someone it admits steps in. When it shuts is set now, not only when they step off, since
    /// one who leaves the room from it never steps off.
    /// </summary>
    public Task OpenAsync()
    {
        ShutLater();

        return Gate.GetState() != GateStates.OPEN
            ? Gate.SetStateAsync(GateStates.OPEN)
            : Task.CompletedTask;
    }

    public void OnSteppedOff()
    {
        if (Gate.GetState() == GateStates.OPEN)
            ShutLater();
    }

    public void OnPickedUp() => TimerSystem.Cancel(ctx.ObjectId);

    private void ShutLater() =>
        TimerSystem.Schedule(ctx.ObjectId, GateStates.CLOSE_DELAY, ShutAsync);

    private Task ShutAsync(CancellationToken ct)
    {
        // Never on top of someone still in it; try again shortly.
        if (AvatarModule.GetAvatarsOnItem(ctx.RoomObject).Any())
        {
            ShutLater();

            return Task.CompletedTask;
        }

        return Gate.GetState() != GateStates.CLOSED
            ? Gate.SetStateAsync(GateStates.CLOSED)
            : Task.CompletedTask;
    }
}
