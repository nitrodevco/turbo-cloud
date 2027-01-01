using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// True while the room wired timer has run for no more than the given pulses. The pulse the time
/// is reached passes both this and More Than: [20] each, after a Reset Timers, Less passed 21
/// repeater pulses (0.27 to 10.27 s) and More from 10.27 s on (official client capture
/// 2026-10-24, wired matrix condition.4.R2 / condition.3.R2, 52 pulses).
/// </summary>
[RoomObjectLogic("wf_cnd_time_less_than")]
public class WiredConditionTimerLessThan(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.TIME_ELAPSED_LESS;

    public override List<IWiredParamRule> GetIntParamRules() =>
        // The editor saves the slider (1 to 1200 half seconds) plus one pulse, so 2 to 1201; the
        // server stores 0, 1202 and 5000 as sent (official client capture 2026-12-21, qlab-ctx29
        // c3). Below 0 was not tried.
        [WiredRules.NonNegative(20)];

    protected override bool EvaluateCore(IWiredProcessingContext ctx) =>
        WiredSystem.GetElapsedTimerPulses(NowMs()) <= GetIntParamOrDefault(0, 20);
}
