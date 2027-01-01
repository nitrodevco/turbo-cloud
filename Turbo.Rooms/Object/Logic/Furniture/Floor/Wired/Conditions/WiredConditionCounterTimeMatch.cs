using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// Compares the picked counter clocks to a time. Params: seconds, minutes, half-second
/// remainder and the three-way comparison.
/// </summary>
[RoomObjectLogic("wf_cnd_counter_time_matches")]
public class WiredConditionCounterTimeMatch(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_COMPARISON = 3;

    public override int WiredCode => (int)WiredConditionType.CLOCK_TIME_MATCHES;

    // Only the slot that reads the picks refuses one that is not a counter: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_counter_furni (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is IWiredClock ? null : WiredSaveErrors.REQUIRE_COUNTER_FURNI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            .. CounterTimeRules,
            // Comparison 9 and -1 were both stored as 0 (official client capture 2026-12-24).
            WiredRules.ThreeWayComparison(defaultsOutOfRange: true),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    // The furni quantifier radio (quantifierType 1 in the official Open of code 35,
    // 2026-10-20T17-37-19); a fresh box asks for all of them (quantifier code 0).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Furni;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var target = GetCounterTime();
        var comparison = GetIntParamOrDefault(PARAM_COMPARISON, WiredComparisonType.LessThan);
        var clocks = GetFloorItems(ctx.GetSelection(this))
            .Select(x => x.Logic)
            .OfType<IWiredClock>();

        return Quantify(
            clocks.Select(c => WiredComparison.Compare(comparison, c.HalfSeconds, target)),
            QuantifierRequiresAll
        );
    }
}
