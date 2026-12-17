using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Wall;

/// <summary>
/// The wheel of fortune, which hangs on the wall: spinning plays the client's animation, then the
/// wheel stops on a random segment after the configured delay. A wheel already spinning ignores
/// further spins. Anyone in the room may spin it from wherever they stand: the client's
/// <c>FurnitureHabboWheelLogic.useObject</c> asks for no distance. It keeps its segment while its
/// room is unloaded; a spin cut short by that, being picked up and being placed leave it as nobody
/// had spun it.
/// </summary>
[RoomObjectLogic("habbo_wheel")]
public class FurnitureHabboWheelLogic(IStuffDataFactory stuffDataFactory, IRoomWallItemContext ctx)
    : FurnitureWallLogic(stuffDataFactory, ctx)
{
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (
            interaction is not SpinWheelInteraction
            || !AvatarModule.TryGetPlayer(ctx.PlayerId, out _)
        )
            return false;

        if (GetState() == WheelStates.SPINNING)
            return false;

        await SetStateAsync(WheelStates.SPINNING);

        TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.WheelSpinMs, _ =>
            SetStateAsync(Random.Shared.Next(WheelStates.MIN_VALUE, WheelStates.MAX_VALUE + 1))
        );

        return true;
    }

    public override Task OnAttachAsync(CancellationToken ct)
    {
        EndPassingState(WheelStates.SPINNING.ToString(), WheelStates.UNSPUN.ToString());

        return base.OnAttachAsync(ct);
    }

    public override Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        Reset();

        return base.OnPlaceAsync(ctx, ct);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        Reset();

        return base.OnPickupAsync(ctx, ct);
    }

    private void Reset()
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        if (GetState() != WheelStates.UNSPUN)
            StoreState(WheelStates.UNSPUN.ToString());
    }
}
