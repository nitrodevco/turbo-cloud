using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// Fires when a player clicks one of the invisible click tiles it picked, which is then the
/// triggering item. It picks nothing else: the hotel's own refusal for anything else is
/// <c>wiredfurni.error.require_click_tiles</c> ("Can only select invisible click furniture.").
/// </summary>
[RoomObjectLogic("wf_trg_click_tile")]
public class WiredTriggerClickTile(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredFurniEventTriggerLogic<PlayerClickedTileEvent>(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.USER_CLICKS_TILE;

    protected override RoomObjectId GetFurniId(PlayerClickedTileEvent evt) => evt.FurniId;

    // Only the slot that reads the picks refuses one that is not a click tile: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_click_tiles (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureInvisibleClickTileLogic
            ? null
            : WiredSaveErrors.REQUIRE_CLICK_TILES;
}
