using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// "UI Closed": the window of one of the picked UI furni closed for a user, whoever closed it.
/// A user who leaves the room closes nothing, and neither does a UI furni picked up: its window
/// stays until the user answers it.
/// </summary>
[RoomObjectLogic("wf_trg_ui_closed")]
public class WiredTriggerUiClosed(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredFurniEventTriggerLogic<PlayerWiredUiClosedEvent>(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.UI_CLOSED;

    protected override RoomObjectId GetFurniId(PlayerWiredUiClosedEvent evt) => evt.FurniId;

    // The window outlives its furni, and the box fires for it (official client capture 2026-12-17).
    protected override bool FiresForFurniGone => true;

    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;
}
