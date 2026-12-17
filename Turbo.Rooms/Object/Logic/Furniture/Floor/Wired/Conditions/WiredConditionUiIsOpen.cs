using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// "UI is open": the users have the picked UI furni's windows open, all of them or any as the
/// quantifier asks; with "Match windows in the same Window Group" (habbo-js 140, its one param)
/// any open window of a furni's group counts for it. That a window is open when every one of the
/// users has it open is inferred: one user was recorded.
/// </summary>
[RoomObjectLogic("wf_cnd_ui_is_open")]
public class WiredConditionUiIsOpen(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.UI_IS_OPEN;

    // Both boxes open with the furni quantifier, and with nothing picked "UI is open" holds and its
    // "not" box does not (official client capture 2026-12-17).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Furni;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredBoolParamRule(false) { Clamps = true }];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var selection = ctx.GetSelection(this);
        var sameGroup = GetIntParamOrDefault(0, false);
        var users = GetUsers(selection).ToList();

        return Quantify(
            GetFloorItems(selection)
                .Select(x => x.Logic)
                .OfType<FurnitureWiredUiLogic>()
                .Select(window =>
                    users.Count > 0
                    && users.All(user =>
                        user is IRoomPlayer player
                        && WiredUiSystem.IsOpen(player.PlayerId, window, sameGroup)
                    )
                ),
            QuantifierRequiresAll
        );
    }
}
