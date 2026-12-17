using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Close UI": closes the picked UI furni's window for the users; with "Close window in the same
/// Window Group" (habbo-js 140, its one param) any window of its group as well.
/// </summary>
[RoomObjectLogic("wf_act_close_ui")]
public class WiredActionCloseUi(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CLOSE_UI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredBoolParamRule(false) { Clamps = true }];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var sameGroup = GetIntParamOrDefault(0, false);
        var closed = false;

        foreach (
            var ui in GetFloorItems(selection).Select(x => x.Logic).OfType<FurnitureWiredUiLogic>()
        )
        {
            foreach (var player in GetPlayers(selection))
                closed |= await WiredUiSystem.HideAsync(player, ui, sameGroup, ct);
        }

        return closed;
    }
}
