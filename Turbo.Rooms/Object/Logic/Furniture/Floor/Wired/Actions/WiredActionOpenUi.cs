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
/// "Open UI": opens the picked UI furni's window for the users. Its one param, "Close existing
/// window" (habbo-js 140; off in a fresh box, official client capture 2026-12-17), says what
/// happens when the user already has one of the same Window
/// Group (<see cref="Turbo.Rooms.Grains.Systems.RoomWiredUiSystem.ShowAsync"/>).
/// </summary>
[RoomObjectLogic("wf_act_open_ui")]
public class WiredActionOpenUi(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.OPEN_UI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredBoolParamRule(false) { Clamps = true }];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureWiredUiLogic ? null : WiredSaveErrors.REQUIRE_UI_FURNITURE;

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var closeExisting = GetIntParamOrDefault(0, false);
        var shown = false;

        foreach (
            var ui in GetFloorItems(selection).Select(x => x.Logic).OfType<FurnitureWiredUiLogic>()
        )
        {
            foreach (var player in GetPlayers(selection))
                shown |= await WiredUiSystem.ShowAsync(player, ui, closeExisting, ct);
        }

        return shown;
    }
}
