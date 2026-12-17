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

/// <summary>Starts, stops, resets, pauses or resumes the picked counter clocks (<c>clock_control.0</c> to <c>.4</c>).</summary>
[RoomObjectLogic("wf_act_control_clock")]
public class WiredActionControlClock(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CONTROL_CLOCK;

    // Only the slot that reads the picks refuses one that is not a counter: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_counter_furni (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is IWiredClock ? null : WiredSaveErrors.REQUIRE_COUNTER_FURNI;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredEnumParamRule<WiredClockControlType>(WiredClockControlType.Start)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var control = GetIntParamOrDefault(0, WiredClockControlType.Start);
        var controlled = false;

        foreach (var item in GetFloorItems(ctx.GetSelection(this)))
        {
            if (item.Logic is not IWiredClock clock)
                continue;

            await clock.ControlAsync(control, ct);

            controlled = true;
        }

        return controlled;
    }
}
