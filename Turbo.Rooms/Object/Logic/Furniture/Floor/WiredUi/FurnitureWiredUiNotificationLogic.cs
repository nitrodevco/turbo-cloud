using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

/// <summary>"Wired Notification UI": a message with one button.</summary>
[RoomObjectLogic("wf_ui_notification")]
public class FurnitureWiredUiNotificationLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredUiLogic(stuffDataFactory, ctx)
{
    public override WiredUiType UiType => WiredUiType.Notification;
}
