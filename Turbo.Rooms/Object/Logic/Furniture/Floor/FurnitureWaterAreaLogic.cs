using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A water area: its state is which tiles around it it joins, read by the client's
/// FurnitureWaterAreaVisualization to cut its shore (<c>RoomWaterAreaSystem</c>), and it puts
/// its effect on whoever stands in it, as a pool does: the first of its custom params, Wade (30)
/// in the shallow patches, Splash (28) in the deep ones, the Halloween ponds' swamp effects. They
/// gave none. Shore state belongs to the active room; definition walk and stack rules are
/// inherited.
/// </summary>
[RoomObjectLogic("furniture_water_area")]
public sealed class FurnitureWaterAreaLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureEffectAreaLogic(stuffDataFactory, ctx)
{
    private int _originalState;
    private bool _capturedOriginalState;

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override Task OnAttachAsync(CancellationToken ct)
    {
        if (!_capturedOriginalState)
        {
            _originalState = StuffData.GetState();
            _capturedOriginalState = true;
        }

        return base.OnAttachAsync(ct);
    }

    public void SetDerivedState(int state)
    {
        if (StuffData.GetState() == state)
            return;

        StuffData.SetState(state.ToString());
    }

    public void ResetPickedUpState()
    {
        StuffData.SetState(_originalState.ToString());
    }

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        ResetPickedUpState();
        return base.OnPickupAsync(ctx, ct);
    }
}
