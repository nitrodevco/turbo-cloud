using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A gate that lets through who its kind admits: the HC gate, the costume gate. The client draws
/// it in two states (<see cref="GateStates"/>). It opens as someone it admits steps in and shuts
/// behind them (<see cref="SelfShuttingGate"/>). A walk is planned through it as through any open
/// tile; anyone else's stops in front of it, and may not cut past its corner either. Nobody is
/// offered a use. Its open state does not outlive the passing, so it is never stored, and wired
/// cannot change it.
/// </summary>
public abstract class FurniturePassageGateLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IRoomPassageLogic
{
    private readonly SelfShuttingGate _gate = new(ctx);

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override bool CanChangeState() => false;

    // Open to every walk's plan; the step onto it decides (Admits).
    public override bool CanWalk() => true;

    public abstract bool Admits(IRoomAvatar avatar);

    /// <summary>Says why, where the client has a window for it; nothing by default.</summary>
    public virtual Task TurnAwayAsync(IRoomAvatar avatar, CancellationToken ct) =>
        Task.CompletedTask;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await _gate.StartShutAsync();

        await base.OnAttachAsync(ct);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        _gate.OnPickedUp();

        return base.OnPickupAsync(ctx, ct);
    }

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (ctx.RoomObject is IRoomAvatar avatar && Admits(avatar))
            await _gate.OpenAsync();
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        _gate.OnSteppedOff();
    }
}
