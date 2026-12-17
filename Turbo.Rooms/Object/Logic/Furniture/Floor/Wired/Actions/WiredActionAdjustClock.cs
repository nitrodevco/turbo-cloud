using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Sets, adds or subtracts time on the picked counter clocks. Params: seconds, minutes, the
/// half-second remainder and the operator.
/// </summary>
[RoomObjectLogic("wf_act_adjust_clock")]
public class WiredActionAdjustClock(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.ADJUST_CLOCK;

    // Only the slot that reads the picks refuses one that is not a counter: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_counter_furni (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is IWiredClock ? null : WiredSaveErrors.REQUIRE_COUNTER_FURNI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(0, 59, 0),
            new WiredRangeParamRule(0, 99, 0),
            new WiredRangeParamRule(0, 1, 0),
            new WiredEnumParamRule<WiredOperatorType>(WiredOperatorType.Add),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var halfSeconds =
            (GetIntParamOrDefault(1, 0) * 60 + GetIntParamOrDefault(0, 0)) * 2
            + GetIntParamOrDefault(2, 0);
        var op = GetIntParamOrDefault(3, WiredOperatorType.Add);
        var adjusted = false;

        foreach (var item in GetFloorItems(ctx.GetSelection(this)))
        {
            if (item.Logic is not IWiredClock clock)
                continue;

            await clock.AdjustAsync(op, halfSeconds, ct);

            adjusted = true;
        }

        return adjusted;
    }
}
