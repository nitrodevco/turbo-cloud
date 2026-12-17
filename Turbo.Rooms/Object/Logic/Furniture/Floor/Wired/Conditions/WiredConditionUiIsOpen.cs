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
/// "UI is open": every user has one of the picked UI furni's windows open; with "Match windows in
/// the same Window Group" (habbo-js 140, its one param) any window of their groups counts.
/// </summary>
[RoomObjectLogic("wf_cnd_ui_is_open")]
public class WiredConditionUiIsOpen(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.UI_IS_OPEN;

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected override string? RefusePickInSlot(int slot, IRoomItem item) =>
        item.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var selection = ctx.GetSelection(this);
        var sameGroup = GetIntParamOrDefault(0, false);
        var windows = GetFloorItems(selection)
            .Select(x => x.Logic)
            .OfType<FurnitureWiredUiLogic>()
            .ToList();

        return Quantify(
            GetUsers(selection)
                .Select(user =>
                    user is IRoomPlayer player
                    && windows.Any(x => WiredUiSystem.IsOpen(player.PlayerId, x, sameGroup))
                ),
            QuantifierRequiresAll
        );
    }
}
