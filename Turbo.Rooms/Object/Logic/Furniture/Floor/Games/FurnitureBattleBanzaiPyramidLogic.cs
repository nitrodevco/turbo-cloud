using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The Banzai pyramid (<c>bb_pyramid</c>) and the Freeze geyser (<c>es_geysir</c>, the same furni
/// by Sulake's furni data: both carry "10,8,20,12"): a gate nobody opens. It is closed at 0 and open, and
/// walkable, at 1, and changes by itself, after a time picked at random between
/// <c>BanzaiPyramidMinMs</c> and <c>BanzaiPyramidMaxMs</c> each time, whether a game runs or
/// not. Like a gate it does not change while someone stands in it; it waits for its next time.
/// Inference: the times are Arcturus Morningstar's from memory (<c>InteractionPyramid</c>, 1 to
/// 18 seconds); there is no official capture of them.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureBattleBanzaiPyramidLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureGateLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "battlebanzai_pyramid";
    public const string CLASSNAME = "bb_pyramid";
    public const string GEYSER_CLASSNAME = "es_geysir";

    // It changes all the time: what it shows is not worth a write.
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);

        Schedule();
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        return base.OnPickupAsync(ctx, ct);
    }

    private void Schedule()
    {
        var min = Math.Max(1, RoomConfig.BanzaiPyramidMinMs);
        var max = Math.Max(min, RoomConfig.BanzaiPyramidMaxMs);

        TimerSystem.Schedule(_ctx.ObjectId, Random.Shared.Next(min, max + 1), TickAsync);
    }

    private async Task TickAsync(CancellationToken ct)
    {
        if (CanChangeState())
            await SetStateAsync(
                GetState() == GateStates.OPEN ? GateStates.CLOSED : GateStates.OPEN
            );

        Schedule();
    }
}
