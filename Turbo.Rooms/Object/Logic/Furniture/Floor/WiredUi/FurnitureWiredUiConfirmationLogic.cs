using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

/// <summary>"Wired Confirmation UI": a question with two buttons.</summary>
[RoomObjectLogic("wf_ui_confirmation")]
public class FurnitureWiredUiConfirmationLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredUiLogic(stuffDataFactory, ctx)
{
    public override WiredUiType UiType => WiredUiType.Confirmation;
}
