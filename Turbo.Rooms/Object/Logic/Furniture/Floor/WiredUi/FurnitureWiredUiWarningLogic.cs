using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

/// <summary>"Wired Warning UI": a message with one button or two.</summary>
[RoomObjectLogic("wf_ui_warning")]
public class FurnitureWiredUiWarningLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredUiLogic(stuffDataFactory, ctx)
{
    public override WiredUiType UiType => WiredUiType.Warning;
}
