using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

/// <summary>"Wired Keyboard UI": keys a user presses on screen or on their own keyboard.</summary>
[RoomObjectLogic("wf_ui_keyboard")]
public class FurnitureWiredUiKeyboardLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredUiLogic(stuffDataFactory, ctx)
{
    public override WiredUiType UiType => WiredUiType.Keyboard;
}
