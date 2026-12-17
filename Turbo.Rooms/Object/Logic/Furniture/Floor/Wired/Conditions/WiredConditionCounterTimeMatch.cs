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
    public override int WiredCode => (int)WiredConditionType.CLOCK_TIME_MATCHES;

    // Only the slot that reads the picks refuses one that is not a counter: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_counter_furni (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is IWiredClock ? null : WiredSaveErrors.REQUIRE_COUNTER_FURNI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(0, 59, 0),
            // Minutes 100 saved were Opened as 99 (official client capture 2026-10-25T05-16-36,
            // wired matrix condition.35.B2).
            new WiredClampParamRule(0, 99, 0),
            new WiredRangeParamRule(0, 1, 0),
            WiredRules.ThreeWayComparison(),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    // The furni quantifier radio (quantifierType 1 in the official Open of code 35,
    // 2026-10-20T17-37-19); a fresh box asks for all of them (quantifier code 0).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Furni;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var target =
            (GetIntParamOrDefault(1, 0) * 60 + GetIntParamOrDefault(0, 0)) * 2
            + GetIntParamOrDefault(2, 0);
        var comparison = GetIntParamOrDefault(3, WiredComparisonType.LessThan);
        var clocks = GetFloorItems(ctx.GetSelection(this))
            .Select(x => x.Logic)
            .OfType<IWiredClock>();

        return Quantify(
            clocks.Select(c => WiredComparison.Compare(comparison, c.HalfSeconds, target)),
            QuantifierRequiresAll
        );
    }
}
