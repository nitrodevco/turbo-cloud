using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A furni that floats (<see cref="FloatingFurniture"/>): afloat while every tile under it holds a
/// water area it stands on, aground otherwise. It looks as it comes into the room and as it is
/// moved, and the water system makes it look again when the water under it comes, moves or goes
/// (<c>RoomWaterAreaSystem</c>). Afloat it stands lower by its sink, and so does whoever sits or
/// stands on it. The water alone sets it, as Morningstar's <c>InteractionWaterItem</c> has it: a
/// use changes nothing and wired leaves it as it is. Its state is the water's, so none is stored,
/// and one picked up goes back to the inventory as it came.
/// </summary>
[RoomObjectLogic(FloatingFurniture.LOGIC_NAME)]
public class FurnitureFloatingLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override Altitude GetStackHeight() =>
        GetState() == FloatingFurniture.AFLOAT
            ? FloatingFurniture.HeightAfloat(_ctx.Definition)
            : base.GetStackHeight();

    public override bool CanChangeState() => false;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    // Not on its tiles yet, and shown to the room as it is once it is: nobody is told.
    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await SettleAsync(announce: false);
        await base.OnAttachAsync(ct);
    }

    public override async Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct)
    {
        await base.OnMoveAsync(ctx, prevIdx, ct);
        await SettleAsync(announce: true);
    }

    // The client stacks on an item by the height it was sent, as for a multi-height block.
    public override async Task OnStateChangedAsync(CancellationToken ct)
    {
        await base.OnStateChangedAsync(ct);

        if (FloatingFurniture.SinkOf(_ctx.Definition) != 0)
            await _ctx.UpdateItemAsync();
    }

    /// <summary>
    /// Floats, or comes aground, as the water under it now has it. <paramref name="announce"/>
    /// tells the room and wired of a change; without it the change is only stored, for a furni
    /// the room is shown as it is later (one coming in, or a room still loading its furni).
    /// </summary>
    public Task SettleAsync(bool announce)
    {
        var state = WaterAreaSystem.IsOnWater(_ctx.RoomObject)
            ? FloatingFurniture.AFLOAT
            : FloatingFurniture.AGROUND;

        if (GetState() == state)
            return Task.CompletedTask;

        if (announce)
            return SetStateAsync(state);

        StoreState(state.ToString());
        _ctx.RefreshTile();

        return Task.CompletedTask;
    }
}
