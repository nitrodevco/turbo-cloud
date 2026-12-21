using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// True once the room wired timer has run for the given pulses: the pulse the time is reached
/// passes this and Less Than both (see <see cref="WiredConditionTimerLessThan"/>).
/// </summary>
[RoomObjectLogic("wf_cnd_time_more_than")]
public class WiredConditionTimerMoreThan(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.TIME_ELAPSED_MORE;

    public override List<IWiredParamRule> GetIntParamRules() =>
        // Flash saves the slider (1 to 1200 half seconds) plus one pulse, so 2 to 1201; the
        // server stores 0, 1, 1202 and 5000 as sent (official client capture 2026-10-24,
        // condition.3.E10; 2026-12-21, qlab-ctx29 c4). Below 0 was not tried.
        [WiredRules.NonNegative(20)];

    protected override bool EvaluateCore(IWiredProcessingContext ctx) =>
        WiredSystem.GetElapsedTimerPulses(NowMs()) >= GetIntParamOrDefault(0, 20);
}
