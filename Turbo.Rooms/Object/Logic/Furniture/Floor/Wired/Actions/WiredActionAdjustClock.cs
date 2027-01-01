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
    private const int PARAM_OPERATOR = 3;

    public override int WiredCode => (int)WiredActionType.ADJUST_CLOCK;

    // Only the slot that reads the picks refuses one that is not a counter: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_counter_furni (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is IWiredClock ? null : WiredSaveErrors.REQUIRE_COUNTER_FURNI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            .. CounterTimeRules,
            new WiredEnumParamRule<WiredOperatorType>(WiredOperatorType.Add)
            {
                DefaultsOutOfRange = true,
            },
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var halfSeconds = GetCounterTime();
        var op = GetIntParamOrDefault(PARAM_OPERATOR, WiredOperatorType.Add);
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
