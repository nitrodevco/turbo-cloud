using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A dice: throwing it shows the rolling animation, then lands on a face after the configured
/// delay; closing it returns it to the off state. The client only offers throw/close to an
/// avatar standing next to the dice, and the server enforces the same. It keeps its face while its
/// room is unloaded; a roll cut short by that, being picked up and being placed close it.
/// </summary>
[RoomObjectLogic("dice")]
public class FurnitureDiceLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    // Double-clicking a dice goes through the dedicated throw/close packets, never a plain use.
    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (!IsAvatarAdjacent(ctx))
            return false;

        switch (interaction)
        {
            case ThrowDiceInteraction:
                if (GetState() == DiceStates.ROLLING)
                    return false;

                await SetStateAsync(DiceStates.ROLLING);

                TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.DiceRollMs, LandAsync);

                return true;

            case DiceOffInteraction:
                TimerSystem.Cancel(_ctx.ObjectId);

                await SetStateAsync(DiceStates.OFF);

                return true;

            default:
                return false;
        }
    }

    public override Task OnAttachAsync(CancellationToken ct)
    {
        EndPassingState(DiceStates.ROLLING.ToString(), DiceStates.OFF.ToString());

        return base.OnAttachAsync(ct);
    }

    public override Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        Close();

        return base.OnPlaceAsync(ctx, ct);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        Close();

        return base.OnPickupAsync(ctx, ct);
    }

    private void Close()
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        if (GetState() != DiceStates.OFF)
            StoreState(DiceStates.OFF.ToString());
    }

    private Task LandAsync(CancellationToken ct) =>
        SetStateAsync(Random.Shared.Next(DiceStates.MIN_VALUE, DiceStates.MAX_VALUE + 1));
}
