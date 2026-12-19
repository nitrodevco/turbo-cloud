using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A furni that switches something for the whole room off and on: the configuration furni
/// (<see cref="FurnitureConfigurationControlLogic"/>), the Wired Disabler and the Pet Movement
/// Disabler. It has two states whatever its definition counts, and rights holders switch it.
/// </summary>
public abstract class FurnitureRoomSwitchLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public bool IsOn => GetState() == SwitchStates.ON;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!await HasRightsAsync(ctx))
            return;

        await SetStateAsync(IsOn ? SwitchStates.OFF : SwitchStates.ON);
    }
}
